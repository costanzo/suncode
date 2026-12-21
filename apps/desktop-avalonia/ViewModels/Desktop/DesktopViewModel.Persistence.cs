using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using SunCode.Desktop.Infrastructure;
using SunCode.Desktop.Models;
using SunCode.Sdk;
using SunCode.Sdk.Models;

namespace SunCode.Desktop.ViewModels;

public sealed partial class DesktopViewModel : ObservableObject, IDisposable
{
    private async Task LoadProjectsAsync()
    {
        if (_sdk is null) return;
        var result = await _sdk.GetProjectsAsync();
        Projects.Clear();
        foreach (var item in result.Projects)
        {
            Projects.Add(new ProjectItem(item.ProjectId, item.DisplayName, item.CanonicalRoot));
        }
        OnPropertyChanged(nameof(HasProjects));
    }

    private ProjectItem? MatchOrCreateProject(ProjectRecord opened)
    {
        var projectId = opened.ProjectId;
        if (projectId.Length == 0) return null;

        var project = Projects.FirstOrDefault(item => item.ProjectId == projectId);
        if (project is not null) return project;

        var fallback = new ProjectItem(
            projectId,
            opened.DisplayName,
            opened.CanonicalRoot);

        if (fallback.CanonicalRoot.Length == 0) return null;

        Projects.Add(fallback);
        OnPropertyChanged(nameof(HasProjects));
        return fallback;
    }

    private async Task LoadSessionsAsync(string? preferredSessionId = null)
    {
        if (_sdk is null || SelectedProject is null) return;
        var result = await _sdk.ListSessionsAsync(SelectedProject.ProjectId);
        var sessionStates = result.SessionStates;
        Sessions.Clear();
        ArchivedSessions.Clear();
        foreach (var item in result.Sessions.OrderByDescending(session => !string.IsNullOrWhiteSpace(session.PinAt)))
        {
            var sessionId = item.SessionId;
            var projected = new SessionItem(
                sessionId,
                item.Title ?? string.Empty,
                item.LastActivityAt,
                !string.IsNullOrWhiteSpace(item.PinAt),
                sessionStates.TryGetValue(sessionId, out var state) ? state : string.Empty,
                item.ModelId ?? string.Empty,
                item.ReasoningEffort ?? string.Empty,
                string.Equals(item.Status, "archived", StringComparison.Ordinal));
            if (projected.IsArchived) ArchivedSessions.Add(projected);
            else Sessions.Add(projected);
        }
        RefreshRecentSessionReferences();
        PruneSessionPresentationCache();
        OnPropertyChanged(nameof(HasSessions));
        OnPropertyChanged(nameof(ShowNoSessions));
        OnPropertyChanged(nameof(HasArchivedSessions));
        NotifyRunningSessionsChanged();
        var savedState = RestoreRecentContentState();
        await RestoreSavedChildRecentContentsAsync(savedState);
        var savedSessionId = preferredSessionId
            ?? (savedState.CurrentContentKind == "session" ? savedState.CurrentSessionId : savedState.LastSessionId);
        var session = Sessions.FirstOrDefault(item => item.SessionId == savedSessionId)
            ?? ArchivedSessions.FirstOrDefault(item => item.SessionId == savedSessionId)
            ?? Sessions.FirstOrDefault(item => item.SessionId == SelectedSession?.SessionId)
            ?? ArchivedSessions.FirstOrDefault(item => item.SessionId == SelectedSession?.SessionId)
            ?? Sessions.FirstOrDefault();
        if (preferredSessionId is null && savedState.CurrentContentKind == "file" && savedState.CurrentFilePath is { Length: > 0 } filePath && IsSafeRelativePath(filePath))
        {
            var file = new ExplorerNode(Path.GetFileName(filePath), filePath, "file", savedState.CurrentDependencyId);
            RestoringSavedFile = true;
            await SelectExplorerFileAsync(file);
            RestoringSavedFile = false;
            return;
        }
        if (session is not null && session.SessionId != SelectedSession?.SessionId)
        {
            await SelectSessionAsync(session);
        }
        else if (session is not null)
        {
            SelectedSession = session;
        }
        if (session is null) ClearSession();
    }

    private async Task LoadModelsAsync()
    {
        if (_sdk is null) return;
        var selectedId = SelectedModel?.Id;
        var result = await _sdk.GetModelsAsync();
        _selectedModel = null;
        Models.Clear();
        Providers.Clear();
        foreach (var item in result.Models)
        {
            Models.Add(new ModelItem(
                item.Id,
                item.Provider,
                item.ProviderLabel,
                item.Availability,
                item.Capabilities.ReasoningEffort,
                item.Capabilities.Vision,
                item.Capabilities.ComputerUse,
                item.ApiBase,
                item.DefaultApiBase,
                item.ReasoningEfforts
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .ToArray(),
                item.Limits.MaxInputTokens,
                item.Limits.AutoCompactTokens,
                item.Limits.MaxOutputTokens));
        }
        foreach (var group in Models.GroupBy(model => model.Provider, StringComparer.Ordinal))
        {
            var first = group.First();
            var configuredByCredential = Credentials.Any(item => item.Provider == group.Key && item.Configured);
            Providers.Add(new ProviderItem(
                group.Key,
                string.IsNullOrWhiteSpace(first.ProviderLabel) ? group.Key : first.ProviderLabel,
                configuredByCredential || group.Any(model => model.Configured),
                first.ApiBase,
                first.DefaultApiBase));
        }
        SelectedModel = Models.FirstOrDefault(item => item.Id == selectedId) ?? Models.FirstOrDefault();
        if (SelectedModel is null)
        {
            SelectedReasoningEffort = null;
            OnPropertyChanged(nameof(SelectedModel));
            OnPropertyChanged(nameof(SelectedModelName));
            OnPropertyChanged(nameof(CanSubmit));
            OnPropertyChanged(nameof(IsComposerActionEnabled));
            OnPropertyChanged(nameof(CanCompose));
            OnPropertyChanged(nameof(CanChooseReasoningEffort));
            OnPropertyChanged(nameof(ComposerPlaceholder));
        }
    }

    private async Task LoadAgentsAsync()
    {
        if (_sdk is null) return;
        var result = await _sdk.ListAgentsAsync();
        Agents.Clear();
        foreach (var item in result.Agents)
        {
            Agents.Add(new AgentItem(
                item.Id,
                item.Name,
                item.DisplayName,
                item.Description,
                item.Version,
                item.AllowedTools,
                item.ModelPolicy,
                item.McpPolicy,
                item.CanDelegate,
                item.ToolCallLimit));
        }
    }

    public IEnumerable<ModelItem> ModelsForProvider(string providerId) =>
        Models.Where(model => model.Provider == providerId);

    private async Task LoadCredentialsAsync()
    {
        if (_sdk is null) return;
        var result = await _sdk.GetCredentialsAsync();
        Credentials.Clear();
        foreach (var item in result.Credentials)
        {
            Credentials.Add(new CredentialItem(item.Provider, item.Configured, item.Status, item.Mode, item.MaskedValue, item.Source));
        }
        RefreshProviderConfigurationStates();
    }

    private void RefreshProviderConfigurationStates()
    {
        foreach (var provider in Providers.ToArray())
        {
            var configured = Credentials.Any(item => item.Provider == provider.Id && item.Configured);
            if (configured == provider.Configured) continue;
            var index = Providers.IndexOf(provider);
            if (index >= 0) Providers[index] = provider with { Configured = configured };
        }
    }

    private async Task LoadSettingsAsync()
    {
        if (_sdk is null) return;
        var settings = (await _sdk.GetSettingsAsync(new())).Settings;
        var snapshot = new SettingsSnapshot(settings);
        AppSettings.Apply(snapshot);
        DiagnosticLog.Configure(AppSettings.LogLevel, AppSettings.LogDirectory, AppSettings.LogMaxBytes, AppSettings.LogRetention);
        Network.Apply(snapshot);

        var defaultId = snapshot.String("default_model", string.Empty);
        SelectedModel = Models.FirstOrDefault(model => model.Id == defaultId) ?? SelectedModel;
        DefaultModelId = SelectedModel?.Id;
    }

    // Localized item text is computed on read; re-raise it after the shared locale changes.
    private void OnAppLanguageChanged(string locale)
    {
        RefreshProviderRetryStatus();
        OnPropertyChanged(nameof(ComposerCharacterCount));
        OnPropertyChanged(nameof(ComposerCredentialHint));
        OnPropertyChanged(nameof(ComposerSendLabel));
        OnPropertyChanged(nameof(ComposerSubmitLabel));
        OnPropertyChanged(nameof(QueueCollapseLabel));
        foreach (var item in QueuedInputs) item.OnPropertyChanged(string.Empty);
        foreach (var item in LanguageServers.Servers) item.OnPropertyChanged(string.Empty);
        foreach (var item in Mcp.Servers) item.OnPropertyChanged(string.Empty);
        foreach (var item in Messages) item.OnPropertyChanged(string.Empty);
        Remote.RefreshLocalizedText();
        NotifyReviewPresentationChanged();
        OnPropertyChanged(nameof(PendingApproval));
        OnPropertyChanged(nameof(ChildPendingApproval));
        OnPropertyChanged(nameof(TurnChangeFileCountText));
        ContextUsage.OnPropertyChanged(nameof(ContextUsage.Text));
        PendingQuestion?.OnPropertyChanged(nameof(PendingQuestionItem.AnsweredText));
        OnPropertyChanged(nameof(ReviewFailure));
        ProviderTrace.RefreshLocalizedText();
    }

    private async Task LoadSessionControlAsync(string sessionId, long loadVersion)
    {
        if (_sdk is null || SelectedProject is null) return;
        var result = await _sdk.GetSettingsAsync(new(SelectedProject.ProjectId, sessionId));
        if (!IsCurrentSessionLoad(sessionId, loadVersion)) return;
        var setting = result.Settings.FirstOrDefault(item => item.Key == "full_control");
        FullControlEnabled = setting is not null
            && setting.Value.ValueKind is JsonValueKind.True or JsonValueKind.False
            && setting.Value.GetBoolean();
    }

    internal static SessionSnapshotProjection ProjectSnapshot(SessionSnapshot snapshot) =>
        SessionSnapshotProjector.ProjectSnapshot(snapshot);
    internal static string FormatDuration(string startedAt, string completedAt, string state = "") =>
        SessionSnapshotProjector.FormatDuration(startedAt, completedAt, state);
    internal static string FormatCompletionTime(string completedAt) =>
        SessionSnapshotProjector.FormatCompletionTime(completedAt);
    internal static IReadOnlyList<string> MessageImageIds(AgentMessage message) =>
        SessionSnapshotProjector.MessageImageIds(message);
    private static string BoundedPreview(string text) => SessionSnapshotProjector.BoundedPreview(text);
    private static string MessageText(AgentMessage message) => message.Text;
    private static bool IsTerminalTurnState(string state) => TurnStates.IsTerminal(state);

    internal void ApplySnapshot(SessionSnapshotProjection projection, bool preserveLoadedMessages = false)
    {
        ClearProviderRetryStatus();
        if (!preserveLoadedMessages || Messages.Count == 0)
        {
            _appliedMessageIds.Clear();
            foreach (var message in projection.Messages)
            {
                if (message.MessageId.Length > 0) _appliedMessageIds.Add(message.MessageId);
            }
            DisposeMessages();
            Messages = new BulkObservableCollection<MessageItem>(projection.Messages);
            _hasMoreMessages = projection.HasMoreMessages;
            _oldestMessageCreatedAt = projection.OldestMessageCreatedAt;
            _oldestMessageId = projection.OldestMessageId;
        }
        else
        {
            var existingById = Messages
                .Where(message => message.MessageId.Length > 0)
                .ToDictionary(message => message.MessageId, StringComparer.Ordinal);
            var newMessages = projection.Messages
                .Where(message =>
                {
                    if (message.MessageId.Length == 0 || !_appliedMessageIds.Contains(message.MessageId)) return true;
                    if (!existingById.TryGetValue(message.MessageId, out var existing)) return false;
                    existing.Text = message.Text;
                    existing.CanBeFinalAssistant = message.CanBeFinalAssistant;
                    existing.SetTurnChangeCounts(message.AddedFileCount, message.EditedFileCount, message.DeletedFileCount);
                    existing.Streaming = false;
                    return false;
                })
                .Where(message => message.MessageId.Length == 0 || _appliedMessageIds.Add(message.MessageId))
                .ToArray();
            foreach (var message in newMessages) Messages.Add(message);
        }
        _sessionImages = projection.Images ?? new Dictionary<string, SessionImage>(StringComparer.Ordinal);
        if (!preserveLoadedMessages || Messages.Count == projection.Messages.Count)
            OnPropertyChanged(nameof(HasMoreMessages));
        ToolActivity.ReplaceAll(projection.ToolActivityTurns);
        SyncActiveToolRow();
        Activities.ReplaceAll(projection.Activities);
        SetTurnChanges(projection.TurnChangesTurnId, projection.TurnChanges);
        CurrentTodos.ReplaceAll(projection.CurrentTodos);
        PendingApproval = projection.PendingApproval;
        PendingQuestion = projection.PendingQuestion;
        ActiveTurnId = projection.ActiveTurnId;
        ActiveTurnState = projection.ActiveTurnState;
        LastTurnId = projection.ToolActivityTurns.LastOrDefault()?.TurnId ?? string.Empty;
        _latestProviderCall = null;
        if (!HasFailedTurn) ReviewFailure = null;
        else if (ReviewFailure?.TurnId != LastTurnId) SetReviewFailure(LastTurnId, null);
        NotifyReviewPresentationChanged();
        var activeActivityTurn = ToolActivity.Turns.LastOrDefault(item => item.TurnId == projection.ActiveTurnId);
        UpdateActiveTurnTiming(projection.ActiveTurnId, activeActivityTurn?.StartedAt);
        OnPropertyChanged(nameof(HasMessages));
        NotifyAssistantStreamingChanged();
        OnPropertyChanged(nameof(HasActivities));
        OnPropertyChanged(nameof(HasCurrentTodos));
    }

    public async Task<bool> LoadOlderMessagesAsync()
    {
        if (_sdk is null || SelectedSession is null || !_hasMoreMessages || _isLoadingOlderMessages) return false;
        var sessionId = SelectedSession.SessionId;
        var loadVersion = _sessionLoadVersion;
        _isLoadingOlderMessages = true;
        OnPropertyChanged(nameof(IsLoadingOlderMessages));
        try
        {
            IReadOnlyList<MessageItem> unseen = [];
            SessionMessagePage? page;
            do
            {
                page = await _sdk.LoadSessionMessagePageAsync(sessionId, 10, _oldestMessageCreatedAt, _oldestMessageId);
                if (!IsCurrentSessionLoad(sessionId, loadVersion)) return false;
                var older = SessionSnapshotProjector.ProjectOlderMessages(page.Messages, Messages.Count, _sessionImages);
                unseen = older.Where(item => item.MessageId.Length == 0 || _appliedMessageIds.Add(item.MessageId)).ToArray();
                _oldestMessageCreatedAt = page.OldestCreatedAt;
                _oldestMessageId = page.OldestMessageId;
                _hasMoreMessages = page.HasMore;
            } while (unseen.Count == 0 && _hasMoreMessages && _oldestMessageCreatedAt is not null && _oldestMessageId is not null);
            PrependOlderMessages(unseen);
            OnPropertyChanged(nameof(HasMoreMessages));
            OnPropertyChanged(nameof(HasMessages));
            return unseen.Count > 0;
        }
        finally
        {
            _isLoadingOlderMessages = false;
            OnPropertyChanged(nameof(IsLoadingOlderMessages));
        }
    }

    /// <summary>
    /// Prepends a paged batch. Paged messages carry no turn timing, so each loaded
    /// turn's final response takes its duration and completion time from the
    /// snapshot's turn list.
    /// </summary>
    internal void PrependOlderMessages(IReadOnlyList<MessageItem> loaded)
    {
        Messages.InsertRangeAtStart(loaded);
        foreach (var turnId in loaded.Select(item => item.TurnId).Where(id => id.Length > 0).Distinct(StringComparer.Ordinal))
        {
            var finalAssistant = Messages.LastOrDefault(item => item.TurnId == turnId && item.IsAssistant && item.CanBeFinalAssistant);
            foreach (var assistant in loaded.Where(item => item.TurnId == turnId && item.IsAssistant && item != finalAssistant))
                assistant.IsFinalAssistant = false;
            if (finalAssistant is null || !loaded.Contains(finalAssistant)) continue;
            if (ToolActivity.Turns.FirstOrDefault(item => item.TurnId == turnId) is not { } activityTurn) continue;
            finalAssistant.DurationText = FormatDuration(activityTurn.StartedAt, activityTurn.CompletedAt, activityTurn.State);
            finalAssistant.CompletionTimeText = FormatCompletionTime(activityTurn.CompletedAt);
        }
    }

    public void ShowToolActivity(string turnId, string toolCallId)
    {
        if (!ToolActivity.TrySelect(turnId, toolCallId)) return;
        Layout.OpenBottomDrawer(WorkspaceBottomDrawer.ToolActivity);
        ToolActivity.RequestDetailFocus();
    }

    /// <summary>Opens the turn diff drawer on one turn, optionally focused on one file.</summary>
    public Task OpenTurnDiffAsync(string turnId, string? path = null)
    {
        if (SelectedSession is not { } session || turnId.Length == 0) return Task.CompletedTask;
        Layout.OpenBottomDrawer(WorkspaceBottomDrawer.TurnDiff);
        return TurnDiff.LoadAsync(session.SessionId, turnId, path);
    }

    private ToolActivityTurnItem EnsureToolActivityTurn(string turnId, string preview = "") =>
        ToolActivity.EnsureTurn(turnId, string.IsNullOrWhiteSpace(preview) ? string.Empty : BoundedPreview(preview));

    private void SyncActiveToolRow()
    {
        foreach (var row in Messages.Where(item => item.IsTool).ToArray()) Messages.Remove(row);
        if (ToolActivity.ActiveTool is not { } active) return;
        var (activeTurn, activeTool) = active;
        Messages.Add(new MessageItem
        {
            Role = "tool",
            Kind = "tool",
            Text = activeTool.DisplayName,
            ContentSequence = Messages.Count + 1,
            TurnId = activeTurn.TurnId,
            ToolCallId = activeTool.ToolCallId,
            ToolName = activeTool.Name,
            ToolState = activeTool.State,
            ToolRequest = activeTool.Request,
            ToolError = activeTool.Error,
            IsWorkingDuration = true,
            DurationText = FormatDuration(activeTurn.StartedAt, string.Empty, activeTurn.State)
        });
    }

    private void UpdateActiveTurnTiming(string turnId, string? startedAt)
    {
        if (string.IsNullOrWhiteSpace(turnId) || IsTerminalTurnState(ActiveTurnState))
        {
            _activeTurnStartedAt = null;
            _activeTurnTimingTurnId = string.Empty;
            _conversationDurationTimer.Stop();
        }
        else if (_activeTurnStartedAt is null || !string.Equals(_activeTurnTimingTurnId, turnId, StringComparison.Ordinal))
        {
            _activeTurnStartedAt = DateTimeOffset.TryParse(startedAt, out var parsed) ? parsed : DateTimeOffset.Now;
            _activeTurnTimingTurnId = turnId;
            _conversationDurationTimer.Start();
        }
        else if (DateTimeOffset.TryParse(startedAt, out var updated))
        {
            _activeTurnStartedAt = updated;
        }
        OnPropertyChanged(nameof(ActiveTurnDurationText));
        RefreshConversationDuration();
    }

    private void ConversationDurationTick(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(ActiveTurnDurationText));
        RefreshConversationDuration();
    }

    private void RefreshConversationDuration()
    {
        RefreshProviderRetryStatus();
        var row = Messages.FirstOrDefault(item => item.IsWorkingDuration);
        if (row is not null) row.DurationText = ActiveTurnDurationText;
    }
}
