using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
using SunCode.Desktop.Models;
using SunCode.Desktop.ViewModels;
using SunCode.Desktop.Views.ProjectWorkspace;

namespace SunCode.Desktop.Infrastructure;

/// <summary>
/// Owns project windows: opening (with de-duplication of concurrent opens), merging
/// into one tabbed host, tear-off, and close. UI-thread only.
/// </summary>
internal sealed class ProjectWindowManager
{
    private readonly ProjectWindowRegistry<WorkspaceWindow> _registry = new();
    private readonly ProjectHubHost _hub;
    private readonly Func<IEnumerable<Window>> _allWindows;
    private readonly UiStateStore? _uiStateStore;
    private readonly AppSettingsViewModel? _appSettings;
    private MergedWorkspaceWindow? _mergedWindow;

    public ProjectWindowManager(
        ProjectHubHost hub,
        Func<IEnumerable<Window>> allWindows,
        UiStateStore? uiStateStore,
        AppSettingsViewModel? appSettings)
    {
        _hub = hub;
        _allWindows = allWindows;
        _uiStateStore = uiStateStore;
        _appSettings = appSettings;
    }

    public bool CanMergeWindows => _registry.Count >= 2;
    internal IEnumerable<DesktopViewModel> ViewModels => _registry.Windows.Select(window => window.DataContext).OfType<DesktopViewModel>();

    public IReadOnlyList<ProjectItem> OpenProjects => _registry.Windows
        .Select(window => (window.DataContext as DesktopViewModel)?.SelectedProject)
        .OfType<ProjectItem>().ToArray();

    public bool TryGetWindow(string projectId, out WorkspaceWindow window) => _registry.TryGet(projectId, out window);

    /// <summary>Completes when the project's window is registered. UI-thread only.</summary>
    public Task<WorkspaceWindow> WaitForWindowAsync(string projectId) => _registry.WaitForWindowAsync(projectId);

    public async Task OpenProjectWindowAsync(ProjectItem project)
    {
        var disposition = _registry.Resolve(project.ProjectId);
        if (disposition == ProjectWindowDisposition.ActivateExisting &&
            _registry.TryGet(project.ProjectId, out var existing))
        {
            RevealProject(project.ProjectId, existing);
            return;
        }
        if (disposition == ProjectWindowDisposition.AwaitOpening)
        {
            await _registry.WhenOpened(project.ProjectId);
            return;
        }
        if (!_registry.TryBeginOpening(project.ProjectId)) return;

        var viewModel = new DesktopViewModel(_uiStateStore, _appSettings);
        WorkspaceWindow? window = null;
        var closedWhileOpening = false;
        void OnClosedWhileOpening(object? sender, EventArgs e) => closedWhileOpening = true;
        try
        {
            DiagnosticLog.Info("project.window", $"open begin project={project.ProjectId}");
            
            viewModel.BeginProjectOpening(project);
            window = new WorkspaceWindow { DataContext = viewModel, OriginWindow = ResolveOriginWindow() };
            window.Closed += OnClosedWhileOpening;
            window.PrepareForShow();
            window.Show();
            window.Activate();
            _hub.Hide();
            DiagnosticLog.Info("project.window", $"open window shown project={project.ProjectId}");
            
            await viewModel.InitializeAsync();
            await viewModel.SelectProjectAsync(project);
            viewModel.EndProjectOpening();
            window.Closed -= OnClosedWhileOpening;
            if (closedWhileOpening || !viewModel.IsProjectOpen)
            {
                AbandongOpening(window, closedWhileOpening, viewModel);
                return;
            }
            
            Track(project.ProjectId, window, viewModel);
            // Close only after tracking: until then an abandoned open still needs the hidden hub. 
            _hub.Release();
            DiagnosticLog.Info("project.window", $"open complete project={project.ProjectId}");
            await window.CompleteProjectOpenAsync();
        }
        catch (Exception exception)
        {
            DiagnosticLog.Error("project.window", exception, $"project={project.ProjectId}");
            if (window is null) viewModel.Dispose();
            else if (!_registry.TryGet(project.ProjectId, out _))
            {
                window.Closed -= OnClosedWhileOpening;
                AbandongOpening(window, closedWhileOpening, viewModel);
            }
            throw;
        }
        finally
        {
            _registry.EndOpening(project.ProjectId);
        }
    }
    
    private void AbandongOpening(WorkspaceWindow window, bool alreadyClosed, DesktopViewModel viewModel)
    {
        if (!alreadyClosed) window.Close();
        viewModel.Dispose();
        if (_registry.Count > 0) return;
        _hub.Show();
    }

    public void MergeAllProjectWindows()
    {
        if (_mergedWindow is { } existingMerged)
        {
            foreach (var (projectId, source) in _registry.Snapshot())
            {
                if (existingMerged.ContainsProject(projectId)) continue;
                existingMerged.AddProject(projectId, source);
                source.ReleaseForMerge();
            }
            existingMerged.Activate();
            return;
        }
        if (_registry.Count < 2) return;
        var sources = _registry.Snapshot();
        var first = sources[0].Value;
        if (first.DataContext is not DesktopViewModel firstViewModel) return;

        var merged = new MergedWorkspaceWindow(firstViewModel) { OriginWindow = first };
        merged.ProjectTornOff += TearOffProject;
        merged.ProjectCloseRequested += CloseMergedProject;
        merged.HostClosed += MergedHostClosed;
        _mergedWindow = merged;
        merged.PrepareForShow();
        foreach (var (projectId, source) in sources)
        {
            merged.AddProject(projectId, source);
            source.ReleaseForMerge();
        }
        merged.Show();
        merged.Activate();
        _hub.Release();
    }

    /// <summary>
    /// Shows and activates the window hosting the project (the merged host if the
    /// project is a tab there), restoring it if minimized.
    /// </summary>
    public void RevealProject(string projectId, WorkspaceWindow window)
    {
        Window target = window;
        if (_mergedWindow?.ContainsProject(projectId) == true)
        {
            _mergedWindow.SelectProject(projectId);
            target = _mergedWindow;
        }
        target.Show();
        if (target.WindowState == WindowState.Minimized) target.WindowState = WindowState.Normal;
        target.Activate();
    }

    /// <summary>The visible merged host, else any visible project window, else null.</summary>
    public Window? FirstVisibleWindow() =>
        (Window?)(_mergedWindow?.IsVisible == true ? _mergedWindow : null)
        ?? _registry.Windows.FirstOrDefault(value => value.IsVisible);

    public void SetEnabledExcept(Window owner, bool enabled)
    {
        foreach (var window in _registry.Windows)
        {
            if (window != owner) window.IsEnabled = enabled;
        }
    }

    public void ApplyTheme(ThemeVariant variant)
    {
        foreach (var window in _registry.Windows) window.RequestedThemeVariant = variant;
        if (_mergedWindow is not null) _mergedWindow.RequestedThemeVariant = variant;
    }

    public void CloseAll()
    {
        _mergedWindow?.Close();
        foreach (var (_, window) in _registry.Snapshot()) window.Close();
    }

    private void Track(string projectId, WorkspaceWindow window, DesktopViewModel viewModel)
    {
        _registry.Register(projectId, window);
        window.Closed += (_, _) =>
        {
            if (!window.IsReleasedForMerge) ProjectWindowClosed(projectId, viewModel, window.IsClosingForShutdown);
        };
    }

    
    private WorkspaceWindow ReopenReleaseProject(string projectId, WorkspaceWindow released, Window origin)
    {
        var viewModel = (DesktopViewModel)released.DataContext!;
        var window = new WorkspaceWindow(released.Workspace, adoptedWorkspace: true)
        {
            DataContext = viewModel,
            OriginWindow = origin,
            RequestedThemeVariant = released.RequestedThemeVariant
        };
        Track(projectId, window, viewModel);
        return window;
    }
    
    private void CloseReleasedProject(string projectId, WorkspaceWindow released, bool shuttingDown = false)
    {
        if (released.DataContext is not DesktopViewModel viewModel) return;
        released.Workspace.ClosePreview();
        viewModel.SavePanelGeometry();
        viewModel.SaveRegionState();
        ProjectWindowClosed(projectId, viewModel, shuttingDown);
    }

    private void CloseMergedProject(string projectId)
    {
        if (_mergedWindow is not { } merged) return;
        var source = merged.RemoveProject(projectId);
        if (source is null) return;
        CloseReleasedProject(projectId, source);

        if (merged.ProjectIds.Count == 0)
        {
            _mergedWindow = null;
            merged.CloseWithoutNotification();
        }
        else if (merged.ProjectIds.Count == 1)
        {
            UnmergeRemainingProject(merged);
        }
    }

    private void TearOffProject(string projectId, PixelPoint pointer)
    {
        if (_mergedWindow is not { } merged) return;
        var source = merged.RemoveProject(projectId);
        if (source is null) return;
        var window = ReopenReleaseProject(projectId, source, merged);
        window.PrepareForShow();
        window.Position = new PixelPoint(pointer.X - 240, pointer.Y - 18);
        window.RestoreAsProjectWindow();
        
        if (merged.ProjectIds.Count == 0)
        {
            _mergedWindow = null;
            merged.CloseWithoutNotification();
            return;
        }
        if (merged.ProjectIds.Count == 1) UnmergeRemainingProject(merged);
    }

    private void UnmergeRemainingProject(MergedWorkspaceWindow merged)
    {
        var remaining = merged.ProjectIds.ToArray();
        _mergedWindow = null;
        foreach (var projectId in remaining)
        {
            var source = merged.RemoveProject(projectId);
            if (source is null) continue;
            ReopenReleaseProject(projectId, source, merged).RestoreAsProjectWindow();
        }
        merged.CloseWithoutNotification();
    }

    private void MergedHostClosed(MergedWorkspaceWindow merged)
    {
        if (!ReferenceEquals(_mergedWindow, merged)) return;
        _mergedWindow = null;
        foreach (var projectId in merged.ProjectIds.ToArray())
        {
            if (merged.RemoveProject(projectId) is { } source) CloseReleasedProject(projectId, source, merged.IsClosingForShutdown);
        }
    }

    private void ProjectWindowClosed(string projectId, DesktopViewModel viewModel, bool shuttingDown)
    {
        viewModel.Dispose();
        _registry.Remove(projectId);
        // Runs from Closed, before the desktop lifetime counts its windows. During
        // application shutdown a new hub would be counted and cancel the shutdown.
        if (!shuttingDown && _registry.Count == 0) _hub.Show();
    }

    private Window? ResolveOriginWindow()
    {
        var windows = _allWindows().ToArray();
        return windows.FirstOrDefault(window => window is WorkspaceWindow && window.IsActive && window.IsVisible)
            ?? windows.FirstOrDefault(window => window is WorkspaceWindow && window.IsVisible)
            ?? _hub.Current;
    }
}
