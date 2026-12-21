using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using SunCode.Desktop.Models;
using SunCode.Desktop.ViewModels;
using SunCode.Desktop.Views.ProjectWorkspace.Review;
using SunCode.Sdk.Models;

namespace SunCode.Desktop.Tests;

[Collection("Avalonia UI")]
public sealed class ReviewDecisionTests(AvaloniaUiFixture ui)
{
    [Fact]
    public Task PendingDecisionTakesPrecedenceOverRunningAndCancellationKeepsTheDraft() => ui.Run(() =>
    {
        using var model = new DesktopViewModel();
        Assert.True(model.ShowReviewEmpty);
        Send(model, AgentEventTypes.TurnState, new(TurnId: "turn", State: "admitted"));
        Assert.True(model.IsReviewRunning);
        Send(model, AgentEventTypes.ApprovalRequested, new(TurnId: "turn", ApprovalId: "approval", Operation: "bash"));
        Assert.True(model.IsReviewApproval);
        Assert.False(model.IsReviewRunning);
        Assert.True(model.ShowReviewActivity);
        Send(model, AgentEventTypes.ApprovalResolved, new(TurnId: "turn", ApprovalId: "approval", Decision: "allow_session"));
        Assert.True(model.FullControlEnabled);
        Assert.True(model.IsReviewRunning);
        Send(model, AgentEventTypes.QuestionAsked, new(TurnId: "turn", RequestId: "question", Questions:
            [new("Which file?", "File", [new("README.md", "")], false, true)]));
        Assert.True(model.IsReviewQuestion);
        Assert.False(model.IsReviewRunning);
        Assert.True(model.ShowReviewActivity);
        Send(model, AgentEventTypes.QuestionRejected, new(TurnId: "turn", RequestId: "question"));
        model.ComposerText = "Draft for next turn";
        Send(model, AgentEventTypes.TurnState, new(TurnId: "turn", State: "cancelled"));
        Assert.True(model.IsReviewCancelled);
        Assert.False(model.ShowReviewActivity);
        Assert.False(model.ShowReviewEmpty);
        Assert.Null(model.ReviewFailure);
        Assert.Equal("Draft for next turn", model.ComposerText);
    });

    [Theory]
    [InlineData("denied", "user_denied", "authorization_denied")]
    [InlineData("failed", "process_start_failed", "process_start_failed")]
    public Task ToolFailureRevealsTheExactCallInTheFailedTurn(string state, string reason, string stop) => ui.Run(async () =>
    {
        using var model = new DesktopViewModel();
        Send(model, AgentEventTypes.ToolState, new(TurnId: "earlier", ToolCallId: "call", State: state, Reason: reason));
        Send(model, AgentEventTypes.ToolState, new(TurnId: "turn", ToolCallId: "other", State: "succeeded"));
        Send(model, AgentEventTypes.ToolState, new(TurnId: "turn", ToolCallId: "call", Name: "bash", State: state, Reason: reason));
        Send(model, AgentEventTypes.TurnState, new(TurnId: "turn", State: "failed", Reason: stop));
        var failure = Assert.IsType<TurnFailureItem>(model.ReviewFailure);
        Assert.False(failure.HasProviderCall);
        Assert.True(failure.HasToolCall);
        Assert.Equal(state == "denied", failure.IsDenied);

        await model.OpenFailureDetailsAsync();

        Assert.True(model.Layout.ToolActivityVisible);
        Assert.False(model.Layout.ProviderTraceVisible);
        Assert.Equal("turn", model.ToolActivity.SelectedTool?.TurnId);
        Assert.Equal("call", model.ToolActivity.SelectedTool?.ToolCallId);
    });

    [Fact]
    public Task LateApprovalEventsAndCompletionsCannotReplaceTheCurrentDecision() => ui.Run(() =>
    {
        using var model = new DesktopViewModel();
        typeof(DesktopViewModel).GetProperty(nameof(DesktopViewModel.SelectedSession))!
            .SetValue(model, new SessionItem("session", "Current", "", false));
        var current = new ApprovalItem("current", "bash", "{}");
        model.PendingApproval = current;
        Send(model, AgentEventTypes.ApprovalResolved, new(ApprovalId: "prior", Decision: "allow_session"));
        model.ApplyApprovalDecision("previous-session", "current", "allow_session");
        model.ApplyApprovalDecision("session", "prior", "allow_session");
        Assert.Same(current, model.PendingApproval);
        Assert.False(model.FullControlEnabled);
        model.ApplyApprovalDecision("session", "current", "allow_once");
        Assert.Null(model.PendingApproval);
        Assert.False(model.FullControlEnabled);
    });

    [Theory]
    [InlineData("succeeded", null)]
    [InlineData("failed", "process_start_failed")]
    public Task RecoveredAndAmbiguousCallsDoNotOfferToolNavigation(string state, string? reason) => ui.Run(() =>
    {
        using var model = new DesktopViewModel();
        Send(model, AgentEventTypes.ToolState, new(TurnId: "turn", ToolCallId: "first", State: "failed", Reason: "process_start_failed"));
        Send(model, AgentEventTypes.ToolState, new(TurnId: "turn", ToolCallId: "last", State: state, Reason: reason));
        Send(model, AgentEventTypes.TurnState, new(TurnId: "turn", State: "failed", Reason: "process_start_failed"));
        Assert.False(model.ReviewFailure!.HasToolCall);
    });

    [Fact]
    public Task RestoredDenialUsesThePersistedCallEvenWithoutATurnError() => ui.Run(() =>
    {
        using var model = new DesktopViewModel();
        var snapshot = JsonSerializer.Deserialize<SessionSnapshot>("""
            {"messages":[],"images":[],"conversationTurns":[{"turnId":"turn","state":"failed","messages":[],"todos":[],
              "toolUses":[{"toolCallId":"call","name":"bash","state":"denied","errorCode":"user_denied"}]}]}
            """, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        model.ApplySnapshot(DesktopViewModel.ProjectSnapshot(snapshot));
        Assert.True(model.ReviewFailure!.IsDenied);
        Assert.Equal("call", model.ReviewFailure.ToolCallId);
    });

    [Fact]
    public Task NetworkFailureWithoutARequestOffersNoDrawerButTransportErrorsKeepTheExchange() => ui.Run(async () =>
    {
        using var model = new DesktopViewModel();
        Send(model, AgentEventTypes.TurnState, new(TurnId: "turn", State: "failed", Reason: "network_unavailable"));
        Assert.True(model.ReviewFailure!.IsNetworkFailure);
        await model.OpenFailureDetailsAsync();
        Assert.False(model.Layout.ProviderTraceVisible);
        Assert.False(model.Layout.ToolActivityVisible);
        var transport = new TurnFailureItem("turn", "transient", "OpenAI request transport failed", "exchange");
        Assert.True(transport.IsNetworkFailure);
        Assert.True(transport.HasProviderCall);
        Assert.False((transport with { Message = "Service busy" }).IsNetworkFailure);
    });

    [Fact]
    public Task RetainedChangesReplaceIdleGuidanceAndKeepTheDistinctPathSuffix() => ui.Run(() =>
    {
        using var model = new DesktopViewModel();
        foreach (var path in new[] { "src/alpha/ui/View.axaml", "src/beta/ui/View.axaml" })
            Send(model, AgentEventTypes.CheckpointCaptured, new(TurnId: "turn", Path: path, CurrentSha256: "abc"));
        Send(model, AgentEventTypes.TurnState, new(TurnId: "turn", State: "completed"));
        Assert.True(model.IsReviewIdle);
        Assert.False(model.ShowReviewEmpty);
        Assert.Equal("src/alpha/ui/View.axaml", model.TurnChanges[0].Path);
        Assert.Equal("alpha/ui/View.axaml", model.TurnChanges[0].ShortPath);
        Assert.Equal("beta/ui/View.axaml", model.TurnChanges[1].ShortPath);
        Send(model, AgentEventTypes.CheckpointCaptured, new(TurnId: "turn", Path: "src/beta/ui/View.axaml"));
        Assert.Equal("ui/View.axaml", Assert.Single(model.TurnChanges).ShortPath);
        Send(model, AgentEventTypes.TurnState, new(TurnId: "next", State: "admitted"));
        Assert.False(model.HasTurnChanges);
    });

    [Theory]
    [InlineData(240, false, "en-US")]
    [InlineData(312, true, "zh-CN")]
    public Task FullControlScopePrecedesTheGrantAndDenialOnlyOffersTheMatchingTool(int width, bool dark, string locale) =>
        ui.Run(() => WorkspaceTitleBarTests.WithResources(() =>
        {
            using var model = new DesktopViewModel();
            Send(model, AgentEventTypes.TurnState, new(TurnId: "turn", State: "awaiting_approval"));
            Send(model, AgentEventTypes.ApprovalRequested, new(TurnId: "turn", ApprovalId: "approval", Operation: "bash",
                Arguments: JsonSerializer.SerializeToElement(new { command = "vite build", workdir = "design-system" })));
            var sidebar = new AgentSidebar { DataContext = model };
            var window = new Window
            {
                Content = sidebar, Width = width, Height = 750,
                RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
            };
            try
            {
                window.Show();
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var grant = sidebar.FindControl<Button>("AllowSessionButton")!;
                var scope = sidebar.FindControl<TextBlock>("FullControlScope")!;
                Assert.True(grant.IsEffectivelyVisible);
                Assert.True(scope.IsEffectivelyVisible);
                Assert.Equal(scope.Text, AutomationProperties.GetHelpText(grant));
                Assert.True(scope.Bounds.Bottom <= grant.Bounds.Top);
                Assert.Equal(12, grant.FontSize);
                Assert.Equal(14, sidebar.FindControl<TextBlock>("ReviewHeading")!.FontSize);
                Assert.Equal(locale == "zh-CN" ? "运行 Shell 命令" : "Run a shell command", model.PendingApproval!.ActionText);

                Send(model, AgentEventTypes.ApprovalResolved, new(TurnId: "turn", ApprovalId: "approval", Decision: "deny"));
                Send(model, AgentEventTypes.ToolState, new(TurnId: "turn", ToolCallId: "call", Name: "bash", State: "denied", Reason: "user_denied"));
                Send(model, AgentEventTypes.TurnState, new(TurnId: "turn", State: "failed", Reason: "authorization_denied"));
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var tool = sidebar.FindControl<Button>("FailureToolButton")!;
                Assert.True(tool.IsEffectivelyVisible);
                Assert.False(sidebar.FindControl<Button>("FailureSummaryButton")!.IsEffectivelyVisible);
                tool.Focus(NavigationMethod.Tab);
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                Dispatcher.UIThread.RunJobs();
                Assert.True(model.Layout.ToolActivityVisible);
                Assert.Equal("call", model.ToolActivity.SelectedTool?.ToolCallId);
            }
            finally { window.Close(); }
        }, locale));

    private static void Send(DesktopViewModel model, string type, AgentEventPayload payload) =>
        model.ApplyEvent(new AgentEvent("session", "2026-11-12T10:00:00Z", type, payload), live: false);
}
