using System.Collections.ObjectModel;
using SunCode.Desktop.Infrastructure;
using SunCode.Desktop.Models;
using SunCode.Desktop.Infrastructure.Git;

namespace SunCode.Desktop.ViewModels;

// Git status, file filtering, and per-file diff state for one project window.
// Drawer visibility and list sizing stay with the window layout.
public sealed class GitReviewViewModel : ObservableObject, IDisposable
{
    private const long ActivationRefreshIntervalMs = 2_000;
    private readonly IViewModelHost _host;
    private readonly IGitService _service;
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _refresh;
    private CancellationTokenSource? _diff;
    private long _refreshStartedAt = long.MinValue / 2;
    private bool _availabilityChecked;
    private bool _available;
    private bool _disposed;
    private GitFileItem? _selectedFile;
    private string _state = "idle";
    private string _error = string.Empty;
    private string _diffState = "idle";
    private string _diffError = string.Empty;
    private string _patch = string.Empty;
    private string _scope = "all";
    private string _filter = string.Empty;
    private string _branch = string.Empty;
    private bool _statusTruncated;
    private bool _diffBinary;
    private bool _diffTruncated;
    private int _diffAdditions;
    private int _diffDeletions;
    private int _changedFiles;
    private int _additions;
    private int _deletions;

    internal GitReviewViewModel(IViewModelHost host, IGitService? service = null)
    {
        _host = host;
        _service = service ?? new GitService();
    }

    internal DiffReviewerViewModel? Reviewer { get; private set; }
    internal event Action<DiffReviewerViewModel>? ReviewerRequested;

    internal void OpenReviewer()
    {
        if (_disposed || !IsReady || _host.SelectedProject is not { } project) return;
        if (Reviewer is null)
        {
            var reviewer = new DiffReviewerViewModel(_service, project);
            Reviewer = reviewer;
            ReviewerRequested?.Invoke(reviewer);
            _ = reviewer.OpenAsync(Scope, SelectedFile?.Path);
        }
        else ReviewerRequested?.Invoke(Reviewer);
    }

    internal void ReleaseReviewer(DiffReviewerViewModel reviewer)
    {
        if (Reviewer != reviewer) return;
        Reviewer = null;
        reviewer.Dispose();
    }

    public bool IsAvailable { get => _available; private set => SetProperty(ref _available, value); }

    public async Task CheckAvailabilityAsync()
    {
        if (_disposed) return;
        try
        {
            var available = await _service.CheckAvailabilityAsync(_lifetime.Token);
            if (_disposed) return;
            IsAvailable = available;
            _availabilityChecked = true;
            if (!IsAvailable) Clear();
        }
        catch (OperationCanceledException) { }
    }

    internal void OnProjectChanged() => Clear();

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _lifetime.Cancel();
        Clear();
        _lifetime.Dispose();
    }

    public ObservableCollection<GitFileItem> Files { get; } = [];
    public ObservableCollection<GitFileItem> FilteredFiles { get; } = [];
    public ObservableCollection<DiffLineItem> DiffLines { get; } = [];

    public GitFileItem? SelectedFile
    {
        get => _selectedFile;
        set
        {
            if (!SetProperty(ref _selectedFile, value)) return;
            ClearDiffLines();
            OnPropertyChanged(nameof(SelectedPath));
        }
    }

    public string State
    {
        get => _state;
        private set
        {
            if (!SetProperty(ref _state, value)) return;
            OnPropertyChanged(nameof(IsReady));
            OnPropertyChanged(nameof(IsClean));
            OnPropertyChanged(nameof(IsDirty));
            OnPropertyChanged(nameof(IsLoading));
            OnPropertyChanged(nameof(FooterBranchText));
            OnPropertyChanged(nameof(HeaderBranchText));
            OnPropertyChanged(nameof(EmptyMessage));
        }
    }
    public string Error { get => _error; private set { if (SetProperty(ref _error, value)) OnPropertyChanged(nameof(EmptyMessage)); } }
    public string DiffState
    {
        get => _diffState;
        private set
        {
            if (!SetProperty(ref _diffState, value)) return;
            NotifyDiffPresentationChanged();
        }
    }
    public string DiffError { get => _diffError; private set { if (SetProperty(ref _diffError, value)) OnPropertyChanged(nameof(EmptyMessage)); } }
    public string Patch { get => _patch; private set { if (SetProperty(ref _patch, value)) OnPropertyChanged(nameof(CanCopyPatch)); } }
    public string Scope { get => _scope; private set => SetProperty(ref _scope, value); }
    public string Filter { get => _filter; private set { if (SetProperty(ref _filter, value)) OnPropertyChanged(nameof(EmptyMessage)); } }
    public string Branch { get => _branch; private set { if (SetProperty(ref _branch, value)) { OnPropertyChanged(nameof(FooterBranchText)); OnPropertyChanged(nameof(HeaderBranchText)); } } }
    public int ChangedFiles { get => _changedFiles; private set { if (SetProperty(ref _changedFiles, value)) { OnPropertyChanged(nameof(ChangeSummary)); OnPropertyChanged(nameof(IsClean)); OnPropertyChanged(nameof(IsDirty)); } } }
    public int Additions { get => _additions; private set => SetProperty(ref _additions, value); }
    public int Deletions { get => _deletions; private set => SetProperty(ref _deletions, value); }
    public bool StatusTruncated { get => _statusTruncated; private set => SetProperty(ref _statusTruncated, value); }
    public bool DiffBinary { get => _diffBinary; private set { if (SetProperty(ref _diffBinary, value)) NotifyDiffPresentationChanged(); } }
    public bool DiffTruncated { get => _diffTruncated; private set { if (SetProperty(ref _diffTruncated, value)) OnPropertyChanged(nameof(CanCopyPatch)); } }
    public int DiffAdditions { get => _diffAdditions; private set => SetProperty(ref _diffAdditions, value); }
    public int DiffDeletions { get => _diffDeletions; private set => SetProperty(ref _diffDeletions, value); }

    public bool HasFilteredFiles => FilteredFiles.Count > 0;
    public string FileCountText => ChangePath.FileCount(FilteredFiles.Count);
    public bool IsReady => State == "ready";
    public bool IsClean => IsReady && ChangedFiles == 0;
    public bool IsDirty => IsReady && ChangedFiles > 0;
    public bool IsLoading => State == "loading" || DiffState == "loading";
    public bool HasDiffLines => DiffState == "ready" && !DiffBinary && DiffLines.Count > 0;
    public bool ShowDiffEmpty => !HasDiffLines;
    public bool ShowDiffStats => DiffState == "ready" && !DiffBinary;
    public bool CanCopyPatch => DiffState == "ready" && !DiffBinary && !DiffTruncated && Patch.Length > 0;
    public string HeaderBranchText => IsReady ? string.IsNullOrWhiteSpace(Branch) ? "Detached HEAD" : Branch : "Source control";
    public string SelectedPath => SelectedFile?.Path ?? "No file selected";
    public string FooterBranchText => State switch
    {
        "loading" => "Reading Git...",
        "not_repository" => "Not a Git repository",
        "error" => "Git error",
        _ => string.IsNullOrWhiteSpace(Branch) ? "Detached HEAD" : Branch
    };
    public string ChangeSummary => ChangedFiles == 0 ? "Clean" : $"{ChangedFiles} changed";
    public string EmptyMessage
    {
        get
        {
            if (State == "loading") return "Reading repository changes...";
            if (State == "not_repository") return "This project is not inside a Git repository.";
            if (State == "error") return string.IsNullOrWhiteSpace(Error) ? "Git status is unavailable." : Error;
            if (FilteredFiles.Count == 0 && Filter.Length > 0) return "No changed files match this filter.";
            if (FilteredFiles.Count == 0 && State == "ready") return Scope == "all" ? "Working tree clean." : $"No {Scope} changes.";
            if (DiffState == "loading") return "Loading diff...";
            if (DiffState == "error") return string.IsNullOrWhiteSpace(DiffError) ? "This diff is unavailable." : DiffError;
            if (DiffBinary) return "Binary files cannot be displayed as text.";
            if (DiffTruncated && !HasDiffLines) return "This diff exceeds the reading limit.";
            return "Select a changed file to inspect its diff.";
        }
    }
    public bool ScopeAll => Scope == "all";
    public bool ScopeStaged => Scope == "staged";
    public bool ScopeUnstaged => Scope == "unstaged";

    public int ScopeIndex
    {
        get => ScopeStaged ? 1 : ScopeUnstaged ? 2 : 0;
        set
        {
            if (value is >= 0 and <= 2 && value != ScopeIndex)
                SetScope(value switch { 1 => "staged", 2 => "unstaged", _ => "all" });
        }
    }

    public void SetScope(string scope)
    {
        Scope = scope is "staged" or "unstaged" ? scope : "all";
        OnPropertyChanged(nameof(ScopeAll));
        OnPropertyChanged(nameof(ScopeStaged));
        OnPropertyChanged(nameof(ScopeUnstaged));
        OnPropertyChanged(nameof(ScopeIndex));
        ApplyFilter();
        if (SelectedFile is not null && FilteredFiles.Contains(SelectedFile))
            _ = LoadDiffAsync(SelectedFile, Scope);
    }

    public void SetFilter(string filter)
    {
        Filter = filter ?? string.Empty;
        ApplyFilter();
        if (SelectedFile is not null) _ = LoadDiffAsync(SelectedFile, Scope);
    }

    public async Task RefreshAsync()
    {
        if (_disposed) return;
        if (!_availabilityChecked) await CheckAvailabilityAsync();
        if (!IsAvailable || _host.SelectedProject is not { } project)
        {
            Clear();
            return;
        }
        _refreshStartedAt = Environment.TickCount64;
        _refresh?.Cancel();
        _refresh?.Dispose();
        var refresh = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _refresh = refresh;
        var cancellation = refresh.Token;
        State = "loading";
        Error = string.Empty;
        try
        {
            // Coalesce bursts of checkpoint/file events and discard superseded responses.
            await Task.Delay(120, cancellation);
            var status = await _service.StatusAsync(project.CanonicalRoot, cancellation);
            if (cancellation.IsCancellationRequested || _host.SelectedProject != project) return;
            Branch = status.Branch ?? string.Empty;
            ChangedFiles = status.ChangedFiles;
            Additions = status.Additions;
            Deletions = status.Deletions;
            StatusTruncated = status.Truncated;
            Files.Clear();
            var paths = status.Files.Select(file => file.Path).ToArray();
            foreach (var node in status.Files)
                Files.Add(GitFileItem.FromChange(node) with { ShortPath = ChangePath.Display(node.Path, paths) });
            ApplyFilter();
            State = "ready";
            if (SelectedFile is { } file) await LoadDiffAsync(file, Scope);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception exception) when (!cancellation.IsCancellationRequested && _host.SelectedProject == project)
        {
            DiagnosticLog.Error("git.status", exception, $"project={project.CanonicalRoot}");
            ClearDiffLines();
            if (exception is GitException { Code: "git_missing" })
            {
                IsAvailable = false;
                Clear();
            }
            else
            {
                Files.Clear();
                ApplyFilter();
                State = exception is GitException { Code: "not_repository" } ? "not_repository" : "error";
                Error = exception is OperationCanceledException ? "Git did not respond in time. Refresh to retry." : exception.Message;
            }
        }
        catch (Exception) when (cancellation.IsCancellationRequested || _host.SelectedProject != project) { }
    }
    
    
    internal Task RefreshOnActivationAsync() =>
        State == "loading" || Environment.TickCount64 - _refreshStartedAt < ActivationRefreshIntervalMs
            ? Task.CompletedTask
            : RefreshAsync();

    public async Task LoadDiffAsync(GitFileItem file, string scope = "all")
    {
        if (_disposed || !IsAvailable || _host.SelectedProject is not { } project) return;
        SelectedFile = file;
        ClearDiffLines();
        var request = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _diff = request;
        var cancellation = request.Token;
        DiffState = "loading";
        try
        {
            var diff = await _service.DiffAsync(project.CanonicalRoot, scope, file.Path, cancellation);
            if (cancellation.IsCancellationRequested || _host.SelectedProject != project || SelectedFile != file || Scope != scope) return;
            Patch = diff.Patch;
            DiffBinary = diff.Binary;
            DiffTruncated = diff.Truncated;
            DiffAdditions = diff.Additions;
            DiffDeletions = diff.Deletions;
            foreach (var hunk in diff.Hunks)
            {
                DiffLines.Add(new DiffLineItem("hunk", hunk.Header, string.Empty, string.Empty));
                foreach (var line in hunk.Lines)
                    DiffLines.Add(new DiffLineItem(line.Kind, line.Text,
                        line.OldLine?.ToString() ?? string.Empty, line.NewLine?.ToString() ?? string.Empty));
            }
            DiffState = "ready";
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception exception) when (!cancellation.IsCancellationRequested && _host.SelectedProject == project)
        {
            DiagnosticLog.Error("git.diff", exception,
                $"project={project.CanonicalRoot} path={file.Path} scope={scope}");
            DiffState = "error";
            DiffError = exception.Message;
            if (exception is GitException { Code: "git_missing" }) { IsAvailable = false; Clear(); }
        }
        catch (Exception) when (cancellation.IsCancellationRequested || _host.SelectedProject != project) { }
    }

    internal void Clear()
    {
        var reviewer = Reviewer;
        Reviewer = null;
        reviewer?.Dispose();
        _refresh?.Cancel();
        _refresh?.Dispose();
        _refresh = null;
        ClearDiffLines();
        Files.Clear();
        FilteredFiles.Clear();
        DiffLines.Clear();
        SelectedFile = null;
        State = "idle";
        Error = string.Empty;
        DiffState = "idle";
        DiffError = string.Empty;
        Patch = string.Empty;
        Branch = string.Empty;
        ChangedFiles = 0;
        Additions = 0;
        Deletions = 0;
        StatusTruncated = false;
        DiffBinary = false;
        DiffTruncated = false;
        DiffAdditions = 0;
        DiffDeletions = 0;
    }

    // Session changes drop the rendered diff without resetting repository status.
    internal void ClearDiffLines()
    {
        _diff?.Cancel();
        _diff?.Dispose();
        _diff = null;
        DiffLines.Clear();
        Patch = string.Empty;
        DiffError = string.Empty;
        DiffBinary = false;
        DiffTruncated = false;
        DiffAdditions = 0;
        DiffDeletions = 0;
        DiffState = "idle";
    }

    // Applies the current scope and filter; exposed for tests that seed Files directly.
    internal void ApplyFilter()
    {
        var selectedPath = SelectedFile?.Path;
        FilteredFiles.Clear();
        foreach (var file in Files.Where(file =>
                     (Scope == "all" || Scope == "staged" && file.Staged || Scope == "unstaged" && file.Unstaged) &&
                     (Filter.Length == 0 || file.Path.Contains(Filter, StringComparison.OrdinalIgnoreCase))))
        {
            FilteredFiles.Add(file.ForScope(Scope));
        }
        var next = FilteredFiles.FirstOrDefault(file => file.Path == selectedPath) ?? FilteredFiles.FirstOrDefault();
        // Resetting the row collection also clears the ListBox selection, even for the same path.
        if (next is not null && SelectedFile == next) OnPropertyChanged(nameof(SelectedFile));
        else SelectedFile = next;
        OnPropertyChanged(nameof(HasFilteredFiles));
        OnPropertyChanged(nameof(FileCountText));
        OnPropertyChanged(nameof(EmptyMessage));
    }

    private void NotifyDiffPresentationChanged()
    {
        OnPropertyChanged(nameof(HasDiffLines));
        OnPropertyChanged(nameof(ShowDiffEmpty));
        OnPropertyChanged(nameof(CanCopyPatch));
        OnPropertyChanged(nameof(ShowDiffStats));
        OnPropertyChanged(nameof(EmptyMessage));
    }
}
