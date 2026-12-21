using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SunCode.Desktop.Models;
using SunCode.Desktop.ViewModels;
using SunCode.Desktop.Views.ProjectWorkspace;
using SunCode.Desktop.Views.ProjectWorkspace.Review;

namespace SunCode.Desktop.Tests;

[Collection("Avalonia UI")]
public sealed class WorkspaceInteractionTests(AvaloniaUiFixture ui)
{
    [Theory]
    [InlineData(1100, false, "en-US")]
    [InlineData(860, true, "zh-CN")]
    [InlineData(620, false, "zh-CN")]
    [InlineData(620, true, "en-US")]
    public Task PendingDecisionUsesTheSameSidebarThroughDismissalAndResize(int width, bool dark, string locale) =>
        ui.Run(() => WorkspaceTitleBarTests.WithResources(() =>
        {
            using var model = new DesktopViewModel();
            var request = QuestionInteractionTests.CreateRequest();
            model.PendingQuestion = request;
            model.Layout.UpdateLayoutSize(width, 620);
            var workspace = new ProjectWorkspace(OSPlatform.Linux) { DataContext = model };
            var window = new Window { Content = workspace, Width = width, Height = 620,
                RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light };
            void Render()
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
            }
            try
            {
                window.Show();
                Render();
                var banner = workspace.FindControl<Button>("PendingReviewButton")!;
                var layer = workspace.FindControl<Grid>("ReviewLayer")!;
                Assert.True(banner.IsEffectivelyVisible);
                Assert.False(layer.IsEffectivelyVisible);
                banner.Focus();
                banner.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Render();
                Assert.True(layer.IsEffectivelyVisible);
                Assert.Equal(392, layer.Bounds.Width);
                Assert.True(layer.Bounds.Height > 360);
                Assert.True(layer.IsKeyboardFocusWithin);
                var sidebar = Assert.Single(workspace.GetVisualDescendants().OfType<AgentSidebar>());
                Assert.True(sidebar.FindControl<Border>("PendingQuestionCard")!.IsFocused);
                request.Questions[0].CustomAnswer = "Preserve this answer";
                Assert.True(workspace.HandleEscape());
                Render();
                Assert.False(layer.IsEffectivelyVisible);
                Assert.True(banner.IsFocused);
                workspace.ToggleReviewPanel();
                Render();
                Assert.True(layer.IsEffectivelyVisible);
                window.Width = 1440;
                model.Layout.UpdateLayoutSize(1440, 620);
                Render();
                Assert.False(banner.IsEffectivelyVisible);
                Assert.False(model.Layout.OverlayVisible);
                Assert.True(layer.IsEffectivelyVisible);
                Assert.Equal(WorkspaceLayoutViewModel.DefaultReviewPaneWidth, layer.Bounds.Width);
                Assert.Same(sidebar, Assert.Single(workspace.GetVisualDescendants().OfType<AgentSidebar>()));
                Assert.Equal("Preserve this answer", model.PendingQuestion!.Questions[0].CustomAnswer);
            }
            finally { window.Close(); }
        }, locale));

    [Fact]
    public Task ApprovalCanOpenToolActivityAtMinimumWidth() => ui.Run(() => WorkspaceTitleBarTests.WithResources(() =>
    {
        using var model = new DesktopViewModel();
        model.PendingApproval = new ApprovalItem("approval", "shell", "{}");
        model.Layout.UpdateLayoutSize(620, 620);
        var workspace = new ProjectWorkspace(OSPlatform.Linux) { DataContext = model };
        var window = new Window { Content = workspace, Width = 620, Height = 620 };
        try
        {
            window.Show();
            workspace.ToggleReviewPanel();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var sidebar = Assert.Single(workspace.GetVisualDescendants().OfType<AgentSidebar>());
            Assert.True(sidebar.FindControl<Border>("PendingApprovalCard")!.IsFocused);
            model.Layout.OpenBottomDrawer(WorkspaceBottomDrawer.ToolActivity);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var drawer = workspace.FindControl<Grid>("DrawerLayer")!;
            Assert.True(drawer.Bounds.Height > 360);
            var tools = Assert.Single(drawer.GetVisualDescendants().OfType<ToolActivityViewer>());
            Assert.True(tools.IsEffectivelyVisible);
            Assert.InRange(tools.Bounds.Height, 360, drawer.Bounds.Height);
            Assert.False(sidebar.IsEffectivelyVisible);
            Assert.True(workspace.HandleEscape());
            Assert.False(model.Layout.EffectiveToolActivityVisible);
            Assert.False(workspace.HandleEscape());

            // Docking the same drawer must leave room for the pending strip and footer.
            window.Width = 860;
            model.Layout.UpdateLayoutSize(860, 620);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.True(workspace.FindControl<Button>("PendingReviewButton")!.IsEffectivelyVisible);
            Assert.True(tools.IsEffectivelyVisible);
            Assert.Equal(model.Layout.BottomDrawerRowHeight.Value, drawer.Bounds.Height);
            var bottom = drawer.TranslatePoint(new Point(0, drawer.Bounds.Height), workspace)!.Value.Y;
            Assert.InRange(bottom, 560, workspace.Bounds.Height - 22);
        }
        finally { window.Close(); }
    }));
}
