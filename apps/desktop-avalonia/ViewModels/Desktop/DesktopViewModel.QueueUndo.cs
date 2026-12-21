using Avalonia.Threading;
using SunCode.Sdk.Models;

namespace SunCode.Desktop.ViewModels;

public sealed partial class DesktopViewModel
{
    // A removed steering message may only steer the turn it originally targeted.
    internal sealed class RemovedQueuedInput(string turnId, QueuedMessageSnapshot message)
    {
        public IDisposable? Expiry { get; set; }
        public bool Restoring { get; set; }

        public QueuedMessageSnapshot ForTurn(string activeTurnId) =>
            message.Mode == "steering" && (string.IsNullOrEmpty(activeTurnId) || activeTurnId != turnId)
                ? message with { Mode = "followup" } : message;
    }

    // Removed images remain SDK-owned. Do not silently attach them to a new draft
    // when revisiting the session, even after the Undo notice has expired.
    private readonly HashSet<string> _removedQueueImageIds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, RemovedQueuedInput> _removedInputs = new(StringComparer.Ordinal);
    internal RemovedQueuedInput? RemovedInput => SelectedSession is { } session
        ? _removedInputs.GetValueOrDefault(session.SessionId) : null;
    public bool HasRemovedQueuedInput => RemovedInput is not null;

    internal void RememberRemovedInput(string sessionId, string turnId, QueuedMessageSnapshot message)
    {
        if (_removedInputs.Remove(sessionId, out var previous)) previous.Expiry?.Dispose();
        _removedQueueImageIds.UnionWith(message.ImageIds);
        var removed = new RemovedQueuedInput(turnId, message);
        _removedInputs.Add(sessionId, removed);
        StartUndoExpiry(sessionId, removed);
        if (SelectedSession?.SessionId == sessionId) OnPropertyChanged(nameof(HasRemovedQueuedInput));
    }

    private void StartUndoExpiry(string sessionId, RemovedQueuedInput removed) =>
        removed.Expiry ??= DispatcherTimer.RunOnce(() => ForgetRemovedInput(sessionId, removed), TimeSpan.FromSeconds(10));

    internal void SetQueueUndoPaused(bool paused)
    {
        if (SelectedSession is not { } session || RemovedInput is not { } removed) return;
        if (paused)
        {
            removed.Expiry?.Dispose();
            removed.Expiry = null;
        }
        else StartUndoExpiry(session.SessionId, removed);
    }

    private void ForgetRemovedInput(string sessionId, RemovedQueuedInput removed)
    {
        if (_removedInputs.GetValueOrDefault(sessionId) != removed) return;
        removed.Expiry?.Dispose();
        _removedInputs.Remove(sessionId);
        if (SelectedSession?.SessionId == sessionId) OnPropertyChanged(nameof(HasRemovedQueuedInput));
    }
}
