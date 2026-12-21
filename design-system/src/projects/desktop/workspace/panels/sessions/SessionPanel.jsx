import { useImperativeHandle, useMemo, useState } from "react";

import { ConfirmationDialog, Modal } from "../../../../../components/universal/modal/index.js";
import { Icon } from "../../../../../shared/Icon.jsx";

import {
  archivedSessions,
  isTurnActive,
  primarySessions as sessions,
  sessionStatusLabels,
} from "../../data/sessions.js";
import { IconButton } from "../../shared/IconButton.jsx";

export function useSessionList(
  initialSessions = sessions,
  initialArchivedSessions = archivedSessions,
) {
  // Keep recency intact so unpinning returns the row to its original position.
  const [unsortedItems, setItems] = useState(initialSessions);
  const items = useMemo(
    () => [
      ...unsortedItems.filter((item) => item.pinned),
      ...unsortedItems.filter((item) => !item.pinned),
    ],
    [unsortedItems],
  );
  const [archivedItems, setArchivedItems] = useState(initialArchivedSessions);
  return { items, setItems, archivedItems, setArchivedItems };
}

const statusIcons = { approval: "lock", question: "message", failed: "warning", stopped: "stop" };

function SessionStatus({ session }) {
  const status = session.stopped ? "stopped" : (session.status ?? "idle");
  const label = status === "stopped" ? "Turn stopped" : sessionStatusLabels[status];
  const icon = statusIcons[status];
  return (
    <span
      className={`workspace-session-status is-${status}`}
      role="img"
      aria-label={label}
      title={label}
      aria-hidden={status === "idle"}
    >
      {icon && <Icon name={icon} size={14} />}
    </span>
  );
}

export function SessionPanel({
  ref,
  dialogsOnly = false,
  compact = false,
  standalone = false,
  initialSessions = sessions,
  initialArchivedSessions = archivedSessions,
  selectedSessionId,
  selectedModel,
  sessionList,
  onDeleteSession,
  onArchiveRequest,
  onSelectSession,
}) {
  const localList = useSessionList(initialSessions, initialArchivedSessions);
  const { items, setItems, archivedItems, setArchivedItems } = sessionList ?? localList;
  const [selected, setSelected] = useState(items[0]?.id);
  const currentId = selectedSessionId ?? selected ?? items[0]?.id;
  const [menu, setMenu] = useState(null);
  const [archiveDrawerOpen, setArchiveDrawerOpen] = useState(false);
  const [confirmation, setConfirmation] = useState(null);
  const [createOpen, setCreateOpen] = useState(false);
  const [newTitle, setNewTitle] = useState("");
  const [renameId, setRenameId] = useState(null);
  const [renameTitle, setRenameTitle] = useState("");
  const selectSession = (session) => {
    setMenu(null);
    setSelected(session.id);
    onSelectSession?.(session);
  };
  const createSession = () => {
    setMenu(null);
    setNewTitle("");
    setCreateOpen(true);
  };
  const confirmCreate = () => {
    const title = newTitle.trim();
    if (!title) return;
    const session = {
      id: crypto.randomUUID(),
      title,
      time: "Just now",
      status: "idle",
      empty: true,
      hasHistory: false,
      model: selectedModel,
    };
    setItems((current) => [session, ...current]);
    selectSession(session);
    setArchiveDrawerOpen(false);
    setCreateOpen(false);
  };
  const openRename = (session) => {
    setRenameId(session.id);
    setRenameTitle(session.title);
    setMenu(null);
  };
  const confirmRename = () => {
    const title = renameTitle.trim();
    if (!title || renameId === null) return;
    setItems((current) =>
      current.map((item) => (item.id === renameId ? { ...item, title } : item)),
    );
    setRenameId(null);
  };
  const togglePin = (id) => {
    setItems((current) =>
      current.map((item) => (item.id === id ? { ...item, pinned: !item.pinned } : item)),
    );
    setMenu(null);
  };
  const openArchiveConfirmation = (session) => {
    if (isTurnActive(session)) return;
    setMenu(null);
    onArchiveRequest?.({
      session,
      confirm: () => {
        setItems((current) => current.filter((item) => item.id !== session.id));
        setArchivedItems((current) => [{ ...session, archived: true }, ...current]);
        if (currentId === session.id) setSelected(items.find((item) => item.id !== session.id)?.id);
      },
    });
  };
  const openArchivedAction = (kind, session) => {
    setMenu(null);
    setConfirmation({ kind, session });
  };
  const confirmArchivedAction = () => {
    if (!confirmation) return;
    const { session, kind } = confirmation;
    setArchivedItems((current) => current.filter((item) => item.id !== session.id));
    if (kind === "restore") {
      const restored = { ...session, archived: false };
      setItems((current) => [restored, ...current]);
      setArchiveDrawerOpen(false);
      selectSession(restored);
    } else {
      if (currentId === session.id) setSelected(items[0]?.id);
      if (archivedItems.length === 1) setArchiveDrawerOpen(false);
      onDeleteSession?.(session);
    }
    setConfirmation(null);
  };
  // The title bar uses the same actions even when the sidebar is hidden.
  useImperativeHandle(ref, () => {
    const active = items.find((item) => item.id === currentId);
    const archived = archivedItems.find((item) => item.id === currentId);
    return {
      create: createSession,
      rename: () => active && openRename(active),
      archive: () => active && openArchiveConfirmation(active),
      restore: () => archived && openArchivedAction("restore", archived),
      delete: () => archived && openArchivedAction("delete", archived),
    };
  });
  const dialogs = (
    <>
      <ConfirmationDialog
        open={confirmation?.kind === "restore"}
        title="Restore this session?"
        description="It will return to the active session list and become editable again."
        confirmLabel="Restore session"
        confirmVariant="primary"
        onCancel={() => setConfirmation(null)}
        onConfirm={confirmArchivedAction}
      >
        <div className="confirmation-dialog-target">
          <span>SESSION</span>
          <strong>{confirmation?.session?.title}</strong>
        </div>
      </ConfirmationDialog>
      <ConfirmationDialog
        open={confirmation?.kind === "delete"}
        title="Delete this session permanently?"
        description="This permanently removes the conversation, child sessions, delegated work, and managed images from SunCode. It cannot be undone."
        confirmLabel="Delete permanently"
        onCancel={() => setConfirmation(null)}
        onConfirm={confirmArchivedAction}
      >
        <div className="confirmation-dialog-target">
          <span>SESSION</span>
          <strong>{confirmation?.session?.title}</strong>
        </div>
      </ConfirmationDialog>
      <Modal
        open={createOpen}
        onClose={() => setCreateOpen(false)}
        title="New session"
        description="Give this conversation a name before you begin"
        className="workspace-session-modal"
        actions={
          <>
            <button className="btn" onClick={() => setCreateOpen(false)}>
              Cancel
            </button>
            <button className="btn btn-primary" onClick={confirmCreate} disabled={!newTitle.trim()}>
              Create
            </button>
          </>
        }
      >
        <input
          id="new-session-name"
          className="field"
          aria-label="Session name"
          value={newTitle}
          onChange={(event) => setNewTitle(event.target.value)}
          placeholder="e.g. Provider migration review"
          onKeyDown={(event) => {
            if (event.key === "Enter") confirmCreate();
          }}
        />
      </Modal>
      <Modal
        open={renameId !== null}
        onClose={() => setRenameId(null)}
        title="Rename session"
        description="Choose a new name for this conversation."
        className="workspace-session-modal"
        actions={
          <>
            <button className="btn" onClick={() => setRenameId(null)}>
              Cancel
            </button>
            <button
              className="btn btn-primary"
              onClick={confirmRename}
              disabled={!renameTitle.trim()}
            >
              Save
            </button>
          </>
        }
      >
        <input
          id="rename-session-name"
          className="field"
          aria-label="Session name"
          value={renameTitle}
          onChange={(event) => setRenameTitle(event.target.value)}
          placeholder="e.g. Provider migration review"
          onKeyDown={(event) => {
            if (event.key === "Enter") confirmRename();
          }}
        />
      </Modal>
    </>
  );
  if (dialogsOnly) return dialogs;
  return (
    <aside
      className={`workspace-panel workspace-sessions ${compact ? "is-compact" : ""} ${standalone ? "is-standalone" : ""}`}
    >
      <header className="workspace-panel-header">
        <h2>Sessions</h2>
        <IconButton icon="plus" label="New session" onClick={createSession} />
      </header>
      <div className="workspace-session-list">
        {items.map((session) => (
          <div
            className={`workspace-session-wrap ${session.pinned ? "is-pinned" : ""}`}
            key={session.id}
          >
            <button
              type="button"
              className={`workspace-session ${currentId === session.id ? "is-selected" : ""}`}
              aria-current={currentId === session.id ? "true" : undefined}
              onClick={() => selectSession(session)}
            >
              <span className="workspace-session-pin">
                {session.pinned && (
                  <span role="img" aria-label="Pinned" title="Pinned">
                    <Icon name="pin" size={12} />
                  </span>
                )}
              </span>
              <span>
                <strong title={session.title}>{session.title}</strong>
                <small>{session.time}</small>
              </span>
            </button>
            <SessionStatus session={session} />
            <button
              type="button"
              className="workspace-session-more"
              aria-label={`Actions for ${session.title}`}
              aria-expanded={menu === session.id}
              onClick={() => setMenu(menu === session.id ? null : session.id)}
            >
              <Icon name="more" size={14} />
            </button>
            {menu === session.id && (
              <div className="workspace-session-menu">
                <button type="button" onClick={() => openRename(session)}>
                  Rename
                </button>
                <button type="button" onClick={() => togglePin(session.id)}>
                  {session.pinned ? "Unpin" : "Pin"}
                </button>
                <button
                  type="button"
                  disabled={isTurnActive(session)}
                  onClick={() => openArchiveConfirmation(session)}
                >
                  Archive
                </button>
              </div>
            )}
          </div>
        ))}
        {!items.length && (
          <div className="workspace-session-empty">
            <Icon name="components" size={22} />
            <strong>No sessions yet</strong>
            <span>Use + to create one.</span>
          </div>
        )}
      </div>
      {archivedItems.length > 0 && (
        <button
          type="button"
          className={`workspace-archive-drawer-toggle ${archiveDrawerOpen ? "is-open" : ""}`}
          aria-expanded={archiveDrawerOpen}
          onClick={() => {
            setArchiveDrawerOpen((open) => !open);
            setMenu(null);
          }}
        >
          <Icon name="arrow-up" size={13} />
          <span>Archived sessions</span>
          <small>{archivedItems.length}</small>
        </button>
      )}
      {archiveDrawerOpen && (
        <div className="workspace-archived-drawer" aria-label="Archived sessions">
          <div className="workspace-archived-drawer-header">
            <span>ARCHIVED</span>
            <button
              type="button"
              className="workspace-archive-close"
              onClick={() => {
                setMenu(null);
                setArchiveDrawerOpen(false);
              }}
              aria-label="Close archived sessions"
            >
              <Icon name="close" size={13} />
            </button>
          </div>
          <div className="workspace-session-list workspace-archived-list">
            {archivedItems.map((session) => (
              <div className="workspace-session-wrap" key={session.id}>
                <button
                  type="button"
                  className={`workspace-session ${currentId === session.id ? "is-selected" : ""}`}
                  aria-current={currentId === session.id ? "true" : undefined}
                  onClick={() => selectSession(session)}
                >
                  <span className="workspace-session-pin" />
                  <span>
                    <strong title={session.title}>{session.title}</strong>
                    <small>{session.time}</small>
                  </span>
                </button>
                <button
                  type="button"
                  className="workspace-session-more"
                  aria-label={`Actions for ${session.title}`}
                  aria-expanded={menu === session.id}
                  onClick={() => setMenu(menu === session.id ? null : session.id)}
                >
                  <Icon name="more" size={14} />
                </button>
                {menu === session.id && (
                  <div className="workspace-session-menu workspace-archived-menu">
                    <button type="button" onClick={() => openArchivedAction("restore", session)}>
                      Restore
                    </button>
                    <button
                      type="button"
                      className="is-danger"
                      onClick={() => openArchivedAction("delete", session)}
                    >
                      Delete permanently
                    </button>
                  </div>
                )}
              </div>
            ))}
            {!archivedItems.length && (
              <div className="workspace-session-empty">
                <strong>No archived sessions</strong>
                <span>Archived sessions will appear here.</span>
              </div>
            )}
          </div>
        </div>
      )}
      {dialogs}
    </aside>
  );
}
