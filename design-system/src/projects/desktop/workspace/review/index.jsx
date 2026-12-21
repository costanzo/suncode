import { useState } from "react";
import { PageHeader, Section } from "../../../../shared/PagePrimitives.jsx";
import { WorkspaceGuideState } from "../WorkspaceGuide.jsx";
import { ReviewExample } from "./ReviewExample.jsx";
import { FailureNavigationSpecimen } from "./FailureNavigationSpecimen.jsx";
import { QuestionWindowSpecimen } from "./QuestionWindowSpecimen.jsx";
import { TodoLifecycleSpecimen } from "./TodoLifecycleSpecimen.jsx";

const reviewGuides = {
  noSession: {
    tabs: {
      actions: [
        "Select a session from the Sessions sidebar to inspect agent activity.",
        "Create a session when the project does not have one yet.",
        "Context window usage appears after a session is selected.",
      ],
      style: [
        "The right sidebar keeps its heading and idle guidance visible without a context card.",
        "No unavailable token values are shown before a session provides a model context.",
        "The state follows the same compact review-column spacing as the session states.",
      ],
      logic: [
        "No primary session is selected in the project.",
        "Session-scoped context usage is intentionally hidden until selection exists.",
        "Selecting a session restores the context row. It shows Unavailable until usage is known.",
      ],
    },
  },
  idle: {
    tabs: {
      actions: [
        "Start a turn from Conversation when the session is ready.",
        "Expand Context window to see input, output and cached tokens.",
        "Inspect any retained changes and TODO items from the last turn.",
      ],
      style: [
        "The heading uses a 14px title and a muted 7px status point.",
        "Latest turn replaces the idle hint when changes or TODO items remain.",
        "The review column is 312px wide with 14px top and 12px side padding.",
      ],
      logic: [
        "No turn is active and no approval or question is waiting.",
        "The agent can accept a new turn without requiring recovery.",
        "Changes and TODOs remain visible whenever the latest turn has them.",
      ],
    },
  },
  newSession: {
    tabs: {
      actions: [
        "Expand Context window to check which token counts are available.",
        "Send the first message from Conversation.",
      ],
      style: [
        "An empty bar and dashes mark unavailable usage.",
        "A short instruction appears above the context row.",
      ],
      logic: [
        "The session has no previous turn, changes or TODOs.",
        "The percentage uses input tokens divided by the model context limit. Output and cache counts are listed separately.",
      ],
    },
  },
  runningNoChanges: {
    tabs: {
      actions: [
        "Check the latest activity, model and turn identifier.",
        "Use TODO to track work before any file mutation occurs.",
        "Open the live changes summary when the first modification arrives.",
      ],
      style: [
        "Activity appears first. Context usage follows the TODO list.",
        "The active status point uses an accent color with a 3px aura and 1.4s pulse.",
        "The context bar turns amber at 75% and red at 90%.",
      ],
      logic: [
        "A turn is running but has not produced file changes yet.",
        "Only a nonempty TODO list appears. Starting a new turn clears the previous list.",
        "The state can transition to running-with-changes or a terminal outcome.",
      ],
    },
  },
  running: {
    tabs: {
      actions: [
        "Track the active process, model, latest activity, and current TODO items.",
        "Expand Changes to inspect the files modified by the current turn.",
        "Select a file to open that turn’s diff at the selected path.",
      ],
      style: [
        "Running uses the accent status point and a 1.4s pulse animation.",
        "TODO rows use 12px text with a 16px marker column. The current item is bold.",
        "File rows show the shortest distinct path with a parent folder. Hover to see the full path.",
      ],
      logic: [
        "The agent owns an active turn and is still producing work.",
        "Changes come from the turn’s retained edits, independently of the current Git working tree.",
        "When the turn ends, the LIVE marker disappears and the files remain selectable.",
      ],
    },
  },
  compacting: {
    tabs: {
      actions: [
        "Keep the session open while earlier context is summarized.",
        "Wait for compaction to finish before expecting the next model response.",
        "Continue in Conversation when the active turn resumes automatically.",
      ],
      style: [
        "A green status point pulses beside Compacting context.",
        "The process card and LIVE marker disappear while compacting.",
        "Existing changes and TODOs remain visible.",
      ],
      logic: [
        "The current turn remains active while earlier messages are reduced to fit the model context budget.",
        "Compaction does not request approval and does not represent file activity.",
        "After the compact summary is prepared, orchestration resumes with the next model call.",
      ],
    },
  },
  approval: {
    tabs: {
      actions: [
        "Check the command and working directory. Choose Allow once for this command only.",
        "Read the scope before choosing Enable Full Control for session.",
        "Deny stops this turn without running the command. View denied tool opens its Tool activity record.",
      ],
      style: [
        "Awaiting approval and the command come before turn metadata and context usage.",
        "The two single-command actions share a row. The session grant has its own explanation and button.",
        "Commands and actions use 12px text.",
      ],
      logic: [
        "The turn is suspended before an authority-requiring operation executes.",
        "Full Control can authorize later file writes, shell commands and network operations in this session.",
        "The agent resumes only after an explicit decision is recorded.",
      ],
    },
  },
  fullControl: {
    tabs: {
      actions: ["Choose Turn off to restore individual approval checks for future operations."],
      style: [
        "An amber banner sits above turn activity and changes.",
        "The Turn off button remains available while Full Control is enabled.",
      ],
      logic: [
        "The grant persists for this session until you turn it off in Review.",
        "Browser access and computer input still require approval.",
      ],
    },
  },
  question: {
    tabs: {
      actions: [
        "Expand the question card to answer the whole request in a resizable window.",
        "Enter additional context when the provided options are insufficient.",
        "Submit the answer to resume the suspended turn or skip the question.",
      ],
      style: [
        "Awaiting answer and the answered count appear before the question list.",
        "The question window starts at 840 × 640px and fits within the available viewport.",
        "The header and actions stay visible while the question list scrolls independently.",
      ],
      logic: [
        "Answer at least one question to enable Submit answers. Skip remains available without an answer.",
        "Both surfaces share option selections and custom text. Closing or pressing Escape retains the draft.",
        "Submitting or skipping resolves the question and resumes turn orchestration.",
      ],
    },
  },
  toolFailure: {
    tabs: {
      actions: ["Choose View failed tool to inspect the file path and the error."],
      style: ["The error and its action appear above any edits or TODO items."],
      logic: ["Tool activity opens on the failed call in this turn."],
    },
  },
  networkFailure: {
    tabs: {
      actions: ["Restore connectivity, then send your message again from Conversation."],
      style: ["Connection guidance appears directly in the error card."],
      logic: ["The network was unavailable before a provider request could be recorded."],
    },
  },
  denied: {
    tabs: {
      actions: ["Open View denied tool to check the command that was blocked."],
      style: ["A neutral message records the decision and confirms the command did not run."],
      logic: ["Deny stops the turn. The tool record remains available for inspection."],
    },
  },
  cancelled: {
    tabs: {
      actions: ["Review any earlier edits or send another message to continue."],
      style: ["A neutral status and short guidance distinguish a manual stop from a failure."],
      logic: ["Stopping a turn preserves its existing edits and latest TODO list."],
    },
  },
  failed: {
    tabs: {
      actions: [
        "Activate the failure summary to open its provider call and focus the error details.",
        "Send a new message from the composer to continue after correcting the issue.",
        "Open a file in Changes to review edits made before the failure.",
      ],
      style: [
        "Failure uses the danger token with a static status point and danger-tinted surface.",
        "The failure card uses 11px padding, 9px gaps, and a 1px danger border.",
        "The summary shows a provider and model when available, up to three lines of error text and a link to the request.",
      ],
      logic: [
        "The turn ended before completion and no further tool calls will run.",
        "A failure is terminal for this turn but does not delete the session.",
        "Request details may be unavailable when no provider call matches the failure.",
      ],
    },
  },
};

export function WorkspaceReviewPage() {
  const [openGuide, setOpenGuide] = useState(null);
  const states = [
    {
      id: "approval",
      title: "Waiting for approval",
      description: "Review the command, choose an approval scope or deny the request.",
      side: "right",
      content: <ReviewExample state="approval" />,
    },
    {
      id: "question",
      title: "Waiting for answer",
      description: "Choose an answer or write your own before resuming the turn.",
      side: "left",
      content: <ReviewExample state="question" pendingWithoutTurn />,
    },
    {
      id: "fullControl",
      title: "Full Control enabled",
      description: "Turn off the grant to restore approval checks for future operations.",
      side: "right",
      content: <ReviewExample state="running" fullControl />,
    },
    {
      id: "failed",
      title: "Provider request failed",
      description: "Open the failed provider request to inspect the connection error.",
      side: "left",
      content: <ReviewExample state="failed" />,
    },
    {
      id: "toolFailure",
      title: "Tool execution failed",
      description: "Inspect the failed file read in Tool activity.",
      side: "right",
      content: <ReviewExample state="failed" failureKind="tool" changes={[]} todos={[]} />,
    },
    {
      id: "networkFailure",
      title: "Network unavailable",
      description: "The connection failed before the provider received the request.",
      side: "left",
      content: <ReviewExample state="failed" failureKind="network" changes={[]} todos={[]} />,
    },
    {
      id: "denied",
      title: "Approval denied",
      description: "The user declined the command before it started.",
      side: "right",
      content: (
        <ReviewExample state="failed" failureCode="authorization_denied" changes={[]} todos={[]} />
      ),
    },
    {
      id: "cancelled",
      title: "Stopped by user",
      description: "The user stopped an active turn after it changed files.",
      side: "left",
      content: <ReviewExample state="cancelled" />,
    },
    {
      id: "noSession",
      title: "No session selected",
      description: "The project is open, but no session is selected for inspection.",
      side: "right",
      content: <ReviewExample state="no-session" />,
    },
    {
      id: "newSession",
      title: "New session",
      description: "No usage or turn data has arrived.",
      side: "left",
      content: <ReviewExample state="idle" hasHistory={false} />,
    },
    {
      id: "idle",
      title: "Idle",
      description: "The latest turn’s edits remain available while the agent is idle.",
      side: "right",
      content: <ReviewExample state="idle" todos={[]} initialChangesOpen />,
    },
    {
      id: "runningNoChanges",
      title: "Running · no changes",
      description: "The agent is working but has not changed a file yet.",
      side: "left",
      content: (
        <ReviewExample
          state="running-no-changes"
          usage={{ input: 825_754, output: 1_284, cached: 12_160 }}
        />
      ),
    },
    {
      id: "running",
      title: "Running",
      description: "The active turn has process activity and file changes.",
      side: "right",
      content: <ReviewExample state="running" />,
    },
    {
      id: "compacting",
      title: "Compacting context",
      description: "Earlier conversation context is being summarized before the next model call.",
      side: "left",
      content: (
        <ReviewExample
          state="compacting"
          usage={{ input: 980_582, output: 1_284, cached: 12_160 }}
        />
      ),
    },
  ];
  return (
    <>
      <PageHeader
        title="Review"
        description="Respond to pending requests, inspect failures and follow the latest turn."
      />
      <Section id="review-panel" title="Agent sidebar">
        <div className="workspace-state-grid">
          {states.map((state) => (
            <WorkspaceGuideState
              key={state.id}
              title={state.title}
              description={state.description}
              guide={reviewGuides[state.id]}
              side={state.side}
              open={openGuide === state.id}
              onToggle={() => setOpenGuide(openGuide === state.id ? null : state.id)}
              onClose={() => setOpenGuide(null)}
            >
              {state.content}
            </WorkspaceGuideState>
          ))}
        </div>
      </Section>
      <Section
        id="question-window"
        title="Question window"
        description="Expand the card, type an answer, then close and reopen the window to check that your draft is still there."
      >
        <QuestionWindowSpecimen />
      </Section>
      <Section
        id="failure-navigation"
        title="Failure details"
        description="Open the failed call. Use the controls to review loading and unavailable details."
      >
        <FailureNavigationSpecimen />
      </Section>
      <Section
        id="todo-lifecycle"
        title="TODO lifecycle"
        description="Keep the latest list after a turn ends. Starting the next turn clears it until that turn writes its own list."
      >
        <TodoLifecycleSpecimen />
      </Section>
    </>
  );
}
