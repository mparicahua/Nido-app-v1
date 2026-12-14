using CommunityToolkit.Mvvm.ComponentModel;
using Nido.Core.Abstractions;

namespace Nido.App.ViewModels;

/// <summary>Un mensaje de la conversación con Nido, con las casillas u opciones que lo acompañan.</summary>
public sealed class ChatMessage
{
    public ChatMessage(string text, bool isUser, string time, IReadOnlyList<ReplyBlock>? blocks = null)
    {
        Text = text;
        IsUser = isUser;
        Time = time;
        Blocks = blocks ?? [];
        Checklist = [.. Blocks.OfType<ChecklistBlock>().SelectMany(b => b.Items).Select(e => new ChecklistEntryViewModel(e))];
        Options = [.. Blocks.OfType<OptionsBlock>().SelectMany(b => b.Options)];
    }

    public string Text { get; }

    public bool IsUser { get; }

    public string Time { get; }

    public IReadOnlyList<ReplyBlock> Blocks { get; }

    /// <summary>Tareas con casilla ("¿qué tengo en compras?"): tocar una la marca o desmarca.</summary>
    public IReadOnlyList<ChecklistEntryViewModel> Checklist { get; }

    /// <summary>Respuestas sugeridas: tocar una la envía.</summary>
    public IReadOnlyList<string> Options { get; }

    public bool HasChecklist => Checklist.Count > 0;

    public bool HasOptions => Options.Count > 0;

    /// <summary>El mismo mensaje con otras casillas u opciones (la voz las conoce después de leer la respuesta).</summary>
    public ChatMessage WithBlocks(IReadOnlyList<ReplyBlock>? blocks) => new(Text, IsUser, Time, blocks);
}

/// <summary>Una casilla del chat. Se marca al momento y se revierte si no se pudo guardar.</summary>
public sealed partial class ChecklistEntryViewModel(ChecklistEntry entry) : ObservableObject
{
    public Guid TaskId { get; } = entry.TaskId;

    public string Title { get; } = entry.Title;

    public string Detail { get; } = entry.Detail ?? string.Empty;

    public bool HasDetail => Detail.Length > 0;

    [ObservableProperty]
    public partial bool IsDone { get; set; } = entry.IsDone;

    /// <summary>Mientras se guarda, para no tocar dos veces.</summary>
    public bool IsSaving { get; set; }
}
