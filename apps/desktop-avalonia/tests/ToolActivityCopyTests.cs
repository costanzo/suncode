using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using SunCode.Desktop.Infrastructure;
using SunCode.Desktop.ViewModels;
using SunCode.Desktop.Views.ProjectWorkspace.Review;

namespace SunCode.Desktop.Tests;

[Collection("Avalonia UI")]
public sealed class ToolActivityCopyTests(AvaloniaUiFixture ui)
{
    [Theory]
    [InlineData("en-US")]
    [InlineData("zh-CN")]
    public Task ClipboardAndFeedbackFollowTheSelectedCall(string locale) => ui.Run(async () =>
    {
        var app = Application.Current!;
        var theme = new FluentTheme();
        var language = LocalizationService.CreateDictionary(locale);
        app.Styles.Add(theme);
        app.Resources.MergedDictionaries.Add(language);
        using var model = new DesktopViewModel();
        var viewer = new ToolActivityViewer { DataContext = model };
        var window = new Window { Content = viewer, Width = 540, Height = 360 };
        try
        {
            window.Show();
            var copy = viewer.FindControl<Button>("CopyToolButton")!;
            var success = viewer.FindControl<TextBlock>("ToolCopySuccess")!;
            Assert.False(copy.IsEffectivelyEnabled);
            var activity = model.ToolActivity;
            var turn = activity.EnsureTurn("turn");
            activity.Upsert(turn, "call", "bash", "running", "run tests", "", "first line", "");
            Assert.True(copy.IsEffectivelyEnabled);
            copy.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(activity.SelectedDetails(), await window.Clipboard!.TryGetTextAsync());
            Assert.True(success.IsEffectivelyVisible);
            Assert.False(viewer.FindControl<TextBlock>("ToolCopyFailure")!.IsVisible);
            activity.Upsert(turn, "other", "read", "succeeded", "README", "text", "", "");
            activity.Select(turn.Tools[1]);
            Assert.False(success.IsVisible);
            activity.ReplaceAll([]);
            Assert.False(copy.IsEffectivelyEnabled);
        }
        finally
        {
            window.Close();
            app.Resources.MergedDictionaries.Remove(language);
            app.Styles.Remove(theme);
        }
    });
}
