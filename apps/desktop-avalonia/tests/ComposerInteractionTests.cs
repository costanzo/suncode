using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SunCode.Desktop.Controls;
using SunCode.Desktop.Infrastructure;
using SunCode.Desktop.Models;
using SunCode.Desktop.ViewModels;
using SunCode.Desktop.Views.ProjectWorkspace;
using SunCode.Desktop.Views.ProjectWorkspace.Chat;
using SunCode.Sdk.Models;

namespace SunCode.Desktop.Tests;

[Collection("Avalonia UI")]
public sealed class ComposerInteractionTests(AvaloniaUiFixture ui)
{
    [Theory]
    [InlineData(620, true, "zh-CN")]
    [InlineData(1100, false, "en-US")]
    public Task ExpandedAndCompactShareTheDraftAndReactToTurnChanges(int width, bool dark, string locale) =>
        ui.Run(() => WorkspaceTitleBarTests.WithResources(() =>
        {
            using var model = CreateModel();
            model.Layout.UpdateLayoutSize(width, 520);
            var workspace = new ProjectWorkspace { DataContext = model };
            var window = new Window
            {
                Width = width, Height = 520, Content = workspace,
                RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
            };
            try
            {
                window.Show();
                Flush(window);
                var input = workspace.FindControl<ChatArea>("ChatArea")!.FindControl<ChatInput>("ChatInput")!;
                var compact = input.FindControl<TextBox>("ComposerInput")!;
                var primary = input.FindControl<Button>("ComposerPrimaryButton")!;
                var stop = input.FindControl<Button>("DraftStopButton")!;
                SetTurn(model, "running");
                Assert.True(model.IsComposerStopAction);
                Assert.True(primary.IsEnabled);
                Assert.False(stop.IsVisible);

                input.FindControl<Button>("ExpandComposerButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Flush(window);
                var modal = workspace.FindControl<SCModal>("ExpandedComposerModal")!;
                var expanded = workspace.FindControl<TextBox>("ExpandedComposerInput")!;
                var stopInModal = workspace.FindControl<Button>("ExpandedComposerStop")!;
                Assert.True(modal.IsOpen);
                Assert.False(modal.PrimaryEnabled);
                var action = modal.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "PART_PrimaryButton");
                Assert.False(action.IsEnabled);
                Assert.InRange(action.TranslatePoint(new Point(action.Bounds.Width, 0), window)!.Value.X, 0, width);
                Assert.InRange(expanded.TranslatePoint(default, window)!.Value.X, 0, width);
                Assert.Equal(LocalizationService.GetString("LocComposerQueue"), modal.PrimaryButtonText);
                Assert.True(stopInModal.IsEffectivelyVisible);
                Assert.True(expanded.AcceptsReturn);
                expanded.Text = "  ";
                Assert.False(modal.PrimaryEnabled);
                expanded.Text = "Keep this draft";
                Flush(window);
                Assert.True(modal.PrimaryEnabled);
                Assert.True(action.IsEnabled);
                Assert.Equal(expanded.Text, compact.Text);
                Assert.True(stop.IsVisible);
                Assert.True(primary.IsEnabled);
                Assert.False(model.IsComposerStopAction);
                SetTurn(model, "");
                Flush(window);
                Assert.False(stopInModal.IsVisible);
                Assert.False(stop.IsVisible);
                Assert.Equal(LocalizationService.GetString("LocSendMessage"), modal.PrimaryButtonText);
                Assert.Equal("Keep this draft", model.ComposerText);
                Assert.Equal(model.ComposerCharacterCount, workspace.FindControl<TextBlock>("ExpandedComposerCount")!.Text);
                modal.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "PART_SecondaryButton")
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Flush(window);
                Assert.False(modal.IsOpen);
                Assert.Equal("Keep this draft", compact.Text);
                Assert.True(compact.IsFocused);
            }
            finally { window.Close(); }
        }, locale));

    [Fact]
    public Task ImageOnlyAndUnconfiguredModelsKeepTheDraftAndStopAvailable() => ui.Run(() =>
    {
        using var model = CreateModel();
        var ready = model.SelectedModel!;
        var missing = new ModelItem("other", "other", "Other", "not_configured", true,
            ReasoningEfforts: ["low", "medium"]);
        model.Models.Add(missing);
        model.Providers.Add(new ProviderItem("other", "Other", false));
        model.SelectedReasoningEffort = "medium";
        var input = new ChatInput { DataContext = model };
        var groups = input.FindControl<SCGroupComboBox>("ModelSelector")!.GroupSource!.ToArray();
        Assert.False(groups[0].HasSecondaryText);
        Assert.True(groups[1].HasSecondaryText);
        Assert.True(groups[1].Items.Single().IsEnabled);
        model.ComposerAttachments.Add(new ComposerAttachment("image", "draft",
            new RenderTargetBitmap(new PixelSize(2, 2)), "", "clipboard", null));
        Assert.True(model.CanSubmit);
        SetTurn(model, "active");
        Assert.True(model.ShowDraftStop);
        Assert.True(model.CanSubmit);
        model.SelectComposerModel(missing);
        Assert.True(model.IsModelUnavailable);
        Assert.True(model.CanChooseModel);
        Assert.False(model.CanCompose);
        Assert.False(model.CanAttachImages);
        Assert.False(model.CanChooseReasoningEffort);
        Assert.False(model.CanSubmit);
        Assert.True(model.ShowDraftStop);
        Assert.Equal("medium", model.SelectedReasoningEffort);
        SetTurn(model, "");
        model.SelectComposerModel(ready with { SupportsVision = false, ReasoningEfforts = ["low"] });
        Assert.True(model.HasUnsupportedDraftImages);
        Assert.False(model.CanSubmit);
        Assert.Equal("low", model.SelectedReasoningEffort);
        model.SelectComposerModel(ready);
        Assert.Single(model.ComposerAttachments);
        Assert.True(model.CanSubmit);
    });

    [Fact]
    public Task MissingCredentialOffersTheModelMenuWithoutLosingTheDraft() => ui.Run(() => WorkspaceTitleBarTests.WithResources(() =>
    {
        using var model = CreateModel();
        var ready = model.SelectedModel!;
        var missing = ready with { Id = "missing-key", Provider = "other", ProviderLabel = "Other", Availability = "not_configured" };
        model.Providers.Add(new ProviderItem("other", "Other", false));
        model.Models.Add(missing);
        model.ComposerText = "Draft while running";
        model.SelectComposerModel(missing);
        SetTurn(model, "turn");
        var chat = new ChatInput { DataContext = model };
        var window = new Window { Content = chat, Width = 360, Height = 440 };
        try
        {
            window.Show();
            Flush(window);
            var input = chat.FindControl<TextBox>("ComposerInput")!;
            var modelSelector = chat.FindControl<SCGroupComboBox>("ModelSelector")!;
            var switchModel = chat.FindControl<Button>("SwitchModelButton")!;
            Assert.Equal("Draft while running", input.Text);
            Assert.False(input.IsEnabled);
            Assert.False(chat.FindControl<Button>("AddAttachmentButton")!.IsEnabled);
            Assert.False(chat.FindControl<Button>("ExpandComposerButton")!.IsEnabled);
            Assert.False(chat.FindControl<Button>("ComposerPrimaryButton")!.IsEnabled);
            Assert.False(chat.FindControl<SCFlatComboBox>("ReasoningSelector")!.IsEnabled);
            Assert.True(chat.FindControl<Button>("DraftStopButton")!.IsEffectivelyVisible);
            Assert.False(chat.FindControl<TextBlock>("DraftStopLabel")!.IsVisible);
            Assert.True(chat.FindControl<Button>("ConfigureKeyButton")!.IsEffectivelyVisible);
            Assert.True(switchModel.IsEffectivelyEnabled);
            switchModel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Flush(window);
            var flyout = modelSelector.FindControl<Button>("GroupedButton")!.Flyout!;
            Assert.True(flyout.IsOpen);
            flyout.Hide();
            model.SelectComposerModel(ready);
            Flush(window);
            Assert.False(switchModel.IsEffectivelyVisible);
            Assert.True(input.IsEnabled);
            Assert.Equal("Draft while running", input.Text);
            Assert.True(chat.FindControl<Button>("ComposerPrimaryButton")!.IsEnabled);
        }
        finally { window.Close(); }
    }));

    [Fact]
    public Task UndoSurvivesTheLastRowAndCannotSteerAnotherTurnOrSession() => ui.Run(() => WorkspaceTitleBarTests.WithResources(() =>
    {
        using var model = CreateModel();
        var chat = new ChatInput { DataContext = model };
        var window = new Window { Content = chat, Width = 410, Height = 500 };
        try
        {
            SetTurn(model, "original");
            var row = new QueuedInputItem
            {
                QueuedId = "one", Position = 1, Mode = "steering", IsTurnActive = true,
                Text = new string('a', 180), ImageIds = ["image"]
            };
            model.QueuedInputs.Add(row);
            window.Show();
            Flush(window);
            var queue = chat.FindControl<Border>("QueuePanel")!;
            var composer = chat.FindControl<Border>("ComposerSurface")!;
            var composerHeight = composer.Bounds.Height;
            row.IsExpanded = true;
            Flush(window);
            Assert.InRange(queue.Bounds.Height, 60, 180);
            model.QueuedInputsCollapsed = true;
            Flush(window);
            Assert.True(queue.IsEffectivelyVisible);
            Assert.Equal(composerHeight, composer.Bounds.Height);
            Assert.True(row.IsExpanded);
            Assert.True(row.IsSteering);
            Assert.False(row.CanSteer);
            var message = new QueuedMessageSnapshot(row.QueuedId, 1, row.Mode, row.Text, row.ImageIds);
            SetTurn(model, "");
            Assert.False(row.CanSteer);
            Assert.Equal("Follow-up · Pending", row.ModeText);
            Assert.Equal("followup", row.Mode);
            model.QueuedInputs.Clear();
            model.RememberRemovedInput("session", "original", message);
            Flush(window);
            Assert.False(queue.IsVisible);
            var undo = chat.FindControl<Button>("QueueUndoButton")!;
            Assert.True(undo.IsEffectivelyVisible);
            Assert.True(undo.Focus(NavigationMethod.Tab));
            Assert.Null(model.RemovedInput!.Expiry);
            Assert.Equal(message, model.RemovedInput.ForTurn("original"));
            Assert.Equal(message with { Mode = "followup" }, model.RemovedInput.ForTurn(""));
            Assert.Equal(message with { Mode = "followup" }, model.RemovedInput.ForTurn("next"));
            SelectSession(model, "other");
            Assert.False(model.HasRemovedQueuedInput);
            SelectSession(model, "session");
            Assert.True(model.HasRemovedQueuedInput);
            Assert.NotNull(model.RemovedInput!.Expiry);
        }
        finally { window.Close(); }
    }));

    [Fact]
    public Task QueuedImagesStayOutOfDraftsAndReachTheirOwnMessages() => ui.Run(() =>
    {
        using var model = CreateModel();
        const string thumbnail = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=";
        static SessionImage Image(string id) => new(id, "session", id, "clipboard", null, "", thumbnail, "");
        var first = Image("first");
        var second = Image("second");
        var removed = Image("removed");
        var draft = Image("draft");
        Assert.False(model.AttachUploadedImage(Image("late") with { SessionId = "other" }));
        Assert.True(model.AttachUploadedImage(first));
        Assert.True(model.AttachUploadedImage(second));
        model.QueuedInputs.Add(new QueuedInputItem
        {
            QueuedId = "queue", Position = 1, Mode = "followup", Text = "", ImageIds = ["first", "second"]
        });
        model.RememberRemovedInput("session", "turn", new("deleted", 2, "followup", "", ["removed"]));
        model.RestoreDraftImages([first, second, removed, draft]);
        Assert.Equal("draft", Assert.Single(model.ComposerAttachments).ImageId);

        var message = new AgentMessage("user", [new("image_ref", "second"), new("image_ref", "first")], null, null);
        model.ApplyEvent(new AgentEvent("session", "2026-11-12T10:00:00Z", AgentEventTypes.MessageUser,
            new(TurnId: "turn", MessageId: "message", QueuedId: "queue", Message: message)), live: false);
        Assert.Equal(["second", "first"], Assert.Single(model.Messages).Attachments.Select(item => item.ImageId));
        Assert.Equal("draft", Assert.Single(model.ComposerAttachments).ImageId);
    });

    private static DesktopViewModel CreateModel()
    {
        var model = new DesktopViewModel();
        ((IViewModelHost)model).ReportSuccess("Connected");
        model.SetSelectedProjectForTests(new ProjectItem("project", "Project", ""));
        SelectSession(model, "session");
        var ready = new ModelItem("ready", "ready", "Ready", "configured", true, SupportsVision: true);
        model.Providers.Add(new ProviderItem("ready", "Ready", true));
        model.Models.Add(ready);
        model.SelectedModel = ready;
        return model;
    }

    private static void SelectSession(DesktopViewModel model, string id) =>
        typeof(DesktopViewModel).GetProperty(nameof(DesktopViewModel.SelectedSession))!
            .SetValue(model, new SessionItem(id, "Session", "now", false));

    private static void SetTurn(DesktopViewModel model, string id) =>
        typeof(DesktopViewModel).GetProperty(nameof(DesktopViewModel.ActiveTurnId))!.SetValue(model, id);

    private static void Flush(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }
}
