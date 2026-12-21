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

namespace SunCode.Desktop.ViewModels;

public sealed partial class DesktopViewModel : ObservableObject, IDisposable, IViewModelHost, IProviderTraceHost
{

    private readonly object _initializationGate = new();
    private AgentSdk? _sdk;
    private Task? _initializationTask;
    private IDisposable? _subscription;
    private BulkObservableCollection<MessageItem> _messages = [];
    private ProjectItem? _selectedProject;
    private ProjectItem? _openingProject;
    private bool _isProjectOpeningVisible;
    private SessionItem? _selectedSession;
    private ModelItem? _selectedModel;
    private IReadOnlyList<ComposerAttachment> _submittedAttachments = [];
    private string? _selectedReasoningEffort;
    private readonly HashSet<string> _appliedMessageIds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, bool> _inFlightSubmissions = new(StringComparer.Ordinal);
    private ApprovalItem? _pendingApproval;
    private PendingQuestionItem? _pendingQuestion;
    private string _connectionState = "disconnected";
    private string _statusText = "Starting local agent...";
    private string _composerText = string.Empty;
    private string _activeTurnId = string.Empty;
    private string _providerRetryText = string.Empty;
    private string _activeTurnState = string.Empty;
    private string _lastTurnId = string.Empty;
    internal const int DefaultToolCallLimit = 64;
    internal const int MaxToolCallLimit = 256;
    private int _toolCallLimit = DefaultToolCallLimit;
    private string _diagnosticsText = "Diagnostics unavailable";
    private string _sessionLoadError = string.Empty;
    private bool _fullControlEnabled;
    private bool _turnChangesExpanded;
    private long _sessionLoadVersion;
    private long _childSessionsLoadVersion;
    private string? _loadedSessionId;
    private bool _hasMoreMessages;
    private bool _isLoadingOlderMessages;
    private string? _oldestMessageCreatedAt;
    private string? _oldestMessageId;
    private IReadOnlyDictionary<string, SunCode.Sdk.Models.SessionImage> _sessionImages = new Dictionary<string, SunCode.Sdk.Models.SessionImage>(StringComparer.Ordinal);
    private ChildSessionItem? _selectedChildSession;
    private ApprovalItem? _childPendingApproval;
    private bool _isBusy;
    private bool _isSessionLoading;
    private bool _isSessionLoadingVisible;
    private bool _disposed;
    private bool _queuedInputsCollapsed;
    private readonly DispatcherTimer _conversationDurationTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private DateTimeOffset? _activeTurnStartedAt;
    private string _activeTurnTimingTurnId = string.Empty;

    public event Action? SessionEntered;
    public event Action<string>? SessionLeaving;

    public AppSettingsViewModel AppSettings { get; }
    public McpServersViewModel Mcp { get; }
    public LanguageServersViewModel LanguageServers { get; }
    public NetworkSettingsViewModel Network { get; }
    public RemoteServerViewModel Remote { get; }
    public GitReviewViewModel Git { get; }
    public TurnDiffViewModel TurnDiff { get; }
    public ProviderTraceViewModel ProviderTrace { get; }
    public BrowserRuntimeViewModel Browser { get; }
    public ComputerRuntimeViewModel Computer { get; }
    public WorkspaceLayoutViewModel Layout { get; }
    public ProviderTrafficViewModel ProviderTraffic { get; } = new();
    public ContextUsageViewModel ContextUsage { get; }
    public bool IsProviderTrafficVisible => IsProjectOpen;
    public ToolActivityViewModel ToolActivity { get; } = new();
    public TerminalViewModel Terminal { get; }
    public ObservableCollection<ProjectItem> Projects { get; } = [];
    public ObservableCollection<SessionItem> Sessions { get; } = [];
    public ObservableCollection<SessionItem> ArchivedSessions { get; } = [];
    public ObservableCollection<ProviderItem> Providers { get; } = [];
    public ObservableCollection<ModelItem> Models { get; } = [];
    public IReadOnlyList<string> ReasoningEffortOptions =>
        SelectedModel?.ReasoningEfforts is { Count: > 0 } efforts
            ? efforts
            : ["low", "medium", "high"];
    public ObservableCollection<CredentialItem> Credentials { get; } = [];
    public ObservableCollection<AgentItem> Agents { get; } = [];
    public ObservableCollection<ComposerAttachment> ComposerAttachments { get; } = [];
    public ObservableCollection<QueuedInputItem> QueuedInputs { get; } = [];
    public string QueueCollapseLabel => QueuedInputsCollapsed
        ? LocalizationService.GetString("LocQueueExpand", "Expand queued messages")
        : LocalizationService.GetString("LocQueueCollapse", "Collapse queued messages");
    public bool QueuedInputsCollapsed
    {
        get => _queuedInputsCollapsed;
        set
        {
            if (!SetProperty(ref _queuedInputsCollapsed, value)) return;
            OnPropertyChanged(nameof(QueueCollapseLabel));
        }
    }
    public bool HasQueuedInputs => QueuedInputs.Count > 0;
    public bool HasComposerInput => !string.IsNullOrWhiteSpace(ComposerText) || ComposerAttachments.Count > 0;
    public bool IsComposerStopAction => IsTurnActive && !HasComposerInput;
    public bool ShowDraftStop => IsTurnActive && HasComposerInput;
    public bool IsComposerSendAction => !IsComposerStopAction;
    public bool IsComposerActionEnabled => CanSubmit || IsComposerStopAction;
    public string ComposerSubmitLabel => IsComposerStopAction
        ? LocalizationService.GetString("LocStopTurn", "Stop turn") : ComposerSendLabel;
    public string ComposerSendLabel => IsTurnActive
        ? LocalizationService.GetString("LocComposerQueue", "Queue follow-up")
        : LocalizationService.GetString("LocSendMessage", "Send message");
    public string ComposerCredentialHint => string.Format(
        LocalizationService.GetString("LocComposerNeedsKey", "{0} requires an API key."),
        string.IsNullOrWhiteSpace(SelectedModel?.ProviderLabel) ? SelectedModel?.Provider : SelectedModel.ProviderLabel);
    public string ComposerCharacterCount => string.Format(
        LocalizationService.GetString("LocComposerCharacters", "{0} characters"), ComposerText.Length);
    public bool HasUnsupportedDraftImages => !IsTurnActive && SelectedModel is { Configured: true, SupportsVision: false }
        && ComposerAttachments.Count > 0;
    public BulkObservableCollection<MessageItem> Messages
    {
        get => _messages;
        private set
        {
            if (ReferenceEquals(_messages, value)) return;
            _messages = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasMessages));
            NotifyAssistantStreamingChanged();
        }
    }
    public bool HasMoreMessages => _hasMoreMessages;
    public bool IsLoadingOlderMessages => _isLoadingOlderMessages;
    public BulkObservableCollection<ActivityItem> Activities { get; } = [];
    public BulkObservableCollection<TodoItem> CurrentTodos { get; } = [];
    ///<summary>Net file changes of the latest turn, shown in the review sidebar.</summary>
    public BulkObservableCollection<TurnChangeItem> TurnChanges { get; } = [];
    public string TurnChangesTurnId { get; private set; } = string.Empty;
    public ObservableCollection<ChildSessionItem> ChildSessions { get; } = [];
    public ObservableCollection<ChildSessionTimelineItem> ChildSessionTimeline { get; } = [];

    public ProjectItem? SelectedProject
    {
        get => _selectedProject;
        private set
        {
            if (SetProperty(ref _selectedProject, value))
            {
                OnPropertyChanged(nameof(IsProjectOpen));
                OnPropertyChanged(nameof(IsProviderTrafficVisible));
                OnPropertyChanged(nameof(ProjectTitle));
                Mcp.OnProjectChanged();
                Git.OnProjectChanged();
            }
        }
    }

    internal void SetSelectedProjectForTests(ProjectItem project) => SelectedProject = project;
    internal void ClearSessionForTests() => ClearSession();

    public SessionItem? SelectedSession
    {
        get => _selectedSession;
        private set
        {
            if (ReferenceEquals(_selectedSession, value)) return;
            var sessionChanged = _selectedSession?.SessionId != value?.SessionId;
            if (sessionChanged)
            {
                ClearProviderRetryStatus();
                SetQueueUndoPaused(false);
            }
            _selectedSession = value;
            if (sessionChanged) OnPropertyChanged(nameof(HasRemovedQueuedInput));
            OnPropertyChanged();
            OnPropertyChanged(nameof(SessionTitle));
            NotifyCurrentContentChanged();
            OnPropertyChanged(nameof(CanSubmit));
            OnPropertyChanged(nameof(IsComposerActionEnabled));
            OnPropertyChanged(nameof(CanCompose));
            OnPropertyChanged(nameof(CanChooseModel));
            OnPropertyChanged(nameof(CanChooseReasoningEffort));
            OnPropertyChanged(nameof(HasSelectedSession));
            OnPropertyChanged(nameof(ShowNoSessionSelected));
            OnPropertyChanged(nameof(ShowChatInput));
            OnPropertyChanged(nameof(ComposerPlaceholder));
            OnPropertyChanged(nameof(IsModelUnavailable));
            if (sessionChanged) ProviderTrace.OnSessionChanged();
            SaveProjectUiState(saved => SaveCurrentContentState(saved));
        }
    }

    public ModelItem? SelectedModel
    {
        get => _selectedModel;
        set
        {
            if (SetProperty(ref _selectedModel, value))
            {
                if (value?.SupportsReasoningEffort != true)
                {
                    SelectedReasoningEffort = null;
                }
                else if (SelectedReasoningEffort is null || !ReasoningEffortOptions.Contains(SelectedReasoningEffort))
                {
                    SelectedReasoningEffort = ReasoningEffortOptions.FirstOrDefault();
                }
                OnPropertyChanged(nameof(CanSubmit));
                OnPropertyChanged(nameof(IsComposerActionEnabled));
                OnPropertyChanged(nameof(CanCompose));
                OnPropertyChanged(nameof(SelectedModelName));
                OnPropertyChanged(nameof(CanChooseReasoningEffort));
                OnPropertyChanged(nameof(ReasoningEffortOptions));
                OnPropertyChanged(nameof(CanAttachImages));
                OnPropertyChanged(nameof(ComposerPlaceholder));
                OnPropertyChanged(nameof(IsModelUnavailable));
                OnPropertyChanged(nameof(ComposerCredentialHint));
                OnPropertyChanged(nameof(HasUnsupportedDraftImages));
                ContextUsage.Reset();
            }
        }
    }

    public string? SelectedReasoningEffort
    {
        get => _selectedReasoningEffort;
        set
        {
            var normalized = SelectedModel?.SupportsReasoningEffort == true
                && value is not null
                && ReasoningEffortOptions.Contains(value, StringComparer.Ordinal)
                ? value
                : null;
            if (SetProperty(ref _selectedReasoningEffort, normalized)) OnPropertyChanged(nameof(CanChooseReasoningEffort));
        }
    }

    public ApprovalItem? PendingApproval
    {
        get => _pendingApproval;
        internal set
        {
            if (SetProperty(ref _pendingApproval, value))
            {
                OnPropertyChanged(nameof(HasPendingApproval));
                OnPropertyChanged(nameof(ReviewGutterAttention));
                NotifyReviewPresentationChanged();
            }
        }
    }

    public PendingQuestionItem? PendingQuestion
    {
        get => _pendingQuestion;
        internal set
        {
            // A waiting request is immutable. Refreshes of it retain the shared answer draft.
            if (value is not null && _pendingQuestion?.RequestId == value.RequestId
                && _pendingQuestion.TurnId == value.TurnId) return;
            if (SetProperty(ref _pendingQuestion, value))
            {
                OnPropertyChanged(nameof(HasPendingQuestion));
                OnPropertyChanged(nameof(ReviewGutterAttention));
                NotifyReviewPresentationChanged();
            }
        }
    }

    public string ConnectionState
    {
        get => _connectionState;
        private set
        {
            if (SetProperty(ref _connectionState, value))
            {
                OnPropertyChanged(nameof(CanOpenProjects));
                OnPropertyChanged(nameof(CanCompose));
                OnPropertyChanged(nameof(CanSubmit));
                OnPropertyChanged(nameof(IsComposerActionEnabled));
                OnPropertyChanged(nameof(CanAttachImages));
                OnPropertyChanged(nameof(CanChooseModel));
                OnPropertyChanged(nameof(CanChooseReasoningEffort));
            }
        }
    }
    public string StatusText { get => _statusText; private set => SetProperty(ref _statusText, value); }
    public void ReportPresentationError(string message) => StatusText = message;
    public string ComposerText
    {
        get => _composerText;
        set
        {
            if (!SetProperty(ref _composerText, value ?? string.Empty)) return;
            OnPropertyChanged(nameof(ComposerCharacterCount));
            NotifyComposerActionsChanged();
        }
    }

    private void NotifyComposerActionsChanged()
    {
        OnPropertyChanged(nameof(CanSubmit));
        OnPropertyChanged(nameof(HasComposerInput));
        OnPropertyChanged(nameof(HasUnsupportedDraftImages));
        OnPropertyChanged(nameof(IsComposerStopAction));
        OnPropertyChanged(nameof(ShowDraftStop));
        OnPropertyChanged(nameof(IsComposerSendAction));
        OnPropertyChanged(nameof(IsComposerActionEnabled));
        OnPropertyChanged(nameof(ComposerSubmitLabel));
    }

    public string ActiveTurnId
    {
        get => _activeTurnId;
        private set
        {
            if (!SetProperty(ref _activeTurnId, value)) return;
            ClearProviderRetryStatus();
            OnPropertyChanged(nameof(IsTurnActive));
            OnPropertyChanged(nameof(IsTurnIndicatorDots));
            OnPropertyChanged(nameof(CanCompose));
            OnPropertyChanged(nameof(CanChooseReasoningEffort));
            OnPropertyChanged(nameof(CanAttachImages));
            OnPropertyChanged(nameof(ComposerSendLabel));
            OnPropertyChanged(nameof(ComposerPlaceholder));
            NotifyComposerActionsChanged();
            foreach (var queued in QueuedInputs) queued.IsTurnActive = IsTurnActive;
            NotifyReviewPresentationChanged();
        }
    }
    public string ActiveTurnState { get => _activeTurnState; private set { if (SetProperty(ref _activeTurnState, value)) { OnPropertyChanged(nameof(IsTurnCompacting)); OnPropertyChanged(nameof(IsTurnThinking)); OnPropertyChanged(nameof(IsTurnIndicatorDots)); OnPropertyChanged(nameof(HasFailedTurn)); NotifyReviewPresentationChanged(); } } }
    public string ActiveTurnDurationText => _activeTurnStartedAt is { } started
        ? FormatDuration(started.ToString("O"), string.Empty, ActiveTurnState)
        : string.Empty;
    public string LastTurnId { get => _lastTurnId; private set => SetProperty(ref _lastTurnId, value); }
    public int ToolCallLimit { get => _toolCallLimit; private set => SetProperty(ref _toolCallLimit, value); }
    public string DiagnosticsText { get => _diagnosticsText; private set => SetProperty(ref _diagnosticsText, value); }
    public bool FullControlEnabled { get => _fullControlEnabled; private set => SetProperty(ref _fullControlEnabled, value); }
    public string SessionLoadError
    {
        get => _sessionLoadError;
        private set
        {
            if (!SetProperty(ref _sessionLoadError, value)) return;
            OnPropertyChanged(nameof(HasSessionLoadError));
            OnPropertyChanged(nameof(CanSubmit));
            OnPropertyChanged(nameof(IsComposerActionEnabled));
            OnPropertyChanged(nameof(CanCompose));
            OnPropertyChanged(nameof(CanChooseModel));
            OnPropertyChanged(nameof(CanChooseReasoningEffort));
        }
    }
    // Provider events consult the drawer state owned by Layout.
    private bool ProviderTraceVisible => Layout.ProviderTraceVisible;
    public ChildSessionItem? SelectedChildSession
    {
        get => _selectedChildSession;
        private set
        {
            if (!SetProperty(ref _selectedChildSession, value)) return;
            OnPropertyChanged(nameof(IsChildSessionVisible));
            OnPropertyChanged(nameof(IsConversationVisible));
            OnPropertyChanged(nameof(IsEditorVisible));
            OnPropertyChanged(nameof(HasSelectedChildSession));
            OnPropertyChanged(nameof(ChildSessionTitle));
            NotifyCurrentContentChanged();
        }
    }
    public ApprovalItem? ChildPendingApproval
    {
        get => _childPendingApproval;
        internal set
        {
            if (SetProperty(ref _childPendingApproval, value))
            {
                OnPropertyChanged(nameof(HasChildPendingApproval));
                OnPropertyChanged(nameof(ChildSessionsGutterAttention));
            }
        }
    }
    public bool IsBusy { get => _isBusy; private set => SetProperty(ref _isBusy, value); }
    public bool IsSessionLoading
    {
        get => _isSessionLoading;
        private set
        {
            if (!SetProperty(ref _isSessionLoading, value)) return;
            if (!value) IsSessionLoadingVisible = false;
            OnPropertyChanged(nameof(CanSubmit));
            OnPropertyChanged(nameof(IsComposerActionEnabled));
            OnPropertyChanged(nameof(CanCompose));
            OnPropertyChanged(nameof(CanChooseModel));
        }
    }
    public bool IsSessionLoadingVisible
    {
        get => _isSessionLoadingVisible;
        private set { if (SetProperty(ref _isSessionLoadingVisible, value)) OnPropertyChanged(nameof(IsWorkspaceLoadingVisible)); }
    }
    
    public bool IsProjectOpening => _openingProject is not null;
    public bool IsWorkspaceLoadingVisible => IsSessionLoadingVisible || _isProjectOpeningVisible;
    public bool ShowNoSessionSelected => !HasSelectedSession && !IsProjectOpening;
    public bool ShowNoSessions => !HasSessions && !IsProjectOpening;

    public bool IsProjectOpen => SelectedProject is not null;
    public bool CanOpenProjects => ConnectionState == "connected";
    public bool HasProjects => Projects.Count > 0;
    public bool HasSessions => Sessions.Count > 0;
    public bool HasArchivedSessions => ArchivedSessions.Count > 0;
    public bool HasMessages => Messages.Count > 0;
    public bool HasActivities => Activities.Count > 0;
    public bool HasCurrentTodos => CurrentTodos.Count > 0;
    public bool IsReviewTodosVisible => HasCurrentTodos;
    public bool HasChildSessions => ChildSessions.Count > 0;
    public bool HasSelectedChildSession => SelectedChildSession is not null;
    public bool HasChildPendingApproval => ChildPendingApproval is not null;
    public bool ReviewGutterAttention => (HasPendingApproval || HasPendingQuestion) && !Layout.ReviewSurfaceVisible;
    public bool ChildSessionsGutterAttention => HasChildPendingApproval && !Layout.EffectiveChildSessionsVisible;
    public bool IsChildSessionVisible => SelectedChildSession is not null;
    public string ChildSessionTitle => SelectedChildSession?.Title ?? string.Empty;
    public bool HasSessionLoadError => !string.IsNullOrWhiteSpace(SessionLoadError);
    public bool HasSelectedSession => SelectedSession is not null;
    public bool ShowChatInput => SelectedSession is not null && !SelectedSession.IsArchived;
    public bool HasPendingApproval => PendingApproval is not null;
    public bool HasPendingQuestion => PendingQuestion is not null;
    public bool HasTurnChanges => TurnChanges.Count > 0;
    public string TurnChangeFileCountText => ChangePath.FileCount(TurnChanges.Count);
    public string ReviewTodoCountText => CurrentTodos.Count == 1
        ? LocalizationService.GetString("LocReviewOneItem", "1 item")
        : string.Format(LocalizationService.GetString("LocReviewItemCount", "{0} items"), CurrentTodos.Count);
    public int TurnChangeAddedCount => TurnChanges.Count(change => change.IsAdded);
    public int TurnChangeEditedCount => TurnChanges.Count(change => change.IsModified);
    public int TurnChangeDeletedCount => TurnChanges.Count(change => change.IsDeleted);
    public bool HasTurnChangeDeletions => TurnChangeDeletedCount > 0;
    public bool TurnChangesExpanded { get => _turnChangesExpanded; set => SetProperty(ref _turnChangesExpanded, value); }
    public bool IsTurnActive => !string.IsNullOrWhiteSpace(ActiveTurnId);
    public bool IsTurnCompacting => ActiveTurnState == "compacting";
    public bool IsTurnThinking => ActiveTurnState == "calling_model" && !IsAssistantStreaming && !IsProviderRetrying;
    public bool IsAssistantStreaming => Messages.Any(message => message.Streaming);
    public bool IsTurnIndicatorDots => IsTurnActive && !IsTurnThinking && !IsTurnCompacting && !IsAssistantStreaming && !IsProviderRetrying;
    public bool IsProviderRetrying => IsTurnActive && !string.IsNullOrEmpty(ProviderRetryText);
    public string ProviderRetryText
    {
        get => _providerRetryText;
        private set
        {
            if (!SetProperty(ref _providerRetryText, value)) return;
            OnPropertyChanged(nameof(IsProviderRetrying));
            NotifyAssistantStreamingChanged();
        }
    }
    public bool HasFailedTurn => ActiveTurnState == "failed";
    public bool IsReviewCancelled => ActiveTurnState == "cancelled";
    public string ReviewStatusState => HasFailedTurn ? (ReviewFailure?.IsDenied == true ? "denied" : "failed")
        : IsReviewCancelled ? "cancelled" : HasPendingApproval ? "approval" : HasPendingQuestion ? "question"
        : IsTurnCompacting ? "compacting" : IsTurnActive ? "running" : "idle";
    public string ReviewHeadingText => ReviewStatusState switch
    {
        "denied" or "failed" or "cancelled" => LocalizationService.GetString("LocReviewStopped", "Turn stopped"),
        "approval" => LocalizationService.GetString("LocReviewAwaitingApproval", "Awaiting approval"),
        "question" => LocalizationService.GetString("LocReviewAwaitingAnswer", "Awaiting answer"),
        "compacting" => LocalizationService.GetString("LocCompactingContext", "Compacting context"),
        "running" => LocalizationService.GetString("LocReviewActive", "1 active process"),
        _ when HasTurnChanges || HasCurrentTodos => LocalizationService.GetString("LocReviewLatest", "Latest turn"),
        _ => LocalizationService.GetString("LocReviewIdle", "No active process")
    };
    public string ReviewStatusText => ReviewStatusState switch
    {
        "denied" => LocalizationService.GetString("LocReviewDenied", "Approval denied"),
        "approval" => LocalizationService.GetString("LocWaitingForApproval", "Waiting for approval"),
        "question" => LocalizationService.GetString("LocWaitingForAnswer", "The agent is waiting for your answer"),
        "cancelled" => LocalizationService.GetString("LocReviewCancelled", "You stopped this turn. Send another message to continue."),
        "failed" => LocalizationService.GetString("LocTurnFailed", "Turn failed"),
        "compacting" => LocalizationService.GetString("LocCompactingConversationContext", "Compacting conversation context"),
        "running" => LocalizationService.GetString("LocAgentRunning", "Agent running"),
        "idle" => LocalizationService.GetString("LocAgentIdle", "Agent is idle"),
        _ => ReviewHeadingText
    };
    public bool IsReviewIdle => ReviewStatusState == "idle";
    public bool ShowReviewEmpty => IsReviewIdle && !HasTurnChanges && !HasCurrentTodos;
    public bool IsReviewRunning => ReviewStatusState == "running";
    public bool ShowReviewActivity => IsReviewRunning || (IsReviewWaiting && IsTurnActive);
    public bool IsReviewCompacting => IsTurnCompacting;
    public bool IsReviewApproval => ReviewStatusState == "approval";
    public bool IsReviewQuestion => ReviewStatusState == "question";
    public bool IsReviewWaiting => IsReviewApproval || IsReviewQuestion;
    public bool IsReviewFailed => HasFailedTurn;
    public bool IsReviewChangesVisible => HasTurnChanges;
    public bool CanCompose => (ConnectionState == "connected" || IsSessionLoading) && SelectedSession is not null && !SelectedSession.IsArchived && SelectedModel?.Configured == true && !HasSessionLoadError;
    public bool CanSubmit => CanCompose && HasComposerInput && !IsSessionLoading && !HasUnsupportedDraftImages;
    public bool CanChooseModel => (ConnectionState == "connected" || IsSessionLoading) && SelectedSession is not null && !SelectedSession.IsArchived && !HasSessionLoadError;
    public bool CanChooseReasoningEffort => CanCompose && SelectedModel?.SupportsReasoningEffort == true;
    public bool CanAttachImages => CanCompose && SelectedModel?.SupportsVision == true;

    private void NotifyAssistantStreamingChanged()
    {
        OnPropertyChanged(nameof(IsAssistantStreaming));
        OnPropertyChanged(nameof(IsTurnIndicatorDots));
        OnPropertyChanged(nameof(IsTurnThinking));
    }

    private void UpdateContextUsage(SunCode.Sdk.Models.AgentUsage usage) => ContextUsage.Update(usage);

    private void NotifyReviewPresentationChanged()
    {
        OnPropertyChanged(nameof(ReviewHeadingText));
        OnPropertyChanged(nameof(ReviewStatusText));
        OnPropertyChanged(nameof(ReviewStatusState));
        OnPropertyChanged(nameof(IsReviewIdle));
        OnPropertyChanged(nameof(ShowReviewEmpty));
        OnPropertyChanged(nameof(IsReviewCancelled));
        OnPropertyChanged(nameof(ShowReviewActivity));
        OnPropertyChanged(nameof(LatestActivityText));
        OnPropertyChanged(nameof(ReviewTodoCountText));
        OnPropertyChanged(nameof(IsReviewRunning));
        OnPropertyChanged(nameof(IsReviewCompacting));
        OnPropertyChanged(nameof(IsReviewApproval));
        OnPropertyChanged(nameof(IsReviewQuestion));
        OnPropertyChanged(nameof(IsReviewWaiting));
        OnPropertyChanged(nameof(IsReviewFailed));
        OnPropertyChanged(nameof(IsReviewChangesVisible));
        OnPropertyChanged(nameof(IsReviewTodosVisible));
    }

    private void NotifyTurnChangesChanged()
    {
        OnPropertyChanged(nameof(TurnChangesTurnId));
        OnPropertyChanged(nameof(HasTurnChanges));
        OnPropertyChanged(nameof(TurnChangeFileCountText));
        OnPropertyChanged(nameof(TurnChangeAddedCount));
        OnPropertyChanged(nameof(TurnChangeEditedCount));
        OnPropertyChanged(nameof(TurnChangeDeletedCount));
        OnPropertyChanged(nameof(HasTurnChangeDeletions));
        OnPropertyChanged(nameof(IsReviewChangesVisible));
    }
    
    /// <summary>Replaces the sidebar changes with the latest turn's net changes.</summary>
    private void SetTurnChanges(string turnId, IReadOnlyList<TurnChangeItem> changes)
    {
        if (TurnChangesTurnId != turnId) TurnChangesExpanded = false;
        TurnChangesTurnId = turnId;
        var paths = changes.Select(change => change.Path).ToArray();
        TurnChanges.ReplaceAll(changes.Select(change => change with { ShortPath = ChangePath.Display(change.Path, paths) }));
        NotifyTurnChangesChanged();
    }
    public string ProjectTitle => (SelectedProject ?? _openingProject)?.DisplayName ?? "SunCode";
    public string SessionTitle => SelectedSession?.DisplayTitle ?? "No session selected";
    public string SelectedModelName => SelectedModel?.Id ?? string.Empty;
    public string LatestActivityText
    {
        get
        {
            var tool = ToolActivity.Turns.LastOrDefault(turn => turn.TurnId == ActiveTurnId)?.Tools.LastOrDefault();
            if (HasCurrentTodos && (tool is null || tool.Name == "todowrite"))
                return LocalizationService.GetString("LocReviewTodoUpdated", "Todo list updated");
            return tool is null
                ? LocalizationService.GetString("LocReviewNoToolActivity", "No tool activity yet")
                : $"{tool.DisplayName} · {tool.StateText}";
        }
    }
    public string ComposerPlaceholder => SelectedSession is null
        ? "Create a session first..."
        : SelectedModel is null
            ? "Choose a model first..."
            : SelectedModel.Configured
                ? IsTurnActive ? "Add a follow-up while SunCode works" : "Ask SunCode to work on this project"
                : string.Empty;
    public bool IsModelUnavailable => SelectedSession is not null && SelectedModel is not null && !SelectedModel.Configured;
}
