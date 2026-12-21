using System.Windows.Input;
using SunCode.Desktop.Controls;
using SunCode.Desktop.Infrastructure;
using SunCode.Desktop.Models;
using static SunCode.Desktop.ViewModels.SettingsFormatting;

namespace SunCode.Desktop.ViewModels;

// Defaults page: the global default model (saved on selection) and the
// project tool-call limit (saved explicitly while it differs from the baseline).
public sealed class DefaultsSettingsViewModel : ObservableObject
{
    private readonly DesktopViewModel _desktop;
    private readonly AsyncRelayCommand _saveToolCallLimit;
    private IReadOnlyList<SCComboBoxItem> _modelOptions = [];
    private SCComboBoxItem? _selectedModel;
    private decimal? _toolCallLimit;
    private bool _hasInvalidLimitText;
    private int _baselineToolCallLimit;
    private bool _loaded;
    private string _statusText = string.Empty;
    private StatusTone _statusTone;

    internal DefaultsSettingsViewModel(DesktopViewModel desktop)
    {
        _desktop = desktop;
        _saveToolCallLimit = new AsyncRelayCommand(SaveToolCallLimitAsync, () => IsToolCallLimitDirty);
    }

    public ICommand SaveToolCallLimitCommand => _saveToolCallLimit;

    public IReadOnlyList<SCComboBoxItem> ModelOptions { get => _modelOptions; private set => SetProperty(ref _modelOptions, value); }

    public SCComboBoxItem? SelectedModel
    {
        get => _selectedModel;
        set
        {
            if (!SetProperty(ref _selectedModel, value)) return;
            NotifyCredentialChanged();
            if (value?.Value is ModelItem model) _ = _desktop.SaveDefaultModelAsync(model);
        }
    }

    public ModelItem? MissingCredentialModel => SelectedModel?.Value is ModelItem { Configured: false } model ? model : null;
    public bool NeedsCredential => MissingCredentialModel is not null;
    public string CredentialHint => MissingCredentialModel is { } model
        ? LF("LocComposerNeedsKey", "{0} requires an API key.", model.ProviderLabel)
        : string.Empty;

    private void NotifyCredentialChanged()
    {
        OnPropertyChanged(nameof(NeedsCredential));
        OnPropertyChanged(nameof(CredentialHint));
    }

    public decimal? ToolCallLimit
    {
        get => _toolCallLimit;
        set
        {
            if (!SetProperty(ref _toolCallLimit, value)) return;
            StatusText = string.Empty;
            RefreshDirty();
        }
    }

    public bool HasInvalidLimitText
    {
        get => _hasInvalidLimitText;
        set
        {
            if (!SetProperty(ref _hasInvalidLimitText, value)) return;
            StatusText = string.Empty;
            RefreshDirty();
        }
    }

    public bool CanEditToolCallLimit => _loaded && _desktop.IsProjectOpen;
    public bool ToolCallLimitInvalid => CanEditToolCallLimit && !ValidLimit;
    private bool ValidLimit => !HasInvalidLimitText && ToolCallLimit is >= 1 and <= DesktopViewModel.MaxToolCallLimit
        && decimal.Truncate(ToolCallLimit.Value) == ToolCallLimit.Value;

    public string ToolCallLimitScopeText => !_loaded ? string.Empty
        : _desktop.SelectedProject is { } project
            ? LF("LocProjectScope", "Project: {0}", project.DisplayName)
            : L("LocOpenProjectToConfigure", "Open a project to configure this setting.");

    public bool IsToolCallLimitDirty =>
        CanEditToolCallLimit && ValidLimit && ToolCallLimit != _baselineToolCallLimit;

    public string StatusText { get => _statusText; private set => SetProperty(ref _statusText, value); }
    public StatusTone StatusTone { get => _statusTone; private set => SetProperty(ref _statusTone, value); }

    // Call after the project tool-call limit has been loaded.
    public void Load()
    {
        _loaded = true;
        _toolCallLimit = _desktop.ToolCallLimit;
        _baselineToolCallLimit = _desktop.ToolCallLimit;
        OnPropertyChanged(nameof(ToolCallLimit));
        OnPropertyChanged(nameof(CanEditToolCallLimit));
        OnPropertyChanged(nameof(ToolCallLimitScopeText));
        RefreshModelOptions();
        RefreshDirty();
    }

    // A session may use a different model than the saved default.
    public void RefreshModelOptions()
    {
        ModelOptions = _desktop.Models.Select(model => new SCComboBoxItem(model.Id, model,
            model.Configured ? null : L("LocApiKeyRequired", "API key required"))).ToArray();
        var defaultId = _desktop.DefaultModelId ?? _desktop.SelectedModel?.Id;
        _selectedModel = ModelOptions.FirstOrDefault(item => item.Value is ModelItem model && model.Id == defaultId);
        OnPropertyChanged(nameof(SelectedModel));
        NotifyCredentialChanged();
    }

    private async Task SaveToolCallLimitAsync()
    {
        if (!IsToolCallLimitDirty || ToolCallLimit is not { } value) return;
        var saved = await _desktop.SaveProjectToolCallLimitAsync(decimal.ToInt32(value));
        StatusText = _desktop.StatusText;
        StatusTone = SaveResultTone(saved);
        if (saved) _baselineToolCallLimit = _desktop.ToolCallLimit;
        RefreshDirty();
    }

    private void RefreshDirty()
    {
        OnPropertyChanged(nameof(ToolCallLimitInvalid));
        OnPropertyChanged(nameof(IsToolCallLimitDirty));
        _saveToolCallLimit.RaiseCanExecuteChanged();
    }
}
