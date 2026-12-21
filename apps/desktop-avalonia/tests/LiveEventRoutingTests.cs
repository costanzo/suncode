using System.Text.Json;
using SunCode.Desktop.Models;
using SunCode.Desktop.ViewModels;
using SunCode.Sdk.Models;

namespace SunCode.Desktop.Tests;

/// <summary>Covers live-event families not exercised by SessionSnapshotProjectionTests.</summary>
public sealed class LiveEventRoutingTests
{
    [Fact]
    public void ProviderRetryStatusClearsOnNextAttemptAndTerminalState()
    {
        using var viewModel = new DesktopViewModel();
        viewModel.ApplyEvent(Event(AgentEventTypes.TurnState, """{"turn_id":"turn-1","state":"calling_model"}"""), live: false);
        var retry = Event(AgentEventTypes.ProviderRetryScheduled,
            """{"turn_id":"turn-1","exchange_id":"ex-1","retry_attempt":1,"max_retries":2,"delay_ms":1250,"error_code":"transient"}""");
        Assert.Equal((uint)1, retry.Payload.RetryAttempt);
        Assert.Equal((ulong)1250, retry.Payload.DelayMs);
        viewModel.ApplyEvent(retry, live: false);
        Assert.True(viewModel.IsProviderRetrying);
        Assert.False(viewModel.IsTurnThinking);
        Assert.False(viewModel.IsTurnIndicatorDots);
        Assert.Contains("2", viewModel.ProviderRetryText);
        viewModel.ApplyEvent(Event(AgentEventTypes.ProviderExchangeStarted, """{"turn_id":"turn-1","exchange_id":"ex-2"}"""), live: false);
        Assert.False(viewModel.IsProviderRetrying);
        Assert.True(viewModel.IsTurnThinking);
        viewModel.ApplyEvent(retry, live: false);
        viewModel.ApplyEvent(Event(AgentEventTypes.TurnState, """{"turn_id":"turn-1","state":"cancelled"}"""), live: false);
        Assert.False(viewModel.IsProviderRetrying);
    }

    [Fact]
    public void ApprovalEventsSetAndClearPendingApproval()
    {
        using var viewModel = new DesktopViewModel();
        viewModel.ApplyEvent(Event(AgentEventTypes.ApprovalRequested,
            """{"approval_id":"apr-1","turn_id":"turn-1","operation":"bash","arguments":{"command":"ls"}}"""), live: true);

        Assert.Equal("apr-1", viewModel.PendingApproval?.ApprovalId);
        Assert.Equal("bash", viewModel.PendingApproval?.Operation);
        var activity = Assert.Single(viewModel.Activities);
        Assert.Equal("Approval required for bash", activity.Text);
        Assert.Equal("bash", activity.Operation);
        Assert.False(viewModel.FullControlEnabled);

        viewModel.ApplyEvent(Event(AgentEventTypes.ApprovalResolved,
            """{"approval_id":"apr-1","turn_id":"turn-1","decision":"allow_session"}"""), live: true);

        Assert.Null(viewModel.PendingApproval);
        Assert.True(viewModel.FullControlEnabled);
        Assert.Equal(2, viewModel.Activities.Count);
    }

    [Fact]
    public void ApprovalResolvedWithoutSessionGrantKeepsFullControlOff()
    {
        using var viewModel = new DesktopViewModel();
        viewModel.ApplyEvent(Event(AgentEventTypes.ApprovalRequested,
            """{"approval_id":"apr-1","operation":"bash"}"""), live: false);
        viewModel.ApplyEvent(Event(AgentEventTypes.ApprovalResolved,
            """{"approval_id":"apr-1","decision":"allow_once"}"""), live: false);

        Assert.Null(viewModel.PendingApproval);
        Assert.False(viewModel.FullControlEnabled);
    }

    [Fact]
    public void QuestionRejectedClearsPendingQuestion()
    {
        using var viewModel = new DesktopViewModel();
        viewModel.ApplyEvent(Event(AgentEventTypes.QuestionAsked,
            """{"request_id":"que-1","turn_id":"turn-1","questions":[{"header":"Scope","question":"Proceed?","options":[{"label":"Yes","description":""}]}]}"""), live: true);
        Assert.Equal("que-1", viewModel.PendingQuestion?.RequestId);

        viewModel.ApplyEvent(Event(AgentEventTypes.QuestionRejected, """{"request_id":"que-1","turn_id":"turn-1"}"""), live: true);

        Assert.Null(viewModel.PendingQuestion);
        Assert.Equal("Question skipped", viewModel.Activities.Last().Text);
    }

    [Fact]
    public void ContextCompactedAddsProcessMessageWithoutActivity()
    {
        using var viewModel = new DesktopViewModel();
        viewModel.ApplyEvent(Event(AgentEventTypes.ContextCompacted,
            """{"turn_id":"turn-1","retained_tokens":10,"original_tokens":25}"""), live: true);

        var message = Assert.Single(viewModel.Messages);
        Assert.True(message.IsCompaction);
        Assert.True(message.IsProcess);
        Assert.Equal("turn-1", message.TurnId);
        Assert.Equal("Context compacted · retained 10 tokens", message.Text);
        Assert.Empty(viewModel.Activities);
    }

    [Fact]
    public void ToolStateAndResultUpdateToolActivityAndRecordActivities()
    {
        using var viewModel = new DesktopViewModel();
        viewModel.ApplyEvent(Event(AgentEventTypes.ToolRequested,
            """{"turn_id":"turn-1","tool_call_id":"tool-1","name":"read","state":"requested","arguments":{"path":"README.md"}}"""), live: false);
        viewModel.ApplyEvent(Event(AgentEventTypes.ToolState,
            """{"turn_id":"turn-1","tool_call_id":"tool-1","state":"failed","reason":"scope_denied"}"""), live: false);

        var tool = Assert.Single(Assert.Single(viewModel.ToolActivity.Turns).Tools);
        Assert.Equal("failed", tool.State);
        Assert.Equal("scope_denied", tool.Error);
        Assert.Equal("read", tool.Name);

        viewModel.ApplyEvent(Event(AgentEventTypes.ToolResult,
            """{"turn_id":"turn-1","tool_call_id":"tool-1","name":"read","result":{"ok":true}}"""), live: false);

        Assert.Contains("ok", tool.Result);
        Assert.Equal("failed", tool.State);
        Assert.Equal(
            [AgentEventTypes.ToolRequested, AgentEventTypes.ToolState, AgentEventTypes.ToolResult],
            viewModel.Activities.Select(item => item.EventType));
        Assert.Equal("read", viewModel.Activities[0].Operation);
    }

    [Fact]
    public void ToolEventWithoutCallIdStillRecordsActivity()
    {
        using var viewModel = new DesktopViewModel();
        viewModel.ApplyEvent(Event(AgentEventTypes.ToolRequested, """{"turn_id":"turn-1","name":"read"}"""), live: false);

        Assert.Empty(viewModel.ToolActivity.Turns);
        Assert.Single(viewModel.Activities);
    }

    [Fact]
    public void ProviderExchangeUpdatesUsageWithoutActivity()
    {
        using var viewModel = new DesktopViewModel();
        viewModel.ApplyEvent(Event(AgentEventTypes.ProviderExchangeCompleted,
            """{"exchange_id":"exchange-1","usage":{"input_tokens":1200,"output_tokens":300,"total_tokens":1500}}"""), live: false);

        Assert.Equal("1.2k", viewModel.ContextUsage.InputTokenText);
        Assert.Empty(viewModel.Activities);
        Assert.Empty(viewModel.Messages);
    }

    [Fact]
    public void UsageOutsideProviderExchangeIsIgnored()
    {
        using var viewModel = new DesktopViewModel();
        viewModel.ApplyEvent(Event(AgentEventTypes.TurnState,
            """{"turn_id":"turn-1","state":"calling_model","usage":{"input_tokens":1200,"output_tokens":300,"total_tokens":1500}}"""), live: false);

        Assert.Equal("--", viewModel.ContextUsage.InputTokenText);
    }

    [Fact]
    public void RepeatedCapturesUpdateOneTurnChangeAndRecordEachActivity()
    {
        using var viewModel = new DesktopViewModel();
        var baseline = new string('a', 64);
        viewModel.ApplyEvent(Capture("tool-1", baseline, new string('b', 64), 1, 1), live: true);
        Assert.Equal(new TurnChangeItem("src/App.cs", "modified", 1, 1, false), Assert.Single(viewModel.TurnChanges));

        viewModel.ApplyEvent(Capture("tool-2", baseline, new string('c', 64), 3, 2), live: true);
        Assert.Equal("turn-1", viewModel.TurnChangesTurnId);
        Assert.True(viewModel.HasTurnChanges);
        Assert.Equal(new TurnChangeItem("src/App.cs", "modified", 3, 2, false), Assert.Single(viewModel.TurnChanges));
        Assert.Equal(2, viewModel.Activities.Count);
        Assert.All(viewModel.Activities, activity => Assert.Equal("Changed src/App.cs", activity.Text));
    }

    [Theory]
    [InlineData(true, "modified")]
    [InlineData(false, "added")]
    public void ReturningToTheTurnBaselineRemovesTheChange(bool existed, string status)
    {
        using var viewModel = new DesktopViewModel();
        var baseline = existed ? new string('a', 64) : null;
        viewModel.ApplyEvent(Capture("tool-1", baseline, new string('b', 64), 2, 0), live: true);
        Assert.Equal(status, Assert.Single(viewModel.TurnChanges).Status);

        viewModel.ApplyEvent(Capture("tool-2", baseline, baseline, 0, 0), live: true);
        Assert.Empty(viewModel.TurnChanges);
        Assert.False(viewModel.HasTurnChanges);
        Assert.Equal(2, viewModel.Activities.Count);
    }

    private static AgentEvent Capture(string callId, string? baseline, string? current, int additions, int deletions) =>
        Event(AgentEventTypes.CheckpointCaptured, JsonSerializer.Serialize(new
        {
            turn_id = "turn-1",
            tool_call_id = callId,
            path = "src/App.cs",
            baseline_sha256 = baseline,
            baseline_stored_on = baseline is null ? null : "2026-09-13",
            current_sha256 = current,
            current_stored_on = current is null ? null : "2026-09-13",
            additions,
            deletions,
            binary = false
        }));

    [Fact]
    public void UnknownEventFallsBackToTypeAsActivityText()
    {
        using var viewModel = new DesktopViewModel();
        viewModel.ApplyEvent(Event("session.custom", """{"state":"ok","operation":"op"}"""), live: false);

        var activity = Assert.Single(viewModel.Activities);
        Assert.Equal("session.custom", activity.Text);
        Assert.Equal("ok", activity.State);
        Assert.Equal("op", activity.Operation);
    }

    [Fact]
    public void TurnStateRecordsActivityAndTracksActiveTurn()
    {
        using var viewModel = new DesktopViewModel();
        viewModel.ApplyEvent(Event(AgentEventTypes.TurnState, """{"turn_id":"turn-1","state":"calling_model"}"""), live: false);

        Assert.Equal("turn-1", viewModel.ActiveTurnId);
        Assert.Equal("Turn calling_model", Assert.Single(viewModel.Activities).Text);

        viewModel.ApplyEvent(Event(AgentEventTypes.TurnState, """{"turn_id":"turn-1","state":"completed"}"""), live: false);

        Assert.Equal(string.Empty, viewModel.ActiveTurnId);
        Assert.Equal("completed", viewModel.ActiveTurnState);
    }

    private static AgentEvent Event(string eventType, string payloadJson) => new(
        string.Empty,
        "2026-09-13T00:00:00.000Z",
        eventType,
        JsonSerializer.Deserialize<AgentEventPayload>(payloadJson, JsonOptions) ?? new AgentEventPayload());

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
}
