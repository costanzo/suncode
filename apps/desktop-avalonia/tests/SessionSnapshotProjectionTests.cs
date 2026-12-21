using System.Globalization;
using System.Text.Json;
using SunCode.Desktop.Models;
using SunCode.Desktop.ViewModels;
using SunCode.Sdk.Models;

namespace SunCode.Desktop.Tests;

public sealed class SessionSnapshotProjectionTests
{
    [Fact]
    public void ConversationDurationUsesCompactMutedLabelText()
    {
        var message = new MessageItem
        {
            Role = "assistant",
            Text = "done",
            ContentSequence = 1,
            IsFinalAssistant = true,
            DurationText = "1.2 s"
        };

        Assert.True(message.ShowDuration);
        Assert.Equal("Worked for 1.2 s", message.DurationLabel);
        Assert.Equal("1 s", DesktopViewModel.FormatDuration(
            "2026-09-12T00:00:00.000Z",
            "2026-09-12T00:00:01.200Z",
            "completed"));
    }

    [Fact]
    public void CompletionTimeIncludesTheLocalDateOnlyForEarlierDays()
    {
        var local = new DateTimeOffset(new DateTime(2026, 9, 12, 12, 34, 0, DateTimeKind.Local));
        var completed = local.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
        Assert.Equal("12:34", SessionSnapshotProjector.FormatCompletionTime(completed, local.AddHours(1)));
        Assert.Equal("09-12 12:34", SessionSnapshotProjector.FormatCompletionTime(completed, local.AddDays(1)));
        Assert.Equal("2026-09-12 12:34", SessionSnapshotProjector.FormatCompletionTime(completed, local.AddYears(1)));
    }

    [Fact]
    public void IntermediateAssistantPresentationIsNotFinal()
    {
        var message = new MessageItem
        {
            Role = "assistant",
            Text = "Inspecting the project structure.",
            ContentSequence = 1
        };

        Assert.True(message.IsIntermediateAssistant);
        Assert.False(message.IsFinalAssistant);
        message.IsFinalAssistant = true;
        Assert.False(message.IsIntermediateAssistant);
    }

    [Fact]
    public void SnapshotProjectsTurnTimingToTheFinalAssistantMessage()
    {
        var snapshot = Snapshot("""
        {
          "conversationTurns": [{
            "turnId": "turn-1",
            "state": "completed",
            "createdAt": "2001-09-12T00:00:00.000Z",
            "startedAt": "2001-09-12T00:00:00.000Z",
            "completedAt": "2001-09-12T00:00:01.200Z",
            "messages": [{
              "messageId": "assistant-1",
              "role": "assistant",
              "message": {"content": [{"type": "text", "text": "done"}]}
            }]
          }]
        }
        """);

        var assistant = Assert.Single(DesktopViewModel.ProjectSnapshot(snapshot).Messages);
        Assert.Equal("Worked for 1 s", assistant.DurationLabel);
        Assert.True(assistant.ShowDuration);
        Assert.Equal(
            DateTimeOffset.Parse("2001-09-12T00:00:01.200Z").ToLocalTime()
                .ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            assistant.CompletionTimeText);
        Assert.True(assistant.HasCompletionTime);
    }

    [Fact]
    public void ProjectionExtractsMessageOwnedImageReferences()
    {
        var message = Message("""
        {
          "role":"user",
          "content":[
            {"type":"text","text":"inspect"},
            {"type":"image_ref","text":"image-1"},
            {"type":"image_ref","text":"image-2"}
          ]
        }
        """);

        Assert.Equal(["image-1", "image-2"], DesktopViewModel.MessageImageIds(message));
    }

    [Fact]
    public void ProviderModelGroupsPreserveLabelsAvailabilityAndOrder()
    {
        using var viewModel = new DesktopViewModel();
        var openAi = new ProviderItem("openai", "OpenAI", true);
        var deepSeek = new ProviderItem("deepseek", "DeepSeek", false);
        var gpt = new ModelItem("gpt-5.6-sol", "openai", "OpenAI", "configured", true);
        var deepSeekFlash = new ModelItem("deepseek-v4-flash", "deepseek", "DeepSeek", "not_configured", false);
        var deepSeekPro = new ModelItem("deepseek-v4-pro", "deepseek", "DeepSeek", "not_configured", false);
        viewModel.Providers.Add(openAi);
        viewModel.Providers.Add(deepSeek);
        viewModel.Models.Add(gpt);
        viewModel.Models.Add(deepSeekFlash);
        viewModel.Models.Add(deepSeekPro);

        Assert.Equal([deepSeekFlash, deepSeekPro], viewModel.ModelsForProvider(deepSeek.Id));
        Assert.Equal("DeepSeek (needs key)", deepSeek.Display);
        Assert.Equal("deepseek-v4-flash", deepSeekFlash.Display);
        Assert.Equal([gpt], viewModel.ModelsForProvider(openAi.Id));
    }

    [Fact]
    public void ArchivedSessionItemsAreMarkedReadOnlyAndKeepActiveStateSeparate()
    {
        var active = new SessionItem("active", "Active", "2026-09-12T00:00:00.000Z", false);
        var archived = new SessionItem("archived", "Archived", "2026-09-12T00:00:00.000Z", false, IsArchived: true);

        Assert.False(active.IsArchived);
        Assert.True(archived.IsArchived);
        Assert.False(archived.IsTurnActive);
        Assert.Equal("Archived", archived.DisplayTitle);
    }

    [Fact]
    public void ToolMessagesShowAnOperationSummaryAndKeepDetailsForTheDialog()
    {
        var message = new MessageItem
        {
            Role = "tool",
            Text = "bash",
            ContentSequence = 1,
            Kind = "tool",
            ToolName = "bash",
            ToolState = "failed",
            ToolRequest = "{\"command\":\"echo hello\"}",
            ToolError = "invalid_arguments"
        };

        Assert.Equal("Run shell command", message.ToolSummaryText);
        Assert.Equal("Failed", message.ToolStateText);
        Assert.Equal("The operation arguments were invalid.", message.ToolErrorText);
        Assert.True(message.HasToolRequest);
        Assert.True(message.HasToolError);
    }

    [Fact]
    public void LongUserMessagesExposeAClampedPreviewWithoutChangingCanonicalText()
    {
        var text = string.Join("\n", Enumerable.Range(1, 7).Select(index => $"Line {index}: review the conversation layout and preserve the existing behavior."));
        var message = new MessageItem
        {
            Role = "user",
            Text = text,
            ContentSequence = 1
        };

        Assert.True(message.IsLongUserMessage);
        Assert.EndsWith("...", message.UserPreviewText);
        Assert.Equal(text, message.Text);
        Assert.Equal(5, message.UserPreviewText.Split('\n').Length);
    }

    [Fact]
    public void ShortUserMessagesKeepTheirFullPreview()
    {
        var message = new MessageItem
        {
            Role = "user",
            Text = "Short prompt",
            ContentSequence = 1
        };

        Assert.False(message.IsLongUserMessage);
        Assert.Equal(message.Text, message.UserPreviewText);
    }

    [Fact]
    public void ApprovalItemFormatsShellRequestsForReview()
    {
        var payload = Approval("""
        {
          "approvalId": "approval-1",
          "operation": "bash",
          "arguments": {
            "command": "find . -type f -name \"*.cs\" | head -200 && echo done",
            "timeout": 120000,
            "workdir": "src"
          }
        }
        """);

        var approval = ApprovalItem.FromSdk(payload)!;

        Assert.Equal("Run a shell command", approval.ActionText);
        Assert.Equal("Command", approval.DetailLabel);
        Assert.Equal("find . -type f -name \"*.cs\" | head -200 && echo done", approval.DetailText);
        Assert.Equal("src", approval.WorkingDirectoryText);
        Assert.DoesNotContain("\\u0022", approval.DetailText);
        Assert.Contains("&&", approval.Arguments);
        Assert.DoesNotContain("\\u0026", approval.Arguments);
    }

    [Fact]
    public void ToolDetailsKeepShellOperatorsReadable()
    {
        var snapshot = Snapshot("""
        {
          "conversationTurns": [
            {
              "turnId": "turn-1",
              "state": "completed",
              "toolUses": [
                {
                  "toolCallId": "tool-1",
                  "name": "bash",
                  "state": "succeeded",
                  "request": {"command": "echo one && echo two"},
                  "result": {"stdout": "one && two"}
                }
              ]
            }
          ]
        }
        """);

        var tool = Assert.Single(DesktopViewModel.ProjectSnapshot(snapshot).ToolActivityTurns.Single().Tools);

        Assert.Contains("&&", tool.Request);
        Assert.Contains("&&", tool.Result);
        Assert.DoesNotContain("\\u0026", tool.Request);
        Assert.DoesNotContain("\\u0026", tool.Result);
    }

    [Fact]
    public void ApprovalItemSummarizesFileTargetsAndKeepsRawRequestReadable()
    {
        var payload = Approval("""
        {
          "approvalId": "approval-2",
          "operation": "write",
          "arguments": {"path":"src/App.cs","content":"class App {}"}
        }
        """);

        var approval = ApprovalItem.FromSdk(payload)!;

        Assert.Equal("Write to a project file", approval.ActionText);
        Assert.Equal("Target", approval.DetailLabel);
        Assert.Equal("src/App.cs", approval.DetailText);
        Assert.Contains("\n", approval.Arguments);
    }

    [Fact]
    public void ApprovalItemSummarizesWebFetchByUrl()
    {
        var payload = Approval("""
        {
          "approvalId": "approval-web",
          "operation": "webfetch",
          "arguments": {
            "url": "https://example.com/reference",
            "format": "markdown"
          }
        }
        """);

        var approval = ApprovalItem.FromSdk(payload)!;

        Assert.Equal("Fetch web content", approval.ActionText);
        Assert.Equal("Web request", approval.OperationText);
        Assert.Equal("URL", approval.DetailLabel);
        Assert.Equal("https://example.com/reference", approval.DetailText);

        var message = new MessageItem
        {
            Role = "tool",
            Text = "webfetch",
            ContentSequence = 1,
            Kind = "tool",
            ToolName = "webfetch"
        };
        Assert.Equal("Fetch web content", message.ToolSummaryText);
    }

    [Fact]
    public void ProjectionRestoresPendingQuestionFromSnapshot()
    {
        var snapshot = Snapshot("""
        {
          "pendingQuestion": {
            "request_id": "que-1",
            "turn_id": "turn-1",
            "tool_call_id": "call-1",
            "questions": [{
              "header": "Mode",
              "question": "Which mode should I use?",
              "multiple": false,
              "custom": true,
              "options": [{"label":"Fast","description":"Minimize setup"}]
            }]
          },
          "conversationTurns": [{"turnId":"turn-1","state":"resolving_calls","messages":[],"toolUses":[]}]
        }
        """);

        var projection = DesktopViewModel.ProjectSnapshot(snapshot);

        Assert.Equal("que-1", projection.PendingQuestion?.RequestId);
        var prompt = Assert.Single(projection.PendingQuestion!.Questions);
        Assert.Equal("Which mode should I use?", prompt.Question);
        Assert.True(prompt.AllowCustom);
        Assert.Equal("Fast", Assert.Single(prompt.Options).Label);
    }

    [Fact]
    public void LiveQuestionEventsSetAndClearPendingQuestion()
    {
        using var viewModel = new DesktopViewModel();
        viewModel.ApplyEvent(Event("""
        {
          "event_type":"question.asked",
          "payload":{"request_id":"que-2","turn_id":"turn-2","tool_call_id":"call-2","questions":[{"header":"Scope","question":"Use project scope?","options":[{"label":"Yes","description":"Keep it local"}]}]}
        }
        """), true);

        Assert.Equal("que-2", viewModel.PendingQuestion?.RequestId);
        viewModel.ApplyEvent(Event("""
        {"event_type":"question.replied","payload":{"request_id":"que-2","turn_id":"turn-2","answers":[["Yes"]]}}
        """), true);
        Assert.Null(viewModel.PendingQuestion);
    }

    [Fact]
    public void ProjectionRestoresCurrentTodosFromTheLatestTodoWrite()
    {
        var snapshot = Snapshot("""
        {
          "conversationTurns": [{
            "turnId": "turn-1",
            "state": "resolving_calls",
            "todos": [
              {"content":"Implement tool","status":"completed","priority":"high","ordinal":0},
              {"content":"Run tests","status":"completed","priority":"medium","ordinal":1}
            ],
            "toolUses": [
              {"toolCallId":"todo-1","name":"todowrite","state":"succeeded","ordinal":1,"result":{"todos":[]}}
            ]
          }, {
            "turnId": "turn-2",
            "state": "resolving_calls",
            "todos": [
              {"content":"Implement tool","status":"completed","priority":"high","ordinal":0},
              {"content":"Run tests","status":"completed","priority":"medium","ordinal":1}
            ],
            "toolUses": [
              {"toolCallId":"todo-3","name":"todowrite","state":"succeeded","ordinal":1,"result":{"todos":[]}}
            ]
          }]
        }
        """);

        var todos = DesktopViewModel.ProjectSnapshot(snapshot).CurrentTodos;

        Assert.Collection(
            todos,
            item =>
            {
                Assert.Equal("Implement tool", item.Content);
                Assert.Equal("x", item.StatusMarker);
                Assert.Equal(0.62, item.Opacity);
            },
            item =>
            {
                Assert.Equal("Run tests", item.Content);
                Assert.Equal("Completed", item.StatusText);
            });
    }

    [Fact]
    public void LiveTodoUpdatedEventsReplaceCurrentTurnTodos()
    {
        using var viewModel = new DesktopViewModel();

        viewModel.ApplyEvent(Event("""
        {
          "event_type":"todo.updated",
          "payload":{"turn_id":"turn-0","todos":[
            {"content":"Previous turn","status":"completed","priority":"low"}
          ]}
        }
        """), true);
        Assert.Single(viewModel.CurrentTodos);

        viewModel.ApplyEvent(Event("""
        {
          "event_type":"turn.state",
          "payload":{"turn_id":"turn-1","state":"admitted"}
        }
        """), true);
        Assert.Empty(viewModel.CurrentTodos);

        viewModel.ApplyEvent(Event("""
        {
          "event_type":"todo.updated",
          "payload":{"turn_id":"turn-1","todos":[
            {"content":"Inspect project","status":"in_progress","priority":"high"}
          ]}
        }
        """), true);

        var todo = Assert.Single(viewModel.CurrentTodos);
        Assert.Equal("Inspect project", todo.Content);
        Assert.Equal(">", todo.StatusMarker);
        Assert.True(viewModel.HasCurrentTodos);

        viewModel.ApplyEvent(Event("""
        {
          "event_type":"todo.updated",
          "payload":{"turn_id":"turn-1","todos":[]}
        }
        """), true);

        Assert.Empty(viewModel.CurrentTodos);
        Assert.False(viewModel.HasCurrentTodos);
    }

    [Fact]
    public void SnapshotUsesPersistedTodosInsteadOfTodoToolResult()
    {
        var snapshot = Snapshot("""
        {
          "conversationTurns": [{
            "turnId":"turn-1",
            "state":"resolving_calls",
            "todos":[{"content":"Persisted progress","status":"in_progress","priority":"high","ordinal":0}],
            "toolUses":[{"name":"todowrite","state":"succeeded","result":{"todos":[{"content":"Stale result","status":"pending","priority":"low"}]}}]
          }]
        }
        """);

        var todo = Assert.Single(DesktopViewModel.ProjectSnapshot(snapshot).CurrentTodos);

        Assert.Equal("Persisted progress", todo.Content);
        Assert.Equal("In progress", todo.StatusText);
    }

    [Fact]
    public void ProjectionPreservesNormalizedMessages()
    {
        var snapshot = Snapshot("""
        {
          "messages": [
            {"role":"user","content":[{"type":"text","text":"first"}]},
            {"role":"assistant","content":[{"type":"text","text":"second"}]}
          ]
        }
        """);

        var projection = DesktopViewModel.ProjectSnapshot(snapshot);

        Assert.Collection(
            projection.Messages,
            message => Assert.Equal(("user", "first", 1L), (message.Role, message.Text, message.ContentSequence)),
            message => Assert.Equal(("assistant", "second", 2L), (message.Role, message.Text, message.ContentSequence)));
        Assert.Empty(projection.TurnChanges);
        Assert.Empty(projection.Activities);
        Assert.Null(projection.PendingApproval);
        Assert.Empty(projection.ActiveTurnId);
    }

    [Fact]
    public void ProjectionKeepsChangesWithEachTurnAndShowsOnlyTheLatestInReview()
    {
        var snapshot = Snapshot("""
        {
          "messages": [],
          "conversationTurns": [
            {
              "turnId":"turn-1","state":"completed","createdAt":"2026-09-30T10:00:00.000Z",
              "messages":[{"messageId":"a1","role":"assistant","message":{"role":"assistant","content":[{"type":"text","text":"Created files"}]}}],
              "changes":[
                {"path":"src/main.rs","status":"added","additions":2,"deletions":0,"binary":false},
                {"path":"README.md","status":"added","additions":1,"deletions":0,"binary":false}
              ]
            },
            {
              "turnId":"turn-2","state":"completed","createdAt":"2026-09-30T10:05:00.000Z",
              "messages":[{"messageId":"a2","role":"assistant","message":{"role":"assistant","content":[{"type":"text","text":"Updated docs"}]}}],
              "changes":[{"path":"README.md","status":"modified","additions":3,"deletions":1,"binary":false}]
            },
            {"turnId":"turn-3","state":"completed","createdAt":"2026-09-30T10:10:00.000Z"}
          ]
        }
        """);

        var projection = DesktopViewModel.ProjectSnapshot(snapshot);

        Assert.Collection(projection.Messages,
            first => Assert.Equal((2, 0), (first.AddedFileCount, first.EditedFileCount)),
            second => Assert.Equal((0, 1), (second.AddedFileCount, second.EditedFileCount)));
        Assert.Equal("turn-3", projection.TurnChangesTurnId);
        Assert.Empty(projection.TurnChanges);
    }

    [Fact]
    public void ReopenedSessionShowsLatestTurnChangesInReview()
    {
        using var viewModel = new DesktopViewModel();
        var projection = DesktopViewModel.ProjectSnapshot(Snapshot("""
        {
          "messages": [],
          "conversationTurns": [
            {"turnId":"turn-1","state":"completed","createdAt":"2026-09-30T10:00:00.000Z",
             "changes":[{"path":"src/main.rs","status":"modified","additions":3,"deletions":1,"binary":false}]}
          ]
        }
        """));

        viewModel.ApplySnapshot(projection);

        Assert.True(viewModel.HasTurnChanges);
        Assert.Equal("turn-1", viewModel.TurnChangesTurnId);
        Assert.Equal("1 file", viewModel.TurnChangeFileCountText);
        Assert.Equal(new TurnChangeItem("src/main.rs", "modified", 3, 1, false), Assert.Single(viewModel.TurnChanges));
    }

    [Fact]
    public void ProjectionOmitsAssistantMessagesWithoutVisibleText()
    {
        var snapshot = Snapshot("""
        {
          "messages": [
            {"role":"user","content":[{"type":"text","text":"inspect this"}]},
            {
              "role":"assistant",
              "content":[],
              "tool_calls":[{"call_id":"call-1","name":"read","arguments":{"path":"README.md"}}]
            },
            {"role":"assistant","content":[{"type":"text","text":"done"}]}
          ]
        }
        """);

        var projection = DesktopViewModel.ProjectSnapshot(snapshot);

        Assert.Collection(
            projection.Messages,
            message => Assert.Equal(("user", "inspect this", 1L), (message.Role, message.Text, message.ContentSequence)),
            message => Assert.Equal(("assistant", "done", 2L), (message.Role, message.Text, message.ContentSequence)));
    }

    [Fact]
    public void LegacyProjectionPreservesVisibleAssistantMessages()
    {
        var snapshot = Snapshot("""
        {
          "messages": [
            {"role":"user","content":[{"type":"text","text":"first question"}]},
            {"role":"assistant","content":[{"type":"text","text":"working"}]},
            {"role":"assistant","content":[{"type":"text","text":"first summary"}]},
            {"role":"user","content":[{"type":"text","text":"second question"}]},
            {"role":"assistant","content":[{"type":"text","text":"second summary"}]}
          ]
        }
        """);

        var projection = DesktopViewModel.ProjectSnapshot(snapshot);

        Assert.Collection(
            projection.Messages,
            message => Assert.Equal(("user", "first question", 1L), (message.Role, message.Text, message.ContentSequence)),
            message => Assert.Equal(("assistant", "working", 2L), (message.Role, message.Text, message.ContentSequence)),
            message => Assert.Equal(("assistant", "first summary", 3L), (message.Role, message.Text, message.ContentSequence)),
            message => Assert.Equal(("user", "second question", 4L), (message.Role, message.Text, message.ContentSequence)),
            message => Assert.Equal(("assistant", "second summary", 5L), (message.Role, message.Text, message.ContentSequence)));
    }

    [Fact]
    public void LiveProjectionOmitsAssistantMessagesWithoutVisibleText()
    {
        var viewModel = new DesktopViewModel();
        var toolCallMessage = Event("""
        {
          "event_type":"message.assistant",
          "payload":{
            "turn_id":"turn-1",
            "message":{
              "role":"assistant",
              "content":[],
              "tool_calls":[{"call_id":"call-1","name":"read","arguments":{"path":"README.md"}}]
            }
          }
        }
        """);

        viewModel.ApplyEvent(toolCallMessage, live: true);

        Assert.Empty(viewModel.Messages);
    }

    [Fact]
    public void EmptyFinalEventPreservesAlreadyStreamedAssistantText()
    {
        var viewModel = new DesktopViewModel();
        viewModel.ApplyEvent(Event("""
        {
          "event_type":"assistant.delta",
          "payload":{"turn_id":"turn-1","text":"visible response"}
        }
        """), live: true);
        var emptyFinalMessage = Event("""
        {
          "event_type":"message.assistant",
          "payload":{
            "message_id":"message-1",
            "turn_id":"turn-1",
            "message":{"role":"assistant","content":[]}
          }
        }
        """);

        viewModel.ApplyEvent(emptyFinalMessage, live: true);

        var message = Assert.Single(viewModel.Messages);
        Assert.Equal("message-1", message.MessageId);
        Assert.Equal("visible response", message.Text);
        Assert.False(message.Streaming);

        viewModel.ApplyEvent(TurnState("turn-1", "completed"), live: true);

        Assert.True(message.IsFinalAssistant);
        Assert.True(message.ShowCopy);
    }

    [Fact]
    public void LiveAssistantMessagesRemainAsTurnProcessUntilCompletion()
    {
        var viewModel = new DesktopViewModel();
        viewModel.ApplyEvent(UserMessage("user-1", "turn-1", "question"), live: true);
        viewModel.ApplyEvent(AssistantMessage("assistant-1", "turn-1", "working"), live: true);
        viewModel.ApplyEvent(AssistantMessage("assistant-2", "turn-1", "final summary"), live: true);

        viewModel.ApplyEvent(TurnState("turn-1", "completed"), live: true);

        Assert.Equal(3, viewModel.Messages.Count);
        Assert.True(viewModel.Messages[0].IsVisible);
        Assert.True(viewModel.Messages[2].IsFinalAssistant);
        Assert.True(viewModel.Messages[2].ShowCopy);
    }

    [Fact]
    public void RetainedAssistantMessageIdRemainsDeduplicated()
    {
        var viewModel = new DesktopViewModel();
        var intermediate = AssistantMessage("assistant-1", "turn-1", "working");
        viewModel.ApplyEvent(intermediate, live: true);
        viewModel.ApplyEvent(AssistantMessage("assistant-2", "turn-1", "final summary"), live: true);
        viewModel.ApplyEvent(intermediate, live: true);

        Assert.Collection(
            viewModel.Messages,
            message => Assert.Equal("assistant-1", message.MessageId),
            message => Assert.Equal("assistant-2", message.MessageId));
    }

    [Fact]
    public void NewAssistantStreamAddsTheNextProcessStageAndAppendsDeltas()
    {
        var viewModel = new DesktopViewModel();
        viewModel.ApplyEvent(AssistantMessage("assistant-1", "turn-1", "previous stage"), live: true);
        viewModel.ApplyEvent(AssistantDelta("turn-1", "final "), live: true);
        var streaming = viewModel.Messages.Last();
        viewModel.ApplyEvent(AssistantDelta("turn-1", "summary"), live: true);

        Assert.Collection(
            viewModel.Messages,
            message => Assert.Equal("previous stage", message.Text),
            message =>
            {
                Assert.Same(streaming, message);
                Assert.Equal("final summary", message.Text);
                Assert.True(message.Streaming);
                Assert.True(message.IsProcess);
            });
    }

    [Fact]
    public void FinalAssistantEventKeepsTheStreamingMessageInstance()
    {
        var viewModel = new DesktopViewModel();
        viewModel.ApplyEvent(AssistantDelta("turn-1", "final summary"), live: true);
        var streaming = Assert.Single(viewModel.Messages);

        viewModel.ApplyEvent(AssistantMessage("assistant-1", "turn-1", "final summary"), live: true);

        var completed = Assert.Single(viewModel.Messages);
        Assert.Same(streaming, completed);
        Assert.False(completed.Streaming);
        Assert.Equal("assistant-1", completed.MessageId);
        Assert.True(completed.CanBeFinalAssistant);
    }

    [Fact]
    public void SeparateTurnsKeepSeparateAssistantItems()
    {
        var viewModel = new DesktopViewModel();
        viewModel.ApplyEvent(UserMessage("user-1", "turn-1", "first"), live: true);
        viewModel.ApplyEvent(AssistantMessage("assistant-1", "turn-1", "first summary"), live: true);
        viewModel.ApplyEvent(UserMessage("user-2", "turn-2", "second"), live: true);
        viewModel.ApplyEvent(AssistantMessage("assistant-2", "turn-2", "second summary"), live: true);

        Assert.Collection(
            viewModel.Messages,
            message => Assert.Equal("first", message.Text),
            message => Assert.Equal("first summary", message.Text),
            message => Assert.Equal("second", message.Text),
            message => Assert.Equal("second summary", message.Text));
    }

    [Fact]
    public void DuplicateLiveMessageIdIsAppliedOnce()
    {
        var viewModel = new DesktopViewModel();
        var userMessage = Event("""
        {
          "event_type":"message.user",
          "payload":{
            "message_id":"message-1",
            "turn_id":"turn-1",
            "message":{"role":"user","content":[{"type":"text","text":"only once"}]}
          }
        }
        """);

        viewModel.ApplyEvent(userMessage, live: true);
        viewModel.ApplyEvent(userMessage, live: true);

        var message = Assert.Single(viewModel.Messages);
        Assert.Equal("message-1", message.MessageId);
        Assert.Equal("only once", message.Text);
    }

    [Fact]
    public void DistinctMessageIdsPreserveRepeatedText()
    {
        var viewModel = new DesktopViewModel();
        foreach (var messageId in new[] { "message-1", "message-2" })
        {
            viewModel.ApplyEvent(Event($$"""
            {
              "event_type":"message.user",
              "payload":{
                "message_id":"{{messageId}}",
                "turn_id":"turn-1",
                "message":{"role":"user","content":[{"type":"text","text":"same text"}]}
              }
            }
            """), live: true);
        }

        Assert.Equal(2, viewModel.Messages.Count);
    }

    [Fact]
    public void MessageProjectionCombinesAllTextParts()
    {
        var snapshot = Snapshot("""
        {
          "messages": [
            {
              "role":"assistant",
              "content":[
                {"type":"text","text":"first"},
                {"type":"text","text":"second"}
              ]
            }
          ]
        }
        """);

        var projection = DesktopViewModel.ProjectSnapshot(snapshot);

        Assert.Equal("first\nsecond", Assert.Single(projection.Messages).Text);
    }

    [Fact]
    public void NormalizedTurnSnapshotCollapsesProcessItemsWithoutDeletingThem()
    {
        var snapshot = Snapshot("""
        {
          "conversationTurns": [
            {
              "turnId":"turn-1",
              "state":"completed",
              "createdAt":"2026-08-22T01:00:00.000Z",
              "messages":[
                {"messageId":"user-1","role":"user","createdAt":"2026-08-22T01:00:01.000Z","message":{"role":"user","content":[{"type":"text","text":"inspect"}]}},
                {"messageId":"assistant-1","role":"assistant","createdAt":"2026-08-22T01:00:01.000Z","message":{"role":"assistant","content":[{"type":"text","text":"reading"}],"tool_calls":[{"call_id":"tool-1","name":"read","arguments":{"path":"README.md"}}]}},
                {"messageId":"assistant-2","role":"assistant","createdAt":"2026-08-22T01:00:01.000Z","message":{"role":"assistant","content":[{"type":"text","text":"done"}]}}
              ],
              "toolUses":[
                {"toolCallId":"tool-1","name":"read","state":"succeeded","createdAt":"2026-08-22T01:00:01.000Z","request":{"path":"README.md"},"result":{"content":"hello"}}
              ]
            }
          ]
        }
        """);

        var projection = DesktopViewModel.ProjectSnapshot(snapshot);

        Assert.Collection(projection.Messages,
            message =>
            {
                Assert.True(message.IsUser);
                Assert.True(message.IsVisible);
            },
            message =>
            {
                Assert.Equal("reading", message.Text);
                Assert.True(message.IsAssistant);
                Assert.True(message.IsIntermediateAssistant);
                Assert.False(message.IsFinalAssistant);
            },
            message =>
            {
                Assert.Equal("done", message.Text);
                Assert.True(message.IsFinalAssistant);
                Assert.False(message.IsIntermediateAssistant);
            },
            message => Assert.True(message.IsTool));
        var activityTurn = Assert.Single(projection.ToolActivityTurns);
        var tool = Assert.Single(activityTurn.Tools);
        Assert.Equal("tool-1", tool.ToolCallId);
        Assert.True(tool.IsSucceeded);
    }

    [Fact]
    public void AssistantTextWithToolCallsRemainsProcessInsteadOfBecomingFinal()
    {
        var snapshot = Snapshot("""
        {
          "conversationTurns": [
            {
              "turnId":"turn-1",
              "state":"completed",
              "messages":[
                {
                  "messageId":"assistant-1",
                  "role":"assistant",
                  "createdAt":"2026-08-22T01:00:01.000Z",
                  "message":{
                    "role":"assistant",
                    "content":[{"type":"text","text":"I will inspect it."}],
                    "tool_calls":[{"call_id":"tool-1","name":"read","arguments":{"path":"README.md"}}]
                  }
                },
                {
                  "messageId":"assistant-2",
                  "role":"assistant",
                  "createdAt":"2026-08-22T01:00:03.000Z",
                  "message":{"role":"assistant","content":[{"type":"text","text":"Inspection complete."}]}
                }
              ],
              "toolUses":[
                {"toolCallId":"tool-1","name":"read","state":"succeeded","createdAt":"2026-08-22T01:00:02.000Z"}
              ]
            }
          ]
        }
        """);

        var projection = DesktopViewModel.ProjectSnapshot(snapshot);

        Assert.Collection(projection.Messages,
            message =>
            {
                Assert.Equal("I will inspect it.", message.Text);
                Assert.True(message.IsAssistant);
                Assert.False(message.IsFinalAssistant);
            },
            message =>
            {
                Assert.Equal("Inspection complete.", message.Text);
                Assert.True(message.IsFinalAssistant);
            },
            message => Assert.True(message.IsTool));
        Assert.Single(projection.ToolActivityTurns.Single().Tools);
    }

    [Fact]
    public void TerminalTurnWithoutFinalAssistantKeepsProcessVisible()
    {
        var viewModel = new DesktopViewModel();
        viewModel.ApplyEvent(AssistantWithToolCall("assistant-1", "turn-1", "working"), live: true);
        viewModel.ApplyEvent(ToolEvent("tool.requested", "turn-1", "tool-1", "read", "requested"), live: true);

        viewModel.ApplyEvent(TurnState("turn-1", "failed"), live: true);

        Assert.All(viewModel.Messages, message => Assert.True(message.IsVisible));
        Assert.All(viewModel.Messages, message => Assert.False(message.IsFinalAssistant));
    }

    [Fact]
    public void ActiveTurnKeepsTimelineExpandedWithoutFinalControls()
    {
        var viewModel = new DesktopViewModel();
        viewModel.ApplyEvent(AssistantMessage("assistant-1", "turn-1", "working"), live: true);
        viewModel.ApplyEvent(ToolEvent("tool.requested", "turn-1", "tool-1", "read", "requested"), live: true);

        viewModel.ApplyEvent(TurnState("turn-1", "resolving_calls"), live: true);

        Assert.Single(viewModel.ToolActivity.Turns);
        Assert.True(viewModel.ToolActivity.Turns.Single().IsActive);
        Assert.Single(viewModel.Messages, message => message.IsTool);
    }

    [Fact]
    public void ToolActivityKeepsLiveOutputWithTheOwningTurn()
    {
        var viewModel = new DesktopViewModel();
        viewModel.ApplyEvent(TurnState("turn-1", "resolving_calls"), live: true);
        viewModel.ApplyEvent(ToolEvent("tool.requested", "turn-1", "tool-1", "bash", "requested"), live: true);
        viewModel.ApplyEvent(Event("""
        {"event_type":"tool.output","payload":{"turn_id":"turn-1","tool_call_id":"tool-1","chunk_base64":"aGVsbG8="}}
        """), live: true);

        var turn = Assert.Single(viewModel.ToolActivity.Turns);
        var tool = Assert.Single(turn.Tools);
        Assert.Equal("hello", tool.Output);
        Assert.Same(tool, viewModel.ToolActivity.SelectedTool);
        Assert.Single(viewModel.Messages, message => message.IsTool);
    }

    [Fact]
    public void ToolActivityProjectionUsesCompactStatesAndUserPreview()
    {
        var snapshot = Snapshot("""
        {
          "conversationTurns":[{
            "turnId":"turn-1","state":"resolving_calls",
            "messages":[{"role":"user","message":{"content":[{"type":"text","text":"This is a deliberately long prompt which should be bounded when it appears as a turn preview in Tool activity."}]}}],
            "toolUses":[
              {"toolCallId":"tool-1","name":"read","state":"succeeded"},
              {"toolCallId":"tool-2","name":"bash","state":"executing"},
              {"toolCallId":"tool-3","name":"read","state":"failed","errorCode":"scope_denied"}
            ]
          }]
        }
        """);

        var turn = Assert.Single(DesktopViewModel.ProjectSnapshot(snapshot).ToolActivityTurns);

        Assert.True(turn.IsActive);
        Assert.EndsWith("...", turn.Preview);
        Assert.True(turn.Tools[0].IsSucceeded);
        Assert.True(turn.Tools[1].IsActive);
        Assert.True(turn.Tools[2].IsFailed);
        Assert.Equal("Read file", turn.Tools[2].DisplayName);
    }

    [Fact]
    public void ApplyingProjectionReplacesTheMessageSource()
    {
        var viewModel = new DesktopViewModel();
        var original = viewModel.Messages;
        var sourceChanges = 0;
        viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(DesktopViewModel.Messages)) sourceChanges++;
        };
        var projection = new SessionSnapshotProjection(
            [new() { Role = "assistant", Text = "new session", ContentSequence = 1 }],
            [],
            [],
            string.Empty,
            [],
            [],
            null,
            null,
            string.Empty);

        viewModel.ApplySnapshot(projection);

        Assert.NotSame(original, viewModel.Messages);
        Assert.Equal("new session", Assert.Single(viewModel.Messages).Text);
        Assert.Equal(1, sourceChanges);
    }

    [Fact]
    public void ClearingSessionDropsPendingQuestionTodosAndReviewState()
    {
        using var viewModel = new DesktopViewModel();
        viewModel.ApplyEvent(Event("""
        {
          "event_type":"question.asked",
          "payload":{"request_id":"que-1","turn_id":"turn-1","tool_call_id":"call-1","questions":[{"header":"Scope","question":"Use project scope?","options":[{"label":"Yes","description":"Keep it local"}]}]}
        }
        """), true);
        viewModel.ApplyEvent(Event("""
        {"event_type":"todo.updated","payload":{"turn_id":"turn-1","todos":[{"content":"Write tests","status":"in_progress","priority":"high"}]}}
        """), true);
        Assert.True(viewModel.IsReviewQuestion);
        Assert.Single(viewModel.CurrentTodos);
        var changed = new List<string?>();
        viewModel.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        viewModel.ClearSessionForTests();

        Assert.Null(viewModel.PendingQuestion);
        Assert.Empty(viewModel.CurrentTodos);
        Assert.True(viewModel.IsReviewIdle);
        Assert.Contains(nameof(DesktopViewModel.HasPendingQuestion), changed);
        Assert.Contains(nameof(DesktopViewModel.HasCurrentTodos), changed);
        Assert.Contains(nameof(DesktopViewModel.HasTurnChanges), changed);
        Assert.Contains(nameof(DesktopViewModel.TurnChangeFileCountText), changed);
        Assert.Contains(nameof(DesktopViewModel.IsReviewIdle), changed);
    }

    [Fact]
    public void TurnStartAndEndRefreshImageAttachmentAvailability()
    {
        using var viewModel = new DesktopViewModel();
        var changed = new List<string?>();
        viewModel.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        viewModel.ApplyEvent(TurnState("turn-1", "calling_model"), live: true);
        Assert.Contains(nameof(DesktopViewModel.CanAttachImages), changed);

        changed.Clear();
        viewModel.ApplyEvent(TurnState("turn-1", "completed"), live: true);
        Assert.Contains(nameof(DesktopViewModel.CanAttachImages), changed);
    }

    private static AgentEvent UserMessage(string messageId, string turnId, string text) =>
        MessageEvent("message.user", "user", messageId, turnId, text);

    private static AgentEvent AssistantMessage(string messageId, string turnId, string text) =>
        MessageEvent("message.assistant", "assistant", messageId, turnId, text);

    private static AgentEvent AssistantWithToolCall(string messageId, string turnId, string text) =>
        Event($$$"""
        {
          "event_type":"message.assistant",
          "payload":{
            "message_id":"{{{messageId}}}",
            "turn_id":"{{{turnId}}}",
            "message":{
              "role":"assistant",
              "content":[{"type":"text","text":"{{{text}}}"}],
              "tool_calls":[{"call_id":"tool-1","name":"read","arguments":{"path":"README.md"}}]
            }
          }
        }
        """);

    private static AgentEvent MessageEvent(string eventType, string role, string messageId, string turnId, string text) =>
        Event($$"""
        {
          "event_type":"{{eventType}}",
          "payload":{
            "message_id":"{{messageId}}",
            "turn_id":"{{turnId}}",
            "message":{"role":"{{role}}","content":[{"type":"text","text":"{{text}}"}]}
          }
        }
        """);

    private static AgentEvent AssistantDelta(string turnId, string text) =>
        Event($$"""
        {
          "event_type":"assistant.delta",
          "payload":{"turn_id":"{{turnId}}","text":"{{text}}"}
        }
        """);

    private static AgentEvent TurnState(string turnId, string state) =>
        Event($$"""
        {
          "event_type":"turn.state",
          "payload":{"turn_id":"{{turnId}}","state":"{{state}}"}
        }
        """);

    private static AgentEvent ToolEvent(string eventType, string turnId, string toolCallId, string name, string state) =>
        Event($$"""
        {
          "event_type":"{{eventType}}",
          "payload":{
            "turn_id":"{{turnId}}",
            "tool_call_id":"{{toolCallId}}",
            "name":"{{name}}",
            "state":"{{state}}",
            "arguments":{"path":"README.md"}
          }
        }
        """);

    private static SessionSnapshot Snapshot(string json)
    {
        var snapshot = Deserialize<SessionSnapshot>(json);
        var turns = (snapshot.ConversationTurns ?? [])
            .Select(turn => turn with
            {
                Messages = (turn.Messages ?? [])
                    .Select(message => message with
                    {
                        Message = NormalizeMessage(message.Message)
                    })
                    .ToArray(),
                ToolUses = turn.ToolUses ?? [],
                Todos = turn.Todos ?? []
            })
            .ToArray();

        return snapshot with
        {
            Messages = (snapshot.Messages ?? []).Select(NormalizeMessage).ToArray(),
            ConversationTurns = turns,
            Images = snapshot.Images ?? []
        };
    }

    private static AgentMessage Message(string json) => NormalizeMessage(Deserialize<AgentMessage>(json));

    private static ApprovalRecord Approval(string json) => Deserialize<ApprovalRecord>(json);

    private static AgentEvent Event(string json)
    {
        var value = Deserialize<AgentEvent>(json);
        return value with
        {
            SessionId = value.SessionId ?? string.Empty,
            OccurredAt = value.OccurredAt ?? "2026-09-13T00:00:00.000Z",
            Payload = value.Payload ?? new AgentEventPayload()
        };
    }

    private static AgentMessage NormalizeMessage(AgentMessage message) =>
        message with
        {
            Role = message.Role ?? string.Empty,
            Content = message.Content ?? [],
            ToolCalls = message.ToolCalls ?? []
        };

    private static T Deserialize<T>(string json) =>
        JsonSerializer.Deserialize<T>(json, JsonOptions)
        ?? throw new InvalidOperationException($"Could not deserialize {typeof(T).Name} fixture.");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };
}
