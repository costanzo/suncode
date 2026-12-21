import { useRef, useState } from "react";
import { PageHeader, Section } from "../../../../shared/PagePrimitives.jsx";
import { TurnDiffPanel } from "../panels/source-control/index.js";
import { WorkspaceGuideState } from "../WorkspaceGuide.jsx";
import { longQueuedMessageText } from "../data/conversation.js";
import { ConversationPanel, sampleConversationAttachments } from "../panels/conversation/index.js";

// The rendered reply and its clipboard source describe the same turn as the Changes action.
const heading = "Workspace routes";
const summary = "I removed the shared drawer and gave each panel its own route.";
const routes = [
  ["source-control", "shows changed files and their diffs."],
  ["provider-trace", "shows model requests and responses."],
];
const completedExample = {
  prompt: "Split source control and provider trace into separate pages.",
  response: [
    `## ${heading}`,
    summary,
    routes.map(([route, detail]) => `- \`${route}\` ${detail}`).join("\n"),
  ].join("\n\n"),
  responseContent: (
    <>
      <h2>{heading}</h2>
      <p>{summary}</p>
      <ul>
        {routes.map(([route, detail]) => (
          <li key={route}>
            <code>{route}</code> {detail}
          </li>
        ))}
      </ul>
    </>
  ),
};

const conversationGuides = {
  noSession: {
    tabs: {
      actions: [
        "Choose a session from Sessions or create one with the plus action.",
        "Once selected, the composer becomes available for a new turn.",
        "Use this state to understand why no messages are shown yet.",
      ],
      style: [
        "The empty surface centers a 24px panel icon above an 18px semibold heading.",
        "Supporting text uses 10px muted type and a 1.5 line-height.",
        "The group uses 7px gaps and a 24px inset.",
      ],
      logic: [
        "No session is selected, so there is no conversation history to render.",
        "The composer and Review context remain unavailable until a session exists.",
        "Selecting a session transitions to its current message state.",
      ],
    },
  },
  newSession: {
    tabs: {
      actions: [
        "Type an instruction in the composer to begin the first turn.",
        "Attach images before sending when visual context is needed.",
        "Use model and reasoning controls before submitting the turn.",
      ],
      style: [
        "The conversation history stays blank until the first message is submitted.",
        "The composer is anchored at the bottom with a 16px radius and 1px strong border.",
        "Composer controls use 24px send and attachment buttons for compact reachability.",
      ],
      logic: [
        "A session exists but has no messages yet.",
        "After a new session is created, keyboard focus moves to the available composer so the first instruction can be typed immediately.",
        "The first submitted message creates the initial user turn.",
        "Attachments are held in the composer until the message is sent.",
      ],
    },
  },
  archived: {
    tabs: {
      actions: [
        "Read messages and copy a response.",
        "Restore the session from Archived sessions before continuing the conversation.",
      ],
      style: ["The history fills the available height. The composer and queue are hidden."],
      logic: [
        "Archiving clears the draft and keeps submitted messages.",
        "This example has no file changes, so the final response shows only its copy action and time.",
      ],
    },
  },
  modelUnavailable: {
    tabs: {
      actions: [
        "Review the conversation history while the selected model remains unavailable.",
        "Choose Configure API key to open this provider in Settings or Switch model to continue with another provider.",
        "Choose OpenAI and gpt-5.6-sol to enable input, or choose DeepSeek and deepseek-v4-pro to try a text-only model.",
      ],
      style: [
        "The composer stays visible but uses a quiet warning strip to explain why sending is disabled.",
        "The textarea and send action use the disabled treatment without hiding the model selector.",
        "The warning sits above the disabled text field.",
      ],
      logic: [
        "The selected model does not have a stored provider API key.",
        "Existing messages remain readable, but new submissions are blocked until a configured model is selected.",
        "Model selection remains available so the user can switch models without leaving the conversation.",
      ],
    },
  },
  waiting: {
    tabs: {
      actions: [
        "Read user and assistant messages in chronological order.",
        "Copy the response to keep the Markdown heading, list and inline code.",
        "Use the latest duration label to distinguish an active turn from a completed turn.",
        "Select Changes to inspect the files recorded for that turn.",
      ],
      style: [
        "Assistant Markdown uses 14px type with a 1.6 line-height for comfortable reading.",
        "User rows use a right-aligned message surface while assistant rows stay quiet and readable.",
        "The active tool row carries a muted Working for duration label, while completed assistant output shows Worked for.",
        "Completed assistant output places the completion time immediately beside the copy action.",
        "Historical tool calls stay in Tool activity instead of the conversation timeline.",
      ],
      logic: [
        "The session has content and is waiting for the next user submission.",
        "The conversation keeps submitted user messages and assistant responses in chronological order without per-turn divider metadata.",
        "The final response links to the historical turn diff independently of Git. A turn without file changes omits the summary.",
        "The completion time is presented as a quiet local-time marker with an accessible exact timestamp tooltip.",
      ],
    },
  },
  intermediateAssistant: {
    tabs: {
      actions: [
        "Compare the quieter intermediate assistant update with the final response below it.",
        "Use the intermediate update as progress context rather than the turn's conclusion.",
        "Continue to the final assistant message for the completed summary and actions.",
      ],
      style: [
        "Intermediate assistant messages use 12px muted text with a tighter 1.5 line-height.",
        "They omit completion duration, copy, and change actions so the final response remains primary.",
        "The final assistant message keeps the full 14px hierarchy, duration, completion time, and copy action.",
      ],
      logic: [
        "A turn may emit assistant updates before its final response is available.",
        "Intermediate updates stay in chronological order and remain readable without competing with the final message.",
        "Only the final assistant message owns completion metadata and response actions.",
      ],
    },
  },
  updating: {
    tabs: {
      actions: [
        "Watch the live work indicator while the current turn is executing.",
        "Select the active tool row to open its Tool activity detail.",
        "Send a follow-up for after the current turn, then choose Steer now on that queued message to guide this turn instead.",
      ],
      style: [
        "The running indicator uses three 5px dots with staggered .12s delays.",
        "Each dot bounces in sequence beneath the conversation while the session is updating.",
        "Only the most recent running tool appears as a compact actionable row.",
        "With a draft, Queue follow-up and Stop turn remain separate. Stopping preserves your draft.",
      ],
      logic: [
        "The current session has content and an active turn is updating it.",
        "Historical tool activity is available in the dedicated bottom drawer.",
        "The final assistant message arrives when the turn completes.",
      ],
    },
  },
  followupSteering: {
    tabs: {
      actions: [
        "Press Enter to queue text or images for after the active turn.",
        "Choose Steer now to include a queued message in the next model request.",
        "Take a message back to edit it. Undo remains available briefly even after removing the last message.",
        "Use Show more to read a long message, or collapse the list to make room for the conversation.",
      ],
      style: [
        "The header keeps the count, After this turn label and collapse control visible above the list.",
        "The list scrolls at 180px. Each row shows its mode, a two-line text preview and any image thumbnails.",
        "A message longer than 140 characters or three lines has a disclosure button.",
      ],
      logic: [
        "Steering changes only the selected row. Steering queued disables a second promotion while work continues.",
        "Taking a message back moves its text and images into the composer. Any existing draft takes its place as a follow-up.",
        "Stop turn remains available while drafting. Ending the turn returns unconsumed steering to follow-up mode.",
      ],
    },
  },
  thinking: {
    tabs: {
      actions: [
        "Use this state to review the assistant's thinking phase before tool execution or final output appears.",
        "Confirm that the status remains readable without relying on bouncing dots.",
        "Check that the animation still feels calm and legible in the conversation timeline.",
      ],
      style: [
        "The thinking indicator uses the literal word Thinking instead of the three-dot running marker.",
        "Letters reveal from left to right in a repeating loop, keeping motion directional but restrained.",
        "The indicator stays low-noise and uses the same graphite conversation hierarchy as the rest of the surface.",
      ],
      logic: [
        "Thinking is a dedicated conversation state, separate from generic active tool execution.",
        "While thinking is shown, the standard three-dot running indicator is intentionally absent.",
        "The surface can transition from thinking into tool activity or a final assistant response.",
      ],
    },
  },
  retrying: {
    tabs: {
      actions: ["Wait for the scheduled request retry or use the composer stop action."],
      style: [
        "An 11px secondary-text countdown replaces Thinking and running dots and wraps at narrow widths.",
      ],
      logic: [
        "Update remaining seconds once per second from elapsed time. At zero, show waiting for the retry to start. Clear the status when the next request starts, the turn changes, or the selected session changes.",
      ],
    },
  },
  attachments: {
    tabs: {
      actions: [
        "Use the plus control to select image files, up to three at a time.",
        "Click a thumbnail to open the larger preview modal.",
        "Hover a thumbnail and use its close control to remove it before sending.",
      ],
      style: [
        "Draft thumbnails measure 48px square. Queued thumbnails measure 36px by 32px and submitted images measure 96px by 64px.",
        "Thumbnails use cover cropping and a strong border on hover.",
        "Submitted images remain associated with the visible user message and provider context.",
      ],
      logic: [
        "A configured model with image support enables image input. Select deepseek-v4-pro to see a text-only model.",
        "Pending attachments stay local to the composer until send.",
        "Sent attachments become part of the durable user message and remain visible in its timeline row.",
      ],
    },
  },
  immersiveComposer: {
    tabs: {
      actions: [
        "Use the expand control in the composer footer when the compact field feels too small.",
        "Draft a multi-paragraph prompt in the larger modal surface.",
        "Watch the character count update below the field on the left.",
      ],
      style: [
        "The dialog shows a multiline field, character count, Close and the current submission action. A running turn also offers Stop turn.",
        "The large textarea uses the same UI type as the compact composer, but grows into an immersive drafting surface.",
        "With the title and close affordance hidden, the drafting surface starts at the same 20px inset as the modal's horizontal edges.",
        "The live character count sits below the drafting field on the left, aligned with its content edge.",
      ],
      logic: [
        "The modal edits the same draft as the compact composer so closing it does not lose work.",
        "Enter inserts a line break. Use the footer action to submit the draft.",
        "While running, Queue follow-up adds the draft to Up next. An idle session offers Send message. Empty drafts cannot be submitted.",
      ],
    },
  },
  liveToolStream: {
    tabs: {
      actions: [
        "Open the running tool row while it is still executing.",
        "Follow the live output in the selected Tool activity detail.",
        "Return to the conversation without losing the selected call.",
      ],
      style: [
        "The running tool row keeps the timeline compact and shows a warm live status instead of a completed success tone.",
        "The Tool activity drawer owns the bounded monospace output viewport.",
        "Request, live output, and completion summary stay in one detail pane.",
      ],
      logic: [
        "Long-running process tools can surface incremental output before the assistant reply completes.",
        "The Tool activity detail is inspection-only and keeps the main conversation readable.",
        "Completed tools stay in the turn tree while the conversation removes their rows.",
      ],
    },
  },
  scrolledUp: {
    tabs: {
      actions: [
        "Scroll up to review earlier messages in a long conversation.",
        "Use the floating down-arrow control to return to the newest message.",
        "Continue reading from the bottom without manually dragging the scrollbar.",
      ],
      style: [
        "The return-to-bottom control is a compact circular button above the composer.",
        "It uses the accent color sparingly and stays subordinate to the conversation content.",
        "The control appears only while the conversation is scrolled away from its latest message.",
      ],
      logic: [
        "The first entry into a session positions the viewport at its latest message and initially loads 10 timeline messages; reaching the top loads the preceding page of 10 with a stable cursor while preserving the viewport anchor.",
        "A session restores its previous viewport and already loaded pages only while it is among the project's 10 most recently viewed sessions and has activity within the past 24 hours.",
        "Submitting a new turn re-enters follow mode so the sent user message and live output remain visible.",
        "If the user remains at the latest message, turn completion may follow the final response to the newest message.",
        "After the user scrolls away, later assistant, tool, and layout updates preserve the current viewport instead of following new content.",
        "Activating the control scrolls to the newest message and hides the control.",
      ],
    },
  },
};

function ConversationSpecimen(props) {
  const [showChanges, setShowChanges] = useState(false);
  const drawer = useRef(null);
  const openChanges = () => {
    setShowChanges(true);
    window.requestAnimationFrame(() => drawer.current?.scrollIntoView({ block: "nearest" }));
  };
  return (
    <>
      <ConversationPanel standalone {...props} onViewChanges={openChanges} />
      {showChanges && (
        <div ref={drawer} className="workspace-conversation-diff">
          <TurnDiffPanel standalone turnId="0198e82c" onClose={() => setShowChanges(false)} />
        </div>
      )}
    </>
  );
}

export function WorkspaceConversationPage() {
  const [openGuide, setOpenGuide] = useState(null);
  const states = [
    {
      id: "noSession",
      title: "No session selected",
      description: "Nothing is selected, so the conversation surface is empty.",
      side: "right",
      content: <ConversationSpecimen state="no-session" />,
    },
    {
      id: "newSession",
      title: "New session",
      description: "A session is ready for its first message.",
      side: "left",
      content: <ConversationSpecimen state="new-session" />,
    },
    {
      id: "archived",
      title: "Archived session",
      description: "The conversation remains readable after archiving.",
      side: "right",
      content: <ConversationSpecimen state="archived" />,
    },
    {
      id: "modelUnavailable",
      title: "Model unavailable",
      description: "The selected provider has no API key, so new messages cannot be sent.",
      side: "left",
      content: <ConversationSpecimen state="model-unavailable" />,
    },
    {
      id: "waiting",
      title: "Waiting for input",
      description: "A completed turn is waiting for the next instruction.",
      side: "right",
      content: <ConversationSpecimen state="content-waiting" example={completedExample} />,
    },
    {
      id: "intermediateAssistant",
      title: "Intermediate assistant message",
      description:
        "A quieter in-turn update keeps progress context secondary to the final response.",
      side: "right",
      content: <ConversationSpecimen state="intermediate-assistant" />,
    },
    {
      id: "updating",
      title: "Session updating",
      description: "The active turn is streaming work and tool activity.",
      side: "left",
      content: <ConversationSpecimen state="content-updating" />,
    },
    {
      id: "followupSteering",
      title: "Follow-up and steering",
      description:
        "Send a follow-up by default. Choose Steer now on a queued row to guide the current turn at its next model request.",
      side: "right",
      content: (
        <ConversationSpecimen
          state="queued-input"
          initialAttachments={[sampleConversationAttachments[1]]}
        />
      ),
    },
    {
      id: "longQueuedMessages",
      guideId: "followupSteering",
      title: "Follow-up and steering · long messages",
      description: "Expand a two-line preview to read the full instruction and inspect its images.",
      side: "right",
      content: (
        <ConversationSpecimen
          state="queued-input"
          initialQueuedMessages={[
            {
              id: "long-queued-1",
              mode: "followup",
              text: longQueuedMessageText,
              attachments: [sampleConversationAttachments[0]],
            },
            {
              id: "long-queued-2",
              mode: "followup",
              text: "Keep the current typography.",
            },
          ]}
        />
      ),
    },
    {
      id: "collapsedQueue",
      guideId: "followupSteering",
      title: "Follow-up and steering · queue collapsed",
      description:
        "Only the queued messages fold into their header. The composer, draft image, and sending controls remain unchanged.",
      side: "right",
      content: (
        <ConversationSpecimen
          state="queued-input"
          initialAttachments={[sampleConversationAttachments[1]]}
          initialQueueCollapsed
        />
      ),
    },
    {
      id: "steeringPending",
      guideId: "followupSteering",
      title: "Steering · pending",
      description:
        "The selected message waits for the next model request. Other messages remain follow-ups.",
      side: "right",
      content: (
        <ConversationSpecimen
          state="queued-input"
          initialQueuedSteering="pending"
          initialAttachments={[sampleConversationAttachments[1]]}
        />
      ),
    },
    {
      id: "thinking",
      title: "Assistant thinking",
      description: "A dedicated thinking phase replaces the generic three-dot running marker.",
      side: "right",
      content: <ConversationSpecimen state="content-thinking" />,
    },
    {
      id: "retrying",
      title: "Request retry scheduled",
      description: "A temporary provider failure pauses the active turn before another request.",
      side: "left",
      content: <ConversationSpecimen state="content-retrying" />,
    },
    {
      id: "attachments",
      title: "Two images attached",
      description:
        "The selected model supports images. Preview or remove the attached files before sending.",
      side: "right",
      content: (
        <ConversationSpecimen
          state="content-waiting"
          initialAttachments={sampleConversationAttachments}
        />
      ),
    },
    {
      id: "attachmentsSent",
      guideId: "attachments",
      title: "Attachments sent",
      description: "A completed user message keeps its image attachments in conversation history.",
      side: "right",
      content: (
        <ConversationSpecimen
          state="content-waiting"
          initialSentAttachments={sampleConversationAttachments}
        />
      ),
    },
    {
      id: "immersiveComposer",
      title: "Expanded composer",
      description: "A large drafting modal opens from the compact composer when requested.",
      side: "left",
      content: <ConversationSpecimen state="immersive-composer" />,
    },
    {
      id: "liveToolStream",
      title: "Live tool output",
      description: "Click the single running command to open its detail in Tool activity.",
      side: "right",
      content: <ConversationSpecimen state="live-tool-stream" />,
    },
    {
      id: "scrolledUp",
      title: "Scrolled up",
      description: "Earlier messages are in view and the newest message is below the viewport.",
      side: "left",
      content: <ConversationSpecimen state="scrolled-up" />,
    },
  ];
  return (
    <>
      <PageHeader
        title="Conversation"
        description="Assistant responses, lightweight turn boundaries, the current tool, and the turn composer."
      />
      <Section id="conversation-panel" title="Active conversation">
        <div className="workspace-state-grid workspace-conversation-state-grid">
          {states.map((state, index) => (
            <WorkspaceGuideState
              key={`${state.id}-${index}`}
              title={state.title}
              description={state.description}
              guide={conversationGuides[state.guideId ?? state.id]}
              side={state.side}
              open={openGuide === `${state.id}-${index}`}
              onToggle={() =>
                setOpenGuide(openGuide === `${state.id}-${index}` ? null : `${state.id}-${index}`)
              }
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
