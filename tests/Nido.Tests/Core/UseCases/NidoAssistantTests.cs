using Microsoft.Extensions.Time.Testing;
using Nido.Core.Abstractions;
using Nido.Core.Entities;
using Nido.Core.UseCases.Assistant;
using Nido.Core.UseCases.History;
using Nido.Core.UseCases.Memories;
using Nido.Tests.Support;

namespace Nido.Tests.Core.UseCases;

public class NidoAssistantTests
{
    private readonly InMemoryStore _store = new();
    private readonly FakeTimeProvider _clock = TestClock.Create();
    private readonly FakeInterpreter _interpreter = new();
    private readonly ConversationMemory _conversation;
    private readonly TaskList _compras;
    private readonly NidoAssistant _assistant;

    public NidoAssistantTests()
    {
        _compras = TaskList.Create(Guid.NewGuid(), "Compras", _clock.GetUtcNow().AddDays(-30));
        _store.Lists.Add(_compras);
        _conversation = new ConversationMemory(_clock);
        _assistant = new NidoAssistant(
            _interpreter,
            _store,
            _store,
            new AskLastCompletionUseCase(_store),
            new SaveMemoryUseCase(_store, _clock),
            new SearchMemoriesUseCase(_store),
            _conversation,
            _clock);
    }

    // --- Conversación compartida (chat y voz) ---

    [Fact]
    public async Task RecuerdaLaConversacionYSeLaPasaAlInterprete()
    {
        await _assistant.ReplyAsync("Recuerda que las llaves están en el cajón azul");
        await _assistant.ReplyAsync("¿Dónde dejé las llaves?", EntitySource.Voice);

        var turns = _conversation.Recent();
        Assert.Equal(2, turns.Count);
        Assert.Equal("Recuerda que las llaves están en el cajón azul", turns[0].UserText);

        // La segunda frase (por voz) llega al intérprete con la primera (escrita) como contexto.
        var secondContext = _interpreter.Received[1].Context;
        var previous = Assert.Single(secondContext.RecentTurns!);
        Assert.Equal(turns[0], previous);
    }

    [Fact]
    public void LaConversacionOlvidaLoViejoYGuardaPocasFrases()
    {
        _conversation.Add("vieja", "respuesta");
        _clock.Advance(ConversationMemory.MaxAge + TimeSpan.FromMinutes(1));
        for (var i = 0; i < ConversationMemory.MaxTurns + 2; i++)
        {
            _conversation.Add($"frase {i}", "ok");
        }

        var turns = _conversation.Recent();
        Assert.Equal(ConversationMemory.MaxTurns, turns.Count);
        Assert.DoesNotContain(turns, t => t.UserText == "vieja");
        Assert.Equal($"frase {ConversationMemory.MaxTurns + 1}", turns[^1].UserText);
    }

    // --- Respaldo con reglas (sin clave) ---

    [Fact]
    public async Task AnswersHistoryQuestionWithRelativeDate()
    {
        var aceite = TaskItem.Create(Guid.NewGuid(), "Aceite de oliva", _clock.GetUtcNow().AddDays(-10));
        _store.Events.Add(aceite.Complete(Guid.NewGuid(), _clock.GetUtcNow().AddDays(-3)));

        var reply = await _assistant.ReplyAsync("¿Ya compré aceite?");

        Assert.Equal(AssistantIntent.AskHistory, reply.Intent);
        Assert.StartsWith("Sí. Marcaste «Aceite de oliva» como hecho hace 3 días", reply.Text, StringComparison.Ordinal);
        Assert.False(reply.UsedLanguageModel);
        Assert.Null(reply.Proposal);
    }

    [Fact]
    public async Task SaysWhenThereIsNoHistory()
    {
        var reply = await _assistant.ReplyAsync("¿Ya pagué la luz?");

        Assert.Equal("No encuentro «luz» en tu historial.", reply.Text);
    }

    [Fact]
    public async Task SavesAMemory()
    {
        var reply = await _assistant.ReplyAsync("Recuerda que las llaves están en el cajón azul");

        Assert.Equal(AssistantIntent.SaveMemory, reply.Intent);
        Assert.Equal("Las llaves están en el cajón azul", Assert.Single(_store.Notes).Content);
        Assert.Equal(EntitySource.Assistant, _store.Notes[0].Source);
    }

    [Fact]
    public async Task SavedMemory_KeepsTheChannelItCameFrom()
    {
        await _assistant.ReplyAsync("Anota que el código del portón es 4821", EntitySource.Voice);

        Assert.Equal(EntitySource.Voice, Assert.Single(_store.Notes).Source);
    }

    [Fact]
    public async Task RecallsAMemory()
    {
        _store.Notes.Add(MemoryNote.Create(Guid.NewGuid(), "Las llaves de repuesto están en el cajón azul", _clock.GetUtcNow()));

        var reply = await _assistant.ReplyAsync("¿Dónde dejé las llaves?");

        Assert.Equal(AssistantIntent.RecallMemory, reply.Intent);
        Assert.Equal("Me dijiste: «Las llaves de repuesto están en el cajón azul»", reply.Text);
    }

    [Theory]
    [InlineData("Cuéntame un chiste")]
    [InlineData("Vamos a la playa mañana")]
    public async Task FallsBackForUnknownMessages(string message)
    {
        var reply = await _assistant.ReplyAsync(message);

        Assert.Equal(AssistantIntent.Unknown, reply.Intent);
        Assert.Equal(NidoAssistant.HelpReply, reply.Text);
        Assert.Empty(_store.Notes);
    }

    // --- Tareas nuevas: se proponen, no se guardan ---

    [Fact]
    public async Task NewTasks_AreProposedWithResolvedListAndNotSaved()
    {
        var reply = await _assistant.ReplyAsync("Agrega pan, leche y huevos a compras", EntitySource.Voice);

        Assert.Equal(AssistantIntent.CreateTasks, reply.Intent);
        Assert.Equal("Entendí 3 tareas: pan, leche y huevos. Revísalas antes de guardar.", reply.Text);
        var proposal = Assert.IsType<TaskProposal>(reply.Proposal);
        Assert.Equal(EntitySource.Voice, proposal.Source);
        Assert.All(proposal.Items, i =>
        {
            Assert.Equal(ProposedTaskKind.Create, i.Kind);
            Assert.Equal(_compras.Id, i.ListId);
            Assert.Equal("Compras", i.ListName);
        });
        Assert.Empty(_store.Tasks);
    }

    [Fact]
    public async Task NewTask_WithDateOnly_IsDueAtNineLocal()
    {
        var reply = await _assistant.ReplyAsync("mañana tengo que llamar al dentista");

        var item = Assert.Single(reply.Proposal!.Items);
        Assert.Equal("Entendí una tarea: «Llamar al dentista». ¿La guardo?", reply.Text);
        Assert.Equal(TestClock.LocalAt(1, 9), item.DueAt);
        Assert.Null(item.ListId);
    }

    // --- "Ya compré aceite": registrar lo hecho ---

    [Fact]
    public async Task LogDone_ProposesCompletingTheMatchingPendingTask()
    {
        var aceite = TaskItem.Create(Guid.NewGuid(), "Aceite de oliva", _clock.GetUtcNow().AddDays(-40), _compras.Id);
        _store.Events.Add(aceite.Complete(Guid.NewGuid(), _clock.GetUtcNow().AddDays(-34)));
        _store.Events.Add(aceite.Reopen(Guid.NewGuid(), _clock.GetUtcNow().AddDays(-6)));
        _store.Tasks.Add(aceite);

        var reply = await _assistant.ReplyAsync("ya compré aceite");

        Assert.Equal(AssistantIntent.LogDone, reply.Intent);
        Assert.Equal("¿Marco «Aceite de oliva» como hecho hoy? La última vez fue hace un mes.", reply.Text);
        var item = Assert.Single(reply.Proposal!.Items);
        Assert.Equal(ProposedTaskKind.CompleteExisting, item.Kind);
        Assert.Equal(aceite.Id, item.TaskId);
        Assert.Equal("Compras", item.ListName);
        Assert.False(aceite.IsDone); // nada se guarda sin confirmar
    }

    [Fact]
    public async Task LogDone_PrefersExactTitle()
    {
        _store.Tasks.Add(TaskItem.Create(Guid.NewGuid(), "Pan integral", _clock.GetUtcNow()));
        var pan = TaskItem.Create(Guid.NewGuid(), "Pan", _clock.GetUtcNow().AddDays(-1));
        _store.Tasks.Add(pan);

        var reply = await _assistant.ReplyAsync("ya compré pan");

        Assert.Equal(pan.Id, Assert.Single(reply.Proposal!.Items).TaskId);
    }

    [Fact]
    public async Task LogDone_WithoutPendingTask_ProposesRegisteringItAsDone()
    {
        var reply = await _assistant.ReplyAsync("pagué la luz");

        Assert.Equal("No tenías «Luz» pendiente. ¿Lo registro como hecho hoy?", reply.Text);
        var item = Assert.Single(reply.Proposal!.Items);
        Assert.Equal(ProposedTaskKind.LogDoneNew, item.Kind);
        Assert.Equal("Luz", item.Title);
    }

    [Fact]
    public async Task LogDone_SeveralThings()
    {
        var reply = await _assistant.ReplyAsync("ya compré pan y leche");

        Assert.Equal("Entendí 2 cosas hechas: pan y leche. ¿Las marco como hechas hoy?", reply.Text);
        Assert.Equal(2, reply.Proposal!.Items.Count);
    }

    // --- Con Gemini ---

    [Fact]
    public async Task UsesTheLanguageModelInterpretationWhenAvailable()
    {
        _interpreter.Next = InterpretationResult.Interpreted(new UtteranceInterpretation(
            AssistantIntent.CreateTasks,
            [new InterpretedTask("Comprar regalo para mamá", "compras", new DateOnly(2026, 12, 18), new TimeOnly(18, 30))]));

        var reply = await _assistant.ReplyAsync("el viernes a las seis y media tengo que comprar el regalo de mamá");

        Assert.True(reply.UsedLanguageModel);
        var item = Assert.Single(reply.Proposal!.Items);
        Assert.Equal("Comprar regalo para mamá", item.Title);
        Assert.Equal(_compras.Id, item.ListId);
        Assert.Equal(TestClock.LocalAt(5, 18.5), item.DueAt);
    }

    [Fact]
    public async Task GivesTheInterpreterTheListsAndTheTime()
    {
        await _assistant.ReplyAsync("hola");

        var (utterance, context) = Assert.Single(_interpreter.Received);
        Assert.Equal("hola", utterance);
        Assert.Equal(["Compras"], context.ListNames);
        Assert.Equal(new DateOnly(2026, 12, 13), context.Today);
    }

    [Fact]
    public async Task LanguageModelUnavailable_FallsBackToRules()
    {
        _interpreter.Next = InterpretationResult.Unavailable;

        var reply = await _assistant.ReplyAsync("Agrega pan a compras");

        Assert.False(reply.UsedLanguageModel);
        Assert.Equal("Pan", Assert.Single(reply.Proposal!.Items).Title);
    }

    [Fact]
    public async Task InvalidKey_FallsBackAndTellsTheUser()
    {
        _interpreter.Next = InterpretationResult.InvalidKey;

        var reply = await _assistant.ReplyAsync("¿Ya pagué la luz?");

        Assert.Equal($"No encuentro «luz» en tu historial. {NidoAssistant.InvalidKeyNote}", reply.Text);
    }

    [Fact]
    public async Task LanguageModelMemory_IsSavedWithCapital()
    {
        _interpreter.Next = InterpretationResult.Interpreted(
            new UtteranceInterpretation(AssistantIntent.SaveMemory, [], Memory: "la talla de mamá es 38"));

        await _assistant.ReplyAsync("acuérdate de que mamá calza 38");

        Assert.Equal("La talla de mamá es 38", Assert.Single(_store.Notes).Content);
    }

    [Fact]
    public async Task LanguageModelWithEmptyTasks_GivesHelp()
    {
        _interpreter.Next = InterpretationResult.Interpreted(new UtteranceInterpretation(AssistantIntent.CreateTasks, []));

        var reply = await _assistant.ReplyAsync("agrega");

        Assert.Equal(AssistantIntent.Unknown, reply.Intent);
        Assert.Null(reply.Proposal);
    }

    // --- Pendientes, cambios, borrados y respuestas libres ---

    [Fact]
    public async Task QueTengoEnCompras_ListaLosPendientesConCasillas()
    {
        var now = _clock.GetUtcNow();
        var pan = TaskItem.Create(Guid.NewGuid(), "Pan", now.AddMinutes(-2), _compras.Id);
        var leche = TaskItem.Create(Guid.NewGuid(), "Leche", now.AddMinutes(-1), _compras.Id);
        var hecha = TaskItem.Create(Guid.NewGuid(), "Huevos", now.AddMinutes(-3), _compras.Id);
        hecha.Complete(Guid.NewGuid(), now);
        _store.Tasks.AddRange([pan, leche, hecha, TaskItem.Create(Guid.NewGuid(), "Llamar al banco", now)]);

        var reply = await _assistant.ReplyAsync("¿Qué tengo en compras?");

        Assert.Equal(AssistantIntent.QueryPending, reply.Intent);
        Assert.Equal("Tienes 2 pendientes en Compras: pan y leche.", reply.Text);
        var checklist = Assert.IsType<ChecklistBlock>(Assert.Single(reply.Blocks!));
        Assert.Equal([pan.Id, leche.Id], checklist.Items.Select(i => i.TaskId));
        Assert.All(checklist.Items, i => Assert.False(i.IsDone));
        Assert.Null(reply.Proposal);
    }

    [Fact]
    public async Task QueTengoHoy_IncluyeLoAtrasadoYCuentaLoSinFecha()
    {
        var now = _clock.GetUtcNow();
        _store.Tasks.AddRange(
        [
            TaskItem.Create(Guid.NewGuid(), "Pagar la luz", now, dueAt: TestClock.LocalAt(-1, 9)),
            TaskItem.Create(Guid.NewGuid(), "Dentista", now, dueAt: TestClock.LocalAt(0, 18)),
            TaskItem.Create(Guid.NewGuid(), "Lavar el auto", now, dueAt: TestClock.LocalAt(1, 9)),
            TaskItem.Create(Guid.NewGuid(), "Leer", now),
        ]);

        var reply = await _assistant.ReplyAsync("¿Qué tengo hoy?");

        Assert.Equal("Tienes 2 pendientes para hoy: pagar la luz y dentista. Además tienes 1 tarea sin fecha.", reply.Text);
        var checklist = Assert.IsType<ChecklistBlock>(Assert.Single(reply.Blocks!));
        Assert.StartsWith("atrasada", checklist.Items[0].Detail, StringComparison.Ordinal);
        Assert.Equal("hoy a las 18:00", checklist.Items[1].Detail);
    }

    [Fact]
    public async Task QueTengoEnUnaListaQueNoExiste_DiceCualesHay()
    {
        var reply = await _assistant.ReplyAsync("¿qué tengo en ferretería?");

        Assert.Equal("No tienes una lista llamada «ferretería». Tus listas son Compras.", reply.Text);
        Assert.Equal(["¿Qué tengo en compras?"], Assert.IsType<OptionsBlock>(Assert.Single(reply.Blocks!)).Options);
    }

    [Fact]
    public async Task SinPendientes_LoDice()
    {
        var reply = await _assistant.ReplyAsync("¿Qué me falta?");

        Assert.Equal("No tienes nada pendiente.", reply.Text);
        Assert.Null(reply.Blocks);
    }

    [Fact]
    public async Task CambiaPor_ProponeRenombrarSinGuardar()
    {
        var pan = TaskItem.Create(Guid.NewGuid(), "Pan", _clock.GetUtcNow(), _compras.Id);
        _store.Tasks.Add(pan);

        var reply = await _assistant.ReplyAsync("cambia pan por pan integral");

        Assert.Equal(AssistantIntent.EditTask, reply.Intent);
        Assert.Equal("¿Cambio «Pan»? Se llamará «Pan integral».", reply.Text);
        var item = Assert.Single(reply.Proposal!.Items);
        Assert.Equal(new ProposedTask(ProposedTaskKind.Update, "Pan integral", pan.Id, _compras.Id, "Compras", null, "Pan"), item);
        Assert.Equal("Pan", pan.Title);
    }

    [Fact]
    public async Task CambiarSoloLaHora_ConservaElDia()
    {
        var dentista = TaskItem.Create(Guid.NewGuid(), "Dentista", _clock.GetUtcNow(), dueAt: TestClock.LocalAt(2, 9));
        _store.Tasks.Add(dentista);
        _interpreter.Next = InterpretationResult.Interpreted(new UtteranceInterpretation(
            AssistantIntent.EditTask, [new InterpretedTask(string.Empty, DueTime: new TimeOnly(16, 30))], Query: "dentista"));

        var reply = await _assistant.ReplyAsync("el dentista ponlo a las cuatro y media");

        Assert.Equal(TestClock.LocalAt(2, 16.5), Assert.Single(reply.Proposal!.Items).DueAt);
    }

    [Fact]
    public async Task CambiarAlgoQueNoExiste_LoDice()
    {
        var reply = await _assistant.ReplyAsync("mueve el dentista para mañana");

        Assert.Equal("No encuentro «dentista» entre tus pendientes.", reply.Text);
        Assert.Null(reply.Proposal);
    }

    [Fact]
    public async Task Borra_ProponeBorrarLoQueEncuentra()
    {
        var pan = TaskItem.Create(Guid.NewGuid(), "Pan", _clock.GetUtcNow(), _compras.Id);
        var leche = TaskItem.Create(Guid.NewGuid(), "Leche", _clock.GetUtcNow(), _compras.Id);
        _store.Tasks.AddRange([pan, leche]);

        var reply = await _assistant.ReplyAsync("borra pan, leche y mantequilla de compras");

        Assert.Equal(AssistantIntent.DeleteTasks, reply.Intent);
        Assert.Equal("¿Borro 2 tareas: pan y leche? No encontré «mantequilla».", reply.Text);
        Assert.Equal([pan.Id, leche.Id], reply.Proposal!.Items.Select(i => i.TaskId));
        Assert.All(reply.Proposal.Items, i => Assert.Equal(ProposedTaskKind.Delete, i.Kind));
        Assert.False(pan.IsDeleted);
    }

    [Fact]
    public async Task RespuestaLibre_ConOpciones()
    {
        _interpreter.Next = InterpretationResult.Interpreted(new UtteranceInterpretation(
            AssistantIntent.Chat, [], Reply: "¡Hola, Mharco! ¿En qué te ayudo?", Options: ["Ver mis pendientes", "  "]));

        var reply = await _assistant.ReplyAsync("hola");

        Assert.Equal(AssistantIntent.Chat, reply.Intent);
        Assert.Equal("¡Hola, Mharco! ¿En qué te ayudo?", reply.Text);
        Assert.Equal(["Ver mis pendientes"], Assert.IsType<OptionsBlock>(Assert.Single(reply.Blocks!)).Options);
    }

    [Fact]
    public async Task SiNoEntiende_OfreceOpciones()
    {
        var reply = await _assistant.ReplyAsync("blablá");

        Assert.Equal(NidoAssistant.HelpOptions, Assert.IsType<OptionsBlock>(Assert.Single(reply.Blocks!)).Options);
    }
}
