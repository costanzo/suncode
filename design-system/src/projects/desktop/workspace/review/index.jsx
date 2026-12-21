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
        "The idle card centers a 22px activity icon and a short instruction.",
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
        "The idle card appears below the context row.",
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
        "Watch the process card while the agent inspects the project.",
        "Use TODO to track work before any file mutation occurs.",
        "Open the live changes summary when the first modification arrives.",
      ],
      style: [
        "The process and TODO cards use 11px internal padding, 7px gaps, and 6px corners.",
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
        "Expand CHANGES to inspect the files modified by the current turn.",
        "Select a file to open that turn’s diff at the selected path.",
      ],
      style: [
        "Running uses the accent status point and a 1.4s pulse animation.",
        "TODO rows are 16px tall with a 13px marker column and 6px content gap.",
        "The live changes summary uses a 40px minimum row with compact monospace counts.",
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
        "Read the operation scope before selecting Allow once, Deny, or Allow for session.",
        "Allow once covers this command. Allow for session enables Full Control for the session.",
        "Deny stops the pending continuation without running the operation.",
      ],
      style: [
        "An active turn keeps the running heading. A pending request without an active turn shows Awaiting input.",
        "The approval card uses 11px padding, 9px gaps, and a warning-tinted surface.",
        "Primary and danger actions are full-width or grouped with equal 30px control height.",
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
        "An amber banner sits above the review queue and changes.",
        "The Turn off button remains available while Full Control is enabled.",
      ],
      logic: [
        "Allow for session enables Full Control for this session only.",
        "Browser and computer input still have their own approval checks.",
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
        "Awaiting input uses a green status point when there is no active turn.",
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
  failed: {
    tabs: {
      actions: [
        "Activate the failure summary to open its provider call and focus the error details.",
        "Send a new message from the composer to continue after correcting the issue.",
        "Open a file in CHANGES to review edits made before the failure.",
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
      description: "No turn is active and the agent is ready for a new instruction.",
      side: "right",
      content: <ReviewExample state="idle" changes={[]} todos={[]} />,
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
    {
      id: "approval",
      title: "Waiting for approval",
      description: "A sensitive operation is paused for an explicit decision.",
      side: "left",
      content: <ReviewExample state="approval" />,
    },
    {
      id: "fullControl",
      title: "Full Control enabled",
      description: "The session can authorize further operations until Full Control is turned off.",
      side: "left",
      content: <ReviewExample state="running" fullControl />,
    },
    {
      id: "question",
      title: "Waiting for answer",
      description: "The agent needs a choice or custom input to continue.",
      side: "right",
      content: <ReviewExample state="question" pendingWithoutTurn />,
    },
    {
      id: "failed",
      title: "Turn failed",
      description: "The current turn stopped before completion.",
      side: "left",
      content: <ReviewExample state="failed" />,
    },
  ];
  return (
    <>
      <PageHeader
        title="Review"
        description="Agent progress, token usage, approval decisions, questions, turn changes, failures and TODOs."
      />
      <Section
        id="todo-lifecycle"
        title="TODO lifecycle"
        description="Keep the latest list after a turn ends. Starting the next turn clears it until that turn writes its own list."
      >
        <TodoLifecycleSpecimen />
      </Section>
      <Section
        id="failure-navigation"
        title="Failure details"
        description="Activate the error summary to open the failed call. Use the controls to review loading and unavailable details."
      >
        <FailureNavigationSpecimen />
      </Section>
      <Section
        id="question-window"
        title="Question window"
        description="Expand the question card to answer in a resizable window. Close and reopen it to check draft retention. The controls below simulate the request and its result."
      >
        <QuestionWindowSpecimen />
      </Section>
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
    </>
  );
}
