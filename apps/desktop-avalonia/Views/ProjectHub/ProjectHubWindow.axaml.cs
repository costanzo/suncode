using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SunCode.Desktop.Models;
using SunCode.Desktop.ViewModels;
using SunCode.Desktop.Infrastructure;

namespace SunCode.Desktop.Views.ProjectHub;

public sealed partial class ProjectHubWindow : Window
{
    private bool _initialized;
    private readonly DesktopMenuController _desktopMenus;

    public ProjectHubWindow()
    {
        InitializeComponent();
        WindowDecorations = Avalonia.Controls.WindowDecorations.Full;
        Icon = AppIcon.Window;
        _desktopMenus = new DesktopMenuController(() => this, () => (DataContext as ProjectHubViewModel)?.Services,
            () => null, OpenProjectPickerAsync);
        NativeMenu.SetMenu(this, _desktopMenus.Menu);
        AddHandler(KeyDownEvent, WindowKeyDown, RoutingStrategies.Tunnel);
        Opened += OnOpened;
        Closed += (_, _) => _desktopMenus.Detach();
    }

    private ProjectHubViewModel ViewModel => (ProjectHubViewModel)DataContext!;

    private async void OnOpened(object? sender, EventArgs e)
    {
        if (_initialized) return;
        _initialized = true;
        await ViewModel.InitializeAsync();
        ViewModel.UpdateLayoutWidth(Bounds.Width);
        _desktopMenus.Refresh();
    }

    private async void OpenProject(object? sender, RoutedEventArgs e) => await OpenProjectPickerAsync();

    private async void ProjectClicked(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is ProjectItem project)
            await OpenProjectAsync(project);
    }

    private void OpenSettings(object? sender, RoutedEventArgs e) => ShowSettings();

    internal async Task OpenProjectPickerAsync()
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = this.TryGetResource("LocOpenLocalFolder", ActualThemeVariant, out var title)
                ? title as string ?? "Open a local project"
                : "Open a local project",
            AllowMultiple = false
        });
        var folder = folders.FirstOrDefault();
        var path = folder?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path) && folder?.Path is { IsFile: true } uri)
        {
            path = uri.LocalPath;
        }
        if (string.IsNullOrWhiteSpace(path)) return;
        if (Application.Current is App app) await app.OpenProjectPathAsync(path);
    }

    private async Task OpenProjectAsync(ProjectItem project)
    {
        if (Application.Current is App app) await app.OpenProjectWindowAsync(project);
    }

    private void ShowSettings()
    {
        if (Application.Current is App app) app.ShowSettings(this);
    }

    private void WindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (!OperatingSystem.IsMacOS()) return;
        var commandModifier = e.KeyModifiers.HasFlag(KeyModifiers.Meta) || e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (!commandModifier || e.Key != Key.OemComma) return;
        e.Handled = true;
        ShowSettings();
    }
}
