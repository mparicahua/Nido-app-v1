using Nido.Core.Abstractions;
using Nido.Core.Entities;
using Nido.Core.UseCases.Voice;
using Nido.Tests.Support;

namespace Nido.Tests.Core.UseCases;

public class VoiceTurnUseCaseTests
{
    private readonly FakeSpeechInput _input = new();
    private readonly FakeSpeechOutput _output = new();
    private readonly FakeAssistant _assistant = new();
    private readonly RecordingProgress<VoiceTurnUpdate> _progress = new();

    private VoiceTurnUseCase UseCase => new(_input, _output, _assistant);

    [Fact]
    public async Task ListenAndReply_RecognizedSpeech_AsksAssistantAndSpeaksTheReply()
    {
        _input.NextResult = SpeechInputResult.Recognized("  ¿Ya compré aceite?  ");

        var result = await UseCase.ListenAndReplyAsync(_progress);

        Assert.Equal(VoiceTurnOutcome.Answered, result.Outcome);
        Assert.Equal("¿Ya compré aceite?", result.UserText);
        Assert.Equal("Respuesta a: ¿Ya compré aceite?", result.ReplyText);
        Assert.True(result.WasSpoken);
        Assert.Equal([result.ReplyText], _output.Spoken);
        Assert.Equal(EntitySource.Voice, Assert.Single(_assistant.Received).Source);
    }

    [Fact]
    public async Task ListenAndReply_PassesTheProposalToConfirm()
    {
        var proposal = new TaskProposal(AssistantIntent.CreateTasks, [new ProposedTask(ProposedTaskKind.Create, "Pan")], EntitySource.Voice);
        _assistant.NextProposal = proposal;

        var result = await UseCase.ListenAndReplyAsync(_progress);

        Assert.Same(proposal, result.Proposal);
    }

    [Fact]
    public async Task ListenAndReply_ReportsPhasesInOrder()
    {
        await UseCase.ListenAndReplyAsync(_progress);

        Assert.Equal(
            [VoicePhase.Listening, VoicePhase.Thinking, VoicePhase.Speaking, VoicePhase.Idle],
            _progress.Items.Select(u => u.Phase).Distinct());
        Assert.Equal(VoicePhase.Idle, _progress.Items[^1].Phase);
        Assert.Single(_progress.Items, u => u.Phase == VoicePhase.Idle);
    }

    [Fact]
    public async Task ListenAndReply_ForwardsPartialTextAndLevelWhileListening()
    {
        _input.ProgressToEmit = [new SpeechProgress(null, 0.4), new SpeechProgress("¿ya compré", null)];

        await UseCase.ListenAndReplyAsync(_progress);

        var listening = _progress.Items.Where(u => u.Phase == VoicePhase.Listening).ToList();
        Assert.Contains(listening, u => u.Level == 0.4);
        Assert.Contains(listening, u => u.Text == "¿ya compré");
    }

    [Fact]
    public async Task ListenAndReply_WithoutSpeech_ReturnsTextOnly()
    {
        var result = await UseCase.ListenAndReplyAsync(_progress, speakReply: false);

        Assert.Equal(VoiceTurnOutcome.Answered, result.Outcome);
        Assert.False(result.WasSpoken);
        Assert.Empty(_output.Spoken);
        Assert.DoesNotContain(_progress.Items, u => u.Phase == VoicePhase.Speaking);
    }

    [Fact]
    public async Task ListenAndReply_NotUnderstood_AsksToRepeatOutLoud()
    {
        _input.NextResult = SpeechInputResult.NotUnderstood;

        var result = await UseCase.ListenAndReplyAsync(_progress);

        Assert.Equal(VoiceTurnOutcome.NotUnderstood, result.Outcome);
        Assert.Null(result.UserText);
        Assert.Equal([VoiceTurnUseCase.NotUnderstoodReply], _output.Spoken);
        Assert.Empty(_assistant.Received);
    }

    [Fact]
    public async Task ListenAndReply_SpeechOutputFails_StillAnswersInWriting()
    {
        var failure = new InvalidOperationException("Motor de síntesis no disponible");
        _output.FailWith = failure;

        var result = await UseCase.ListenAndReplyAsync(_progress);

        Assert.Equal(VoiceTurnOutcome.Answered, result.Outcome);
        Assert.Equal("Respuesta a: ¿Ya compré aceite?", result.ReplyText);
        Assert.False(result.WasSpoken);
        Assert.Same(failure, result.SpeechOutputError);
        Assert.Contains(_progress.Items, u => u.Phase == VoicePhase.Speaking && u.Text == result.ReplyText);
        Assert.Equal(VoicePhase.Idle, _progress.Items[^1].Phase);
    }

    [Fact]
    public async Task ListenAndReply_NotUnderstoodAndSpeechOutputFails_ReturnsTheErrorToo()
    {
        _input.NextResult = SpeechInputResult.NotUnderstood;
        _output.FailWith = new InvalidOperationException("Motor de síntesis no disponible");

        var result = await UseCase.ListenAndReplyAsync(_progress);

        Assert.Equal(VoiceTurnOutcome.NotUnderstood, result.Outcome);
        Assert.False(result.WasSpoken);
        Assert.NotNull(result.SpeechOutputError);
    }

    [Fact]
    public async Task ListenAndReply_SpeechOutputSucceeds_HasNoError() =>
        Assert.Null((await UseCase.ListenAndReplyAsync(_progress)).SpeechOutputError);

    [Fact]
    public async Task ListenAndReply_PermissionDenied_DoesNotListen()
    {
        _input.PermissionGranted = false;

        var result = await UseCase.ListenAndReplyAsync(_progress);

        Assert.Equal(VoiceTurnOutcome.PermissionDenied, result.Outcome);
        Assert.Equal(VoiceTurnUseCase.PermissionDeniedReply, result.ReplyText);
        Assert.Equal(0, _input.ListenCalls);
        Assert.Empty(_output.Spoken);
        Assert.Equal(VoicePhase.Idle, Assert.Single(_progress.Items).Phase);
    }

    [Fact]
    public async Task ListenAndReply_NoRecognizer_ReportsUnavailable()
    {
        _input.IsAvailable = false;

        var result = await UseCase.ListenAndReplyAsync(_progress);

        Assert.Equal(VoiceTurnOutcome.Unavailable, result.Outcome);
        Assert.Equal(0, _input.ListenCalls);
    }

    [Theory]
    [InlineData(SpeechInputOutcome.PermissionDenied, VoiceTurnOutcome.PermissionDenied)]
    [InlineData(SpeechInputOutcome.Unavailable, VoiceTurnOutcome.Unavailable)]
    [InlineData(SpeechInputOutcome.Failed, VoiceTurnOutcome.Failed)]
    public async Task ListenAndReply_RecognizerErrors_AreShownButNotSpoken(SpeechInputOutcome heard, VoiceTurnOutcome expected)
    {
        _input.NextResult = new SpeechInputResult(heard);

        var result = await UseCase.ListenAndReplyAsync(_progress);

        Assert.Equal(expected, result.Outcome);
        Assert.False(result.WasSpoken);
        Assert.Empty(_output.Spoken);
        Assert.Empty(_assistant.Received);
    }

    [Fact]
    public async Task ListenAndReply_Cancelled_PropagatesAndEndsIdle()
    {
        _input.WaitForCancellation = true;
        using var cts = new CancellationTokenSource();

        var turn = UseCase.ListenAndReplyAsync(_progress, cancellationToken: cts.Token);
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => turn);
        Assert.Equal(VoicePhase.Idle, _progress.Items[^1].Phase);
        Assert.Empty(_assistant.Received);
    }

    [Fact]
    public async Task Reply_SkipsListening()
    {
        var result = await UseCase.ReplyAsync("¿Dónde dejé las llaves?", _progress);

        Assert.Equal(0, _input.ListenCalls);
        Assert.Equal("¿Dónde dejé las llaves?", result.UserText);
        Assert.Equal([VoicePhase.Thinking, VoicePhase.Speaking, VoicePhase.Idle], _progress.Items.Select(u => u.Phase));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Reply_RejectsEmptyUtterance(string utterance) =>
        await Assert.ThrowsAsync<ArgumentException>(() => UseCase.ReplyAsync(utterance, _progress));

    [Fact]
    public void RecognizedWithBlankText_IsNotUnderstood() =>
        Assert.Equal(SpeechInputOutcome.NotUnderstood, SpeechInputResult.Recognized("  ").Outcome);
}
