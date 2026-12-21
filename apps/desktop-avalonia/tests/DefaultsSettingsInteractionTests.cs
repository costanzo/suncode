using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SunCode.Desktop.ViewModels;
using SunCode.Desktop.Views.Settings.Controls;

namespace SunCode.Desktop.Tests;

[Collection("Avalonia UI")]
public sealed class DefaultsSettingsInteractionTests(AvaloniaUiFixture ui)
{
    [Theory]
    [InlineData("en-US", false)]
    [InlineData("zh-CN", true)]
    public Task InvalidTextCannotSaveThePreviousValidLimit(string locale, bool dark) =>
        ui.Run(() => WorkspaceTitleBarTests.WithResources(() =>
        {
            using var desktop = new DesktopViewModel();
            desktop.SetSelectedProjectForTests(new("sample", "Sample", "/sample"));
            var model = new DefaultsSettingsViewModel(desktop);
            model.Load();
            var panel = new DefaultsSettingsControl { DataContext = model };
            var window = new Window { Content = panel, Width = 482, Height = 466,
                RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light };
            try
            {
                window.Show();
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var numeric = Assert.Single(panel.GetVisualDescendants().OfType<NumericUpDown>());
                var field = Assert.Single(numeric.GetVisualDescendants().OfType<TextBox>());
                var save = Assert.Single(panel.GetVisualDescendants().OfType<Button>(),
                    button => ReferenceEquals(button.Command, model.SaveToolCallLimitCommand));
                Assert.False(save.IsEffectivelyEnabled);
                field.Focus();
                foreach (var text in new[] { "257", "0", "2.5", "", "999999999999999999999999999999" })
                {
                    field.Text = "123";
                    Dispatcher.UIThread.RunJobs();
                    Assert.True(save.IsEffectivelyEnabled);
                    field.Text = text;
                    Dispatcher.UIThread.RunJobs();
                    Assert.True(model.ToolCallLimitInvalid, $"Expected a validation error for '{text}'");
                    Assert.False(save.IsEffectivelyEnabled);
                }
                field.Text = "256";
                Dispatcher.UIThread.RunJobs();
                Assert.False(model.ToolCallLimitInvalid);
                Assert.True(save.IsEffectivelyEnabled);
                Assert.Equal(256m, model.ToolCallLimit);
            }
            finally { window.Close(); }
        }, locale));
}
