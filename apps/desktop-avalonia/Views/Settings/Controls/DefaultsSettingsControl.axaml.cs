using Avalonia.Controls;
using Avalonia.Interactivity;
using SunCode.Desktop.ViewModels;

namespace SunCode.Desktop.Views.Settings.Controls;

public sealed partial class DefaultsSettingsControl : UserControl
{
    public DefaultsSettingsControl() => InitializeComponent();

    private void ConfigureProvider(object? sender, RoutedEventArgs e)
    {
        if (DataContext is DefaultsSettingsViewModel { MissingCredentialModel: { } model } &&
            TopLevel.GetTopLevel(this) is SettingsWindow settings)
            settings.NavigateToProvider(model.Provider);
    }
}
