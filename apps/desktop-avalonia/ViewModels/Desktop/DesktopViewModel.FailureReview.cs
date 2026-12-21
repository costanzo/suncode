using SunCode.Desktop.Models;
using SunCode.Sdk.Models;

namespace SunCode.Desktop.ViewModels;

public sealed partial class DesktopViewModel
{
    private TurnFailureItem? _latestProviderCall;
    private TurnFailureItem? _reviewFailure;

    public TurnFailureItem? ReviewFailure
    {
        get => _reviewFailure;
        private set
        {
            if (SetProperty(ref _reviewFailure, value)) NotifyReviewPresentationChanged();
        }
    }

    private void ObserveProviderFailure(string type, AgentEventPayload payload)
    {
        if (type == AgentEventTypes.ProviderExchangeStarted)
        {
            _latestProviderCall = new(payload.TurnId ?? string.Empty, string.Empty, string.Empty,
                payload.ExchangeId ?? string.Empty, payload.Provider ?? string.Empty, payload.ModelId ?? string.Empty);
        }
        else if (type == AgentEventTypes.ProviderExchangeFailed && payload.Error is { } error)
        {
            var call = _latestProviderCall?.ExchangeId == payload.ExchangeId ? _latestProviderCall : null;
            _latestProviderCall = new(payload.TurnId ?? string.Empty, error.Code, error.Message,
                payload.ExchangeId ?? string.Empty, call?.Provider ?? string.Empty, call?.ModelId ?? string.Empty);
        }
        else if (type == AgentEventTypes.ProviderExchangeCompleted)
        {
            _latestProviderCall = null;
        }
    }

    private void SetReviewFailure(string turnId, string? code)
    {
        var failure = _latestProviderCall;
        ReviewFailure = failure is { Message.Length: > 0 } && failure.TurnId == turnId && failure.Code == code
            ? failure
            : NonProviderFailure(turnId, code ?? string.Empty);
    }

    private TurnFailureItem NonProviderFailure(string turnId, string code)
    {
        // Earlier errors may have been recovered. A halted batch can also
        // contain calls that were skipped after the failing call.
        var calls = ToolActivity.Turns.FirstOrDefault(turn => turn.TurnId == turnId)?.Tools;
        var tool = calls?.LastOrDefault(call => call.Error != "computer_batch_halted");
        if (tool is { IsFailed: true, ToolCallId.Length: > 0 } && tool.TurnId == turnId)
        {
            // The SDK records a user denial as user_denied on the call and
            // authorization_denied on the turn. Snapshots can omit the turn code.
            if (tool is { State: "denied", Error: "user_denied" or "authorization_denied" }
                && code is "" or "authorization_denied")
                return new(turnId, "authorization_denied", "", ToolCallId: tool.ToolCallId, ToolName: tool.Name);
            if (code.Length > 0 && tool.Error == code && calls!.Count(call => call.IsFailed && call.Error == code) == 1)
                return new(turnId, code, "", ToolCallId: tool.ToolCallId, ToolName: tool.Name);
        }
        return new(turnId, code, "");
    }

    internal void RefreshReviewFailure()
    {
        if (!HasFailedTurn || ReviewFailure is not { } current) return;
        var turn = ProviderTrace.Turns.FirstOrDefault(item => item.TurnId == current.TurnId);
        var code = current.Code.Length > 0 ? current.Code : turn?.ErrorCode ?? string.Empty;
        var failure = ProviderTrace.FindFailure(current.TurnId, code, current.ExchangeId);
        if (failure is not null) ReviewFailure = failure;
        else if (!current.HasProviderCall) ReviewFailure = NonProviderFailure(current.TurnId, code);
    }

    public async Task OpenFailureDetailsAsync()
    {
        if (!HasFailedTurn || ReviewFailure is not { } failure) return;
        if (failure.HasToolCall)
        {
            ShowToolActivity(failure.TurnId, failure.ToolCallId);
            return;
        }
        if (!failure.HasProviderCall) return;
        Layout.OpenBottomDrawer(WorkspaceBottomDrawer.ProviderTrace);
        await ProviderTrace.RevealFailureAsync(failure.TurnId, failure.ExchangeId, failure.Code);
    }
}
