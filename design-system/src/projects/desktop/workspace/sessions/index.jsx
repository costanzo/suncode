import { useState } from "react";
import { PageHeader, Section } from "../../../../shared/PagePrimitives.jsx";
import { WorkspaceGuideState } from "../WorkspaceGuide.jsx";
import { archivedSessions, primarySessions, SessionPanel } from "../panels/sessions/index.js";
import { DialogWindowConfirmation } from "../../dialog-window/index.jsx";

const sessionGuides = {
  empty: {
    title: "No sessions",
    side: "right",
    tabs: {
      actions: [
        "Select New session to start a conversation.",
        "Enter a clear name in the modal, then confirm creation.",
        "Use the session list as the return point for future turns.",
      ],
      style: [
        "The panel header uses 12px semibold text with the New session button on the right.",
        "A centered icon and a short instruction appear in the empty list.",
      ],
      logic: [
        "The project has no saved conversations.",
        "Creating a session inserts it at the top of the list and selects it.",
        "The empty state disappears as soon as the first session exists.",
      ],
    },
  },
  withoutPins: {
    title: "Sessions without pins",
    side: "right",
    tabs: {
      actions: [
        "Click a session to make it active.",
        "Open the more menu to rename, pin, or archive it.",
        "Pin sessions that need to stay visible at the top.",
      ],
      style: [
        "Rows are 48px high with a 4px gap. Titles use 12px text and recency uses 11px text.",
        "Hover over a truncated title to see its full name.",
        "The status column remains empty for idle sessions.",
      ],
      logic: [
        "Recent sessions are available but none are marked as pinned.",
        "Pinning moves a conversation into the first group and preserves the current selection.",
        "Archiving removes a session from this list after confirmation.",
      ],
    },
  },
  withPins: {
    title: "Sessions with pins",
    side: "left",
    tabs: {
      actions: [
        "Click a pinned session to return to it.",
        "Use the more menu to unpin, rename, or archive.",
        "Keep the pin for sessions that are revisited frequently.",
      ],
      style: [
        "A 12px accent pin marks each pinned row. A gap separates the two groups.",
        "The selected row uses the active surface with a 1px strong border and keeps the 48px row height.",
        "Separate columns keep pin, status and action icons aligned.",
      ],
      logic: [
        "Pinned sessions come first. Each group keeps the original recency order.",
        "Unpinning returns the session to its place among recent sessions.",
        "New sessions appear below all pins and become selected.",
      ],
    },
  },
  statuses: {
    title: "Session status",
    side: "left",
    tabs: {
      actions: [
        "Hover over an indicator to read the status.",
        "Select a session in the project window and open Review for details.",
      ],
      style: [
        "Only running sessions have a pulsing dot. An amber lock requests approval and an amber speech bubble requests an answer.",
        "A warning triangle marks failure. A muted square marks a turn stopped by the user.",
        "The indicator sits in a fixed 16px column between session content and the 28px overflow action column.",
      ],
      logic: [
        "Idle means the session is ready but no turn is executing.",
        "Running covers an active turn, including the no-changes-yet variant.",
        "A running turn, pending approval or pending question disables Archive. Waiting sessions count as active.",
      ],
    },
  },
  archived: {
    title: "Archived sessions",
    side: "right",
    tabs: {
      actions: [
        "Open Archived sessions at the bottom of the sidebar to reveal the drawer.",
        "Select an archived session to review its history in read-only mode.",
        "Restore and Delete permanently both require confirmation.",
      ],
      style: [
        "The archived drawer overlays the lower half of the sidebar so the active session list remains present underneath.",
        "The drawer heading identifies archived sessions. Each row keeps its full title tooltip.",
        "The drawer uses a raised surface, strong top border, and restrained shadow to separate it from active navigation.",
      ],
      logic: [
        "Archived sessions are excluded from the active list but remain available through the drawer.",
        "Restore returns the session to the active list and makes its conversation editable again.",
        "Permanent deletion removes the session and its related durable records and cannot be undone.",
      ],
    },
  },
};

export function WorkspaceSessionsPage() {
  const [openGuide, setOpenGuide] = useState(null);
  const [archiveRequest, setArchiveRequest] = useState(null);
  const noSessions = [];
  const sessionsWithoutPins = [
    { id: "provider", title: "Provider migration review", time: "1d ago" },
    { id: "navigation", title: "Desktop navigation polish", time: "Aug 26" },
  ];
  const sessionsWithPins = [
    {
      id: "architecture",
      title: "Workspace information architecture",
      time: "2m ago",
      pinned: true,
    },
    sessionsWithoutPins[0],
    { ...sessionsWithoutPins[1], pinned: true },
  ];
  const sessionsByAgentStatus = [
    ...primarySessions,
    { id: "stopped", title: "Cancelled build", time: "Aug 23", status: "idle", stopped: true },
  ];
  const states = [
    {
      id: "empty",
      title: "No sessions",
      description: "The project has no saved conversations yet.",
      sessions: noSessions,
    },
    {
      id: "withoutPins",
      title: "Sessions without pins",
      description: "Recent sessions are available, but none are pinned.",
      sessions: sessionsWithoutPins,
    },
    {
      id: "withPins",
      title: "Sessions with pins",
      description: "Pinned sessions stay at the top of the list for quick return.",
      sessions: sessionsWithPins,
    },
    {
      id: "statuses",
      title: "Session status",
      description: "Compare running, approval, question, failed, stopped and idle indicators.",
      sessions: sessionsByAgentStatus,
    },
    {
      id: "archived",
      title: "Archived sessions",
      description:
        "Active sessions remain visible while archived history opens in a half-height overlay drawer.",
      sessions: primarySessions,
      archivedSessions,
    },
  ];
  return (
    <>
      <PageHeader
        title="Sessions"
        description="Session selection, recency, pinning, and session actions for the open project."
      />
      <Section id="sessions-panel" title="Session navigation">
        <div className="workspace-session-state-grid">
          {states.map((state) => {
            const guide = sessionGuides[state.id];
            const guideOpen = openGuide === state.id;
            return (
              <WorkspaceGuideState
                key={state.id}
                className="workspace-session-state"
                title={state.title}
                description={state.description}
                guide={guide}
                side={guide.side}
                open={guideOpen}
                onToggle={() => setOpenGuide(guideOpen ? null : state.id)}
                onClose={() => setOpenGuide(null)}
              >
                <SessionPanel
                  standalone
                  initialSessions={state.sessions}
                  initialArchivedSessions={state.archivedSessions ?? []}
                  onArchiveRequest={setArchiveRequest}
                />
              </WorkspaceGuideState>
            );
          })}
        </div>
      </Section>
      <DialogWindowConfirmation
        open={Boolean(archiveRequest)}
        sessionTitle={archiveRequest?.session?.title}
        onCancel={() => setArchiveRequest(null)}
        onConfirm={() => {
          archiveRequest?.confirm();
          setArchiveRequest(null);
        }}
      />
    </>
  );
}
