using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SvgControl = Avalonia.Svg.Skia.Svg;
using SunCode.Desktop.Infrastructure;
using SunCode.Desktop.Models;
using SunCode.Desktop.ViewModels;
using SunCode.Desktop.Views.ProjectWorkspace.Preview;
using SunCode.Desktop.Views.ProjectWorkspace.Review;
using System.Runtime.InteropServices;

namespace SunCode.Desktop.Views.ProjectWorkspace;

public sealed partial class ProjectWorkspace : UserControl
{
    private WorkspaceResizeTarget? _layoutResizeTarget;
    private Point _layoutResizeStart;
    private double _layoutResizeStartSize;
    private MessageItem? _longUserMessage;
    private bool _terminalSessionRestoreQueued;

    public ProjectWorkspace() : this(OperatingSystem.IsWindows() ? OSPlatform.Windows :
        OperatingSystem.IsMacOS() ? OSPlatform.OSX : OSPlatform.Linux)
    {
    }

    internal ProjectWorkspace(OSPlatform platform)
    {
        InitializeComponent();
        var isWindows = platform == OSPlatform.Windows;
        var isMacOS = platform == OSPlatform.OSX;
        var isLinux = platform == OSPlatform.Linux;
        UsesCompactMenu = isWindows || isLinux;
        MacTitleBarControls.IsVisible = isMacOS;
        MacTitleBarActions.IsVisible = isMacOS;
        UbuntuTitleBarControls.IsVisible = isLinux;
        WindowsTitleBarControls.IsVisible = isWindows;
        WindowsCompactMenu.IsVisible = UsesCompactMenu;
        WindowsMenuLogo.IsVisible = UsesCompactMenu;
        WindowsMenuBar.Closed += (_, _) => CloseWindowsMenu();
        ProjectSwitcherControl.IsVisible = true;
        if (isWindows)
        {
            WorkspaceTitleBar.ColumnDefinitions[2].MinWidth = 184;
            ProjectSwitcherControl.Margin = new Thickness(84, 0, 0, 0);
        }
        else if (isLinux)
        {
            WorkspaceTitleBar.Classes.Add("ubuntu-titlebar");
            WorkspaceTitleBar.ColumnDefinitions = new ColumnDefinitions("*,*,*");
            WorkspaceTitleBar.Margin = new Thickness(4, 0);
            WorkspaceTitleBar.ColumnDefinitions[2].MinWidth = 130;
            ProjectSwitcherControl.Margin = new Thickness(88, 0, 0, 0);
            WindowsCompactMenu.Margin = new Thickness(36, 0, 0, 0);
            WindowsMenuBar.Margin = new Thickness(36, 0, 130, 0);
            WorkspaceTitleBar.SizeChanged += (_, _) => UpdateUbuntuTitleBarSize();
        }
        DataContextChanged += (_, _) => ObserveWorkspaceLayout();
        ChatArea.ExpandedComposerRequested += ShowExpandedComposer;
        ChatArea.LongUserMessageRequested += ShowLongUserMessage;
        ChatArea.ToolDetailRequested += ShowToolActivity;
        ChatArea.TurnChangesRequested += ShowTurnChanges;
        ProjectSwitcherControl.OpenProjectRequested += OpenProjectRequested;
        ProjectSwitcherControl.ProjectRequested += ProjectRequested;
        ContentSwitcherControl.ContentRequested += ContentRequested;
        AddHandler(PointerPressedEvent, LayoutResizePressed);
        AddHandler(PointerPressedEvent, WindowsMenuOutsidePressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerMovedEvent, LayoutResizeMoved);
        AddHandler(PointerReleasedEvent, LayoutResizeReleased);
    }

    private WorkspaceWindow? Owner => TopLevel.GetTopLevel(this) as WorkspaceWindow;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ObserveWorkspaceLayout();
        // Reparenting into a merged host must use that host's state, not the source window's.
        if (Owner is not { } owner) return;
        SetTrafficLightFocus(owner.IsActive);
        UpdateWindowCaptionButtons(owner.WindowState);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        CloseWindowsMenu();
        ObserveWorkspaceLayout(detaching: true);
        base.OnDetachedFromVisualTree(e);
    }

    private void UpdateUbuntuTitleBarSize()
    {
        var compact = WorkspaceTitleBar.Bounds.Width <= 860;
        ProjectSwitcherControl.MaxWidth = compact ? 120 : 200;
        ContentSwitcherControl.MaxWidth = compact ? 180 : 280;
    }

    private DesktopViewModel ViewModel => (DesktopViewModel)DataContext!;
    private WorkspaceLayoutViewModel Layout => ViewModel.Layout;

    internal void ScrollConversationToEndForSessionEntry() =>
        ChatArea.ScrollConversationToEndForSessionEntry();

    internal bool HasMenuBlockingOverlay => ExpandedComposerModal.IsOpen || LongUserMessageModal.IsOpen ||
                                            _observedLayout?.OverlayVisible == true ||
                                            (ReviewSidebarHost.Child as AgentSidebar)?.HasExpandedQuestion == true;

    internal bool IsWindowsMenuExpanded => WindowsMenuBar.IsVisible;

    internal bool UsesCompactMenu { get; }

    internal void SetWindowsMenuItems(IReadOnlyList<MenuItem> items) => WindowsMenuBar.ItemsSource = items;

    internal void ToggleWindowsMenu(object? sender, RoutedEventArgs e)
    {
        if (!UsesCompactMenu) return;
        var expanded = !WindowsMenuBar.IsVisible;
        WindowsMenuBar.IsVisible = expanded;
        WindowsCompactMenu.IsVisible = !expanded;
        ProjectSwitcherControl.IsVisible = !expanded;
        ContentSwitcherControl.IsVisible = !expanded;
        if (expanded)
        {
            Owner?.RefreshDesktopMenus();
            WindowsMenuBar.Focus();
        }
    }

    internal bool CloseWindowsMenu(bool restoreFocus = false)
    {
        if (!WindowsMenuBar.IsVisible) return false;
        WindowsMenuBar.IsVisible = false;
        WindowsMenuBar.Close();
        WindowsCompactMenu.IsVisible = true;
        ProjectSwitcherControl.IsVisible = true;
        ContentSwitcherControl.IsVisible = true;
        if (restoreFocus) WindowsMenuToggle.Focus();
        return true;
    }

    private void WindowsMenuOutsidePressed(object? sender, PointerPressedEventArgs e)
    {
        if (!WindowsMenuBar.IsVisible) return;
        if (e.Source is Visual source &&
            (ReferenceEquals(source, WindowsMenuBar) || source.GetVisualAncestors().Any(ancestor => ReferenceEquals(ancestor, WindowsMenuBar))))
            return;
        if (e.Source is ILogical logical && logical.GetLogicalAncestors().Contains(WindowsMenuBar))
            return;
        CloseWindowsMenu();
    }

    internal async Task FocusConversationAsync()
    {
        if (ViewModel.SelectedSession is not { } session) return;
        await ViewModel.SelectSessionAsync(session);
        if (ViewModel.SelectedSession?.SessionId == session.SessionId)
            Dispatcher.UIThread.Post(() => ChatArea.FocusComposer(), DispatcherPriority.Input);
    }

    internal void ToggleSessionsPanel() => Layout.ToggleSessions();

    internal async Task ToggleExplorerPanelAsync()
    {
        if (Layout.ToggleExplorer()) await ViewModel.Explorer.LoadRootsAsync();
    }

    internal void ToggleReviewPanel() => Layout.ToggleReview();

    internal void ToggleBrowserPanel()
    {
        if (!ViewModel.IsBrowserAvailable) return;
        if (BrowserComponentService.Current.Busy || BrowserComponentService.Current.Inspect().State != "ready")
        {
            (Avalonia.Application.Current as App)?.ShowBrowserSettings();
            return;
        }
        Layout.PreviewVisible = !Layout.PreviewVisible;
    }

    internal async Task ToggleChildSessionsPanelAsync()
    {
        Layout.ToggleChildSessions();
        if (Layout.ChildSessionsVisible) await ViewModel.LoadChildSessionsAsync();
    }

    internal async Task ToggleProviderTracePanelAsync()
    {
        if (Layout.ToggleBottomDrawer(WorkspaceBottomDrawer.ProviderTrace)) await ViewModel.ProviderTrace.RefreshAsync();
    }

    internal void ToggleToolActivityPanel() => Layout.ToggleBottomDrawer(WorkspaceBottomDrawer.ToolActivity);

    internal Task ShowPendingApprovalAsync() => ShowPendingRequestAsync(approval: true);
    internal Task ShowPendingQuestionAsync() => ShowPendingRequestAsync(approval: false);

    private async Task ShowPendingRequestAsync(bool approval)
    {
        var sessionId = ViewModel.SelectedSession?.SessionId;
        await FocusConversationAsync();
        if (sessionId is null || ViewModel.SelectedSession?.SessionId != sessionId) return;
        Layout.ShowReview();
        Dispatcher.UIThread.Post(() =>
        {
            if (ViewModel.SelectedSession?.SessionId == sessionId && Layout.ReviewSurfaceVisible)
                (ReviewSidebarHost.Child as AgentSidebar)?.FocusPendingRequest(approval);
        }, DispatcherPriority.Loaded);
    }

    internal void SetMergedTabs(Control? tabs)
    {
        var isVisible = tabs is not null;
        if (ReferenceEquals(ProjectTabsHost.Child, tabs) && ProjectTabsHost.IsVisible == isVisible) return;
        ProjectTabsHost.Child = tabs;
        ProjectTabsHost.Height = tabs is null ? 0 : 38;
        ProjectTabsHost.IsVisible = isVisible;
    }

    internal void ClampGitViewerHeight()
    {
        if (TopLevel.GetTopLevel(this) is not Window window) return;
        Layout.UpdateLayoutSize(window.Bounds.Width, window.Bounds.Height);
    }

    internal bool HandleEscape()
    {
        if (ContentSwitcherControl.CloseFlyout()) return true;

        if (ExpandedComposerModal.IsOpen)
        {
            HideExpandedComposer();
            return true;
        }

        if (LongUserMessageModal.IsOpen)
        {
            HideLongUserMessage();
            return true;
        }

        return _observedLayout?.DismissOverlay() == true;
    }

    internal void ShowSessionDialog(string title, string value, string acceptText, SessionItem? target)
    {
        var description = target is null
            ? "Give this conversation a name before you begin"
            : "Choose a new name for this conversation.";
        Owner?.ShowSessionNameDialog(
            title,
            description,
            value,
            acceptText,
            name => _ = SubmitSessionNameAsync(target, name),
            new Size(480, 260));
    }

    internal void ShowArchiveDialog(SessionItem session)
    {
        Owner?.ShowArchiveConfirmation(session);
    }

    internal void ShowRestoreDialog(SessionItem session) =>
        Owner?.ShowSessionConfirmation(
            session,
            LocalizationService.GetString("LocRestoreSessionTitle", "Restore this session?"),
            LocalizationService.GetString("LocRestoreSessionMessage", "It will return to the active session list and become editable again."),
            LocalizationService.GetString("LocRestoreSession", "Restore session"),
            () => _ = ViewModel.RestoreSessionAsync(session));

    internal void ShowPermanentDeleteDialog(SessionItem session) =>
        Owner?.ShowSessionConfirmation(
            session,
            LocalizationService.GetString("LocDeleteSessionPermanentlyTitle", "Delete this session permanently?"),
            LocalizationService.GetString("LocDeleteSessionPermanentlyMessage", "This permanently removes the conversation, child sessions, delegated work, and managed images. It cannot be undone."),
            LocalizationService.GetString("LocDeletePermanently", "Delete permanently"),
            () => _ = ViewModel.DeleteSessionPermanentlyAsync(session));

    internal void ShowDependencyDeleteDialog(ExplorerNode node)
    {
        Owner?.ShowConfirmation(
            "Delete dependency?",
            "It will be removed from the project's dependencies. The folder and its files will not be deleted.",
            "DEPENDENCY",
            node.Name,
            LocalizationService.GetString("LocDeleteDependency", "Delete dependency"),
            () => _ = ViewModel.RemoveProjectDependencyAsync(node),
            size: new Size(480, 320));
    }

    private void ToggleNavigation(object? sender, RoutedEventArgs e) => ToggleSessionsPanel();

    private async void ToggleExplorer(object? sender, RoutedEventArgs e)
    {
        await ToggleExplorerPanelAsync();
    }

    private void ToggleReview(object? sender, RoutedEventArgs e) => ToggleReviewPanel();

    private void TogglePreview(object? sender, RoutedEventArgs e) => ToggleBrowserPanel();

    internal void ClosePreview()
    {
        Layout.PreviewVisible = false;
        BrowserPreview?.CloseBrowser();
    }

    internal void CloseBrowserUsePage() => BrowserPreview?.CloseBrowserUsePage();

    internal void EnsureBrowserUsePage(TaskCompletionSource<bool> initialized)
    {
        if (!ViewModel.IsBrowserAvailable)
        {
            initialized.TrySetResult(false);
            return;
        }
        // Browser Use can attach a page before the preview panel was ever shown.
        ((BrowserPreviewPane)BrowserPreviewHost.Realize()!).EnsureBrowserUsePage(initialized);
    }
    
    private BrowserPreviewPane? BrowserPreview => BrowserPreviewHost.Child as BrowserPreviewPane;

    private async void ToggleChildSessions(object? sender, RoutedEventArgs e) => await ToggleChildSessionsPanelAsync();

    internal void ToggleGitViewer()
    {
        if (!ViewModel.Git.IsAvailable) return;
        if (Layout.ToggleBottomDrawer(WorkspaceBottomDrawer.Git)) _ = ViewModel.Git.RefreshAsync();
    }

    private void ToggleGit(object? sender, RoutedEventArgs e) => ToggleGitViewer();

    private async void ToggleProviderTrace(object? sender, RoutedEventArgs e) => await ToggleProviderTracePanelAsync();

    private void ToggleToolActivity(object? sender, RoutedEventArgs e) =>
        ToggleToolActivityPanel();

    private void ToggleTerminal(object? sender, RoutedEventArgs e)
    {
        if (Layout.ToggleBottomDrawer(WorkspaceBottomDrawer.Terminal)) QueueTerminalSessionRestore();
    }

    private void QueueTerminalSessionRestore()
    {
        if (VisualRoot is null || DataContext is not DesktopViewModel viewModel || !viewModel.Layout.TerminalVisible
            || viewModel.Terminal.HasSessions || !viewModel.Terminal.CanOpen || _terminalSessionRestoreQueued)
            return;

        _terminalSessionRestoreQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _terminalSessionRestoreQueued = false;
            if (VisualRoot is not null && DataContext is DesktopViewModel currentViewModel
                && currentViewModel.Layout.TerminalVisible && !currentViewModel.Terminal.HasSessions && currentViewModel.Terminal.CanOpen)
                currentViewModel.Terminal.OpenSession();
        }, DispatcherPriority.Background);
    }

    // Resize handles share the Border.resize-handle style; their Tag names
    // the layout region they resize. Handlers are attached once at the
    // workspace root rather than repeated on every handle.
    private void LayoutResizePressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is not Border handle || !handle.Classes.Contains("resize-handle") ||
            !Enum.TryParse<WorkspaceResizeTarget>(handle.Tag as string, out var target) ||
            !e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed ||
            TopLevel.GetTopLevel(this) is not Window window) return;
        ClampGitViewerHeight();
        _layoutResizeTarget = target;
        _layoutResizeStart = e.GetPosition(window);
        _layoutResizeStartSize = Layout.ResizeStartSize(target);
        e.Pointer.Capture(handle);
        e.Handled = true;
    }

    private void LayoutResizeMoved(object? sender, PointerEventArgs e)
    {
        if (_layoutResizeTarget is not { } target || TopLevel.GetTopLevel(this) is not Window window) return;
        var point = e.GetPosition(window);
        Layout.ApplyResize(target, _layoutResizeStartSize, point.X - _layoutResizeStart.X, point.Y - _layoutResizeStart.Y);
        e.Handled = true;
    }

    private void LayoutResizeReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_layoutResizeTarget is not { } target) return;
        Layout.CompleteResize(target);
        _layoutResizeTarget = null;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    private async Task SubmitSessionNameAsync(SessionItem? target, string title)
    {
        if (target is null)
        {
            if (await ViewModel.CreateSessionAsync(title)) ChatArea.FocusComposer();
        }
        else
        {
            await ViewModel.RenameSessionAsync(target, title);
        }
            
    }
    
    private void ShowLongUserMessage(MessageItem message)
    {
        _longUserMessage = message;
        LongUserMessageText.Text = message.Text;
        LongUserMessageCount.Text = $"{message.Text.Length} characters";
        LongUserMessageModal.IsOpen = true;
        Dispatcher.UIThread.Post(() => LongUserMessageCopyButton.Focus(), DispatcherPriority.Input);
    }

    private void CloseLongUserMessage(object? sender, RoutedEventArgs e) => HideLongUserMessage();

    private void HideLongUserMessage()
    {
        LongUserMessageModal.IsOpen = false;
        _longUserMessage = null;
    }

    private void ShowToolActivity(MessageItem message) =>
        ViewModel.ShowToolActivity(message.TurnId, message.ToolCallId);

    private void ShowTurnChanges(MessageItem message) => _ = ViewModel.OpenTurnDiffAsync(message.TurnId);
    
    private async void CopyLongUserMessage(object? sender, RoutedEventArgs e)
    {
        if (_longUserMessage is null || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        await clipboard.SetTextAsync(_longUserMessage.Text);
        LongUserMessageAnnouncement.Text = "Message copied to clipboard";
        if (sender is not Button button) return;
        ToolTip.SetTip(button, "Copied");
        if (button.GetVisualDescendants().OfType<SvgControl>().FirstOrDefault() is { } icon)
        {
            icon.Path = "/Assets/icons/check.svg";
            SvgControl.SetCss(icon, this.FindResource("CopySuccessSvgCss") as string);
        }
        await Task.Delay(1400);
        ToolTip.SetTip(button, "Copy message");
        LongUserMessageAnnouncement.Text = string.Empty;
        if (button.GetVisualDescendants().OfType<SvgControl>().FirstOrDefault() is { } resetIcon)
        {
            resetIcon.Path = "/Assets/icons/copy.svg";
            SvgControl.SetCss(resetIcon, this.FindResource("IconSvgCss") as string);
        }
    }

    private void ShowExpandedComposer(object? sender, EventArgs e)
    {
        if (!ViewModel.CanCompose) return;
        ExpandedComposerModal.IsOpen = true;
        Dispatcher.UIThread.Post(() =>
        {
            ExpandedComposerInput.Focus();
            ExpandedComposerInput.CaretIndex = ViewModel.ComposerText.Length;
        }, DispatcherPriority.Input);
    }

    // Keep the character count and actions in view. The field scrolls its own text.
    private void SizeExpandedComposer(object? sender, SizeChangedEventArgs e)
    {
        ExpandedComposerModal.DialogWidth = Math.Clamp(e.NewSize.Width - 48, 0, 860);
        ExpandedComposerInput.Height = Math.Clamp(e.NewSize.Height - 188, 100, 670);
    }

    private async void StopExpandedTurn(object? sender, RoutedEventArgs e) =>
        await ViewModel.CancelTurnAsync();

    private void CloseExpandedComposer(object? sender, RoutedEventArgs e)
    {
        HideExpandedComposer();
    }

    private void HideExpandedComposer()
    {
        ExpandedComposerModal.IsOpen = false;
        ChatArea.FocusComposer();
    }

    private async void SubmitExpandedComposer(object? sender, RoutedEventArgs e)
    {
        if (!ViewModel.CanSubmit) return;
        HideExpandedComposer();
        await ViewModel.SubmitTurnAsync();
    }

    private void OpenSettings(object? sender, RoutedEventArgs e) =>
        Owner?.ShowSettings(sender as Control);
    private async void OpenProjectRequested(object? sender, EventArgs e)
    {
        if (Owner is { } owner) await owner.OpenProjectPickerAsync();
    }
    private async void ProjectRequested(ProjectItem project)
    {
        if (Owner is { } owner) await owner.OpenProjectAsync(project);
    }
    private async void ContentRequested(RecentContentItem item)
    {
        if (item.File is { } file)
            await ViewModel.SelectExplorerFileAsync(file);
        else if (item.ChildSession is { } child)
            await ViewModel.SelectChildSessionAsync(child);
        else if (item.Session is { } session)
            await ViewModel.SelectSessionAsync(session);
    }
    private void CloseProjectWindow(object? sender, RoutedEventArgs e) => Owner?.Close();
    private void MinimizeWindow(object? sender, RoutedEventArgs e) => Owner?.MinimizeWindow();
    private void ToggleWindowMaximized(object? sender, RoutedEventArgs e) => Owner?.ToggleWindowMaximized();
    private void ToggleFullScreen(object? sender, RoutedEventArgs e) => Owner?.ToggleFullScreen();
    internal void SetTrafficLightFocus(bool isActive)
    {
        WorkspaceTitleBar.Classes.Set("window-inactive", !isActive);
        ProjectCloseLight.IsWindowActive = isActive;
        ProjectMinimizeLight.IsWindowActive = isActive;
        ProjectMaximizeLight.IsWindowActive = isActive;
    }

    internal void UpdateWindowCaptionButtons(WindowState state)
    {
        var label = state == WindowState.Maximized ? "LocRestoreWindow" : "LocMaximizeWindow";
        UbuntuMaximizeIcon.Data = Geometry.Parse(state == WindowState.Maximized
            ? "M6 4.5h6v6M4 6.5h6v6H4z" : "M4 4.5h8v8H4z");
        UbuntuMaximizeButton.Bind(AutomationProperties.NameProperty, new DynamicResourceExtension(label));
        UbuntuMaximizeButton.Bind(ToolTip.TipProperty, new DynamicResourceExtension(label));
        WindowsMaximizeIcon.Path = $"/Assets/icons/{GetWindowsMaximizeIcon(state)}";
        SvgControl.SetCss(WindowsMaximizeIcon, this.FindResource("IconSvgCss") as string);
        AutomationProperties.SetName(
            WindowsMaximizeButton,
            LocalizationService.GetString(
                state == WindowState.Maximized ? "LocRestoreWindow" : "LocMaximizeWindow",
                state == WindowState.Maximized ? "Restore window" : "Maximize window"));
    }

    internal static string GetWindowsMaximizeIcon(WindowState state) =>
        state == WindowState.Maximized ? "windows-restore.svg" : "windows-maximize.svg";

    private void WindowsCloseEntered(object? sender, PointerEventArgs e) => SetWindowsCloseIconState(sender, "hover");
    private void WindowsCloseExited(object? sender, PointerEventArgs e) => SetWindowsCloseIconState(sender, "normal");
    private void WindowsClosePressed(object? sender, PointerPressedEventArgs e) => SetWindowsCloseIconState(sender, "press");
    private void WindowsCloseReleased(object? sender, PointerReleasedEventArgs e) => SetWindowsCloseIconState(sender, "hover");

    private void SetWindowsCloseIconState(object? sender, string state)
    {
        if (sender is not Button button || button.GetVisualDescendants().OfType<SvgControl>().FirstOrDefault() is not { } icon) return;
        if (state is "hover" or "press")
        {
            // The white asset has a literal white stroke; do not apply the
            // normal theme CSS afterward or it would recolor it gray again.
            icon.Path = "/Assets/icons/windows-close-white.svg";
            SvgControl.SetCss(icon, string.Empty);
        }
        else
        {
            icon.Path = "/Assets/icons/windows-close.svg";
            SvgControl.SetCss(icon, this.FindResource("IconSvgCss") as string);
        }
    }
}
