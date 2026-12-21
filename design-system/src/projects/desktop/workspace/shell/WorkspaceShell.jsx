import { useEffect, useLayoutEffect, useRef, useState } from "react";
import { Icon } from "../../../../shared/Icon.jsx";
import { NativeMenuSpecimen } from "./NativeMenuSpecimen.jsx";
import { WindowsMenuBar } from "./WindowsMenuBar.jsx";
import { TrafficLights } from "../../../../shared/TrafficLights.jsx";
import { UbuntuWindowControls } from "../../../../platforms/desktop/components/titlebar/index.js";
import { DialogWindowConfirmation } from "../../dialog-window/index.jsx";
import { IconButton } from "../shared/IconButton.jsx";
import { WorkspaceFooter } from "./WorkspaceFooter.jsx";
import { WorkspaceLayer } from "./WorkspaceLayer.jsx";
import {
  resolveApproval,
  sessionPresentation,
  workspaceLayout,
  reviewMode,
  reviewBreakpoint,
} from "./workspacePresentation.js";
import { ProjectSwitcher } from "./ProjectSwitcher.jsx";
import {
  ConversationPanel,
  useConversationSessions,
} from "../panels/conversation/ConversationPanel.jsx";
import { EditorPanel } from "../panels/editor/EditorPanel.jsx";
import { ExplorerPanel } from "../panels/explorer/ExplorerPanel.jsx";
import {
  ChildSessionDetail,
  ChildSessionsPanel,
} from "../panels/child-sessions/ChildSessionsPanel.jsx";
import { ReviewPanel } from "../panels/review/ReviewPanel.jsx";
import { SessionPanel, useSessionList } from "../panels/sessions/SessionPanel.jsx";
import {
  SourceControlPanel,
  TurnDiffPanel,
  closeProjectReviewer,
} from "../panels/source-control/index.js";
import { ProviderTracePanel } from "../panels/provider-trace/ProviderTracePanel.jsx";
import { ToolActivityPanel } from "../panels/tool-activity/ToolActivityPanel.jsx";
import { TerminalPanel } from "../panels/terminal/TerminalPanel.jsx";
import { BrowserPreviewPanel } from "../panels/browser-preview/BrowserPreviewPanel.jsx";
import {
  childSessionStateLabels,
  childSessions,
  isWaiting,
  primarySessions as sessions,
} from "../data/sessions.js";
import { openDesktopSettings, useDefaultModel } from "../../desktopPreview.js";
import { modelSelection } from "../data/conversation.js";
import { completedTurnId } from "../data/review.js";
import { editorDocuments } from "../data/editor.js";
import { workspaceRecentProjects } from "../data/projects.js";

const initialRecentContent = [
  {
    id: "session:workspace-information-architecture",
    kind: "session",
    title: "Workspace information architecture",
    detail: "2m ago",
    session: sessions[0],
  },
  {
    id: "child-session:child-swe-contracts",
    kind: "child-session",
    title: "Map session contract changes",
    detail: "Software Engineering Agent · Completed",
    child: childSessions[1],
  },
  {
    id: "file:workspace-file",
    kind: "file",
    title: "ProjectWorkspace.axaml",
    detail: "apps/desktop-avalonia/Views/ProjectWorkspace/ProjectWorkspace.axaml",
    file: { id: "workspace-file", name: "ProjectWorkspace.axaml" },
  },
  {
    id: "session:provider-migration-review",
    kind: "session",
    title: "Provider migration review",
    detail: "1d ago",
    session: sessions[1],
  },
  {
    id: "file:shared-readme",
    kind: "file",
    title: "README.md",
    detail: "../shared-ui/README.md",
    file: { id: "shared-readme", name: "README.md" },
  },
  {
    id: "session:desktop-navigation-polish",
    kind: "session",
    title: "Desktop navigation polish",
    detail: "Aug 26",
    session: sessions[2],
  },
];

const contentItemForSession = (session) => ({
  id: `session:${session.id ?? session.title}`,
  kind: "session",
  title: session.title,
  detail: session.time ?? "Recently viewed",
  session,
});

const contentItemForChildSession = (child) => ({
  id: `child-session:${child.id}`,
  kind: "child-session",
  title: child.title,
  detail: `${child.agentDisplayName} · ${childSessionStateLabels[child.state]}`,
  child,
});

const contentItemForFile = (file) => {
  const document = editorDocuments[file.id] ?? {
    name: file.name,
    path: file.path,
  };
  return {
    id: `file:${file.id ?? file.path}`,
    kind: "file",
    title: document.name ?? file.name,
    detail: document.path ?? file.path,
    file,
  };
};

export function ContentSwitcher({
  currentItem,
  items = initialRecentContent,
  onSelect,
  initialOpen = false,
}) {
  const [open, setOpen] = useState(initialOpen);
  const switcherRef = useRef(null);
  const recentItems = items.filter((item) => item.id !== currentItem.id).slice(0, 20);
  const iconForKind = (kind) =>
    kind === "file" ? "file-text" : kind === "child-session" ? "agent" : "message";
  const labelForKind = (kind) =>
    kind === "file" ? "FILE" : kind === "child-session" ? "CHILD SESSION" : "SESSION";

  useEffect(() => {
    if (!open) return undefined;
    const handlePointerDown = (event) => {
      if (!switcherRef.current?.contains(event.target)) setOpen(false);
    };
    const handleKeyDown = (event) => {
      if (event.key === "Escape") setOpen(false);
    };
    document.addEventListener("pointerdown", handlePointerDown);
    document.addEventListener("keydown", handleKeyDown);
    return () => {
      document.removeEventListener("pointerdown", handlePointerDown);
      document.removeEventListener("keydown", handleKeyDown);
    };
  }, [open]);

  return (
    <div className="content-switcher" ref={switcherRef}>
      <button
        type="button"
        className={`content-switcher-trigger ${open ? "is-open" : ""}`}
        aria-haspopup="menu"
        aria-expanded={open}
        aria-label={`Current ${currentItem.kind}: ${currentItem.title}. Show recently viewed content`}
        onClick={() => setOpen((value) => !value)}
      >
        <Icon name={iconForKind(currentItem.kind)} size={13} />
        <strong title={currentItem.title}>{currentItem.title}</strong>
        <Icon name="chevron-right" size={11} className="content-switcher-chevron" />
      </button>
      {open && (
        <div
          className="content-switcher-menu"
          role="menu"
          aria-label="Recently viewed files and sessions"
        >
          <div className="content-switcher-heading">
            <span>RECENTLY VIEWED</span>
            <small>{recentItems.length} / 20</small>
          </div>
          {recentItems.length ? (
            <div className="content-switcher-list">
              {recentItems.map((item) => (
                <button
                  type="button"
                  className={`content-switcher-item is-${item.kind}`}
                  role="menuitem"
                  key={item.id}
                  onClick={() => {
                    onSelect?.(item);
                    setOpen(false);
                  }}
                >
                  <Icon name={iconForKind(item.kind)} size={14} />
                  <span>
                    <strong>{item.title}</strong>
                    <small title={`${labelForKind(item.kind)} · ${item.detail}`}>
                      <b>{labelForKind(item.kind)}</b>
                      <span> · {item.detail}</span>
                    </small>
                  </span>
                </button>
              ))}
            </div>
          ) : (
            <div className="content-switcher-empty">
              <Icon name="activity" size={18} />
              <span>No recently viewed files or sessions</span>
            </div>
          )}
        </div>
      )}
    </div>
  );
}

// Each project owns its conversations even when another project is in front.
// Only mount menus, dialogs and keyboard handlers for the visible window.
export function WorkspaceWindow({
  hidden = false,
  newProject = false,
  initialSession = newProject ? null : sessions[0],
  ...props
}) {
  const sessionList = useSessionList(newProject ? [] : undefined, newProject ? [] : undefined);
  const conversationSessions = useConversationSessions();
  const [activeSessionId, setActiveSessionId] = useState(initialSession?.id);
  if (hidden) return null;
  const current = [...sessionList.items, ...sessionList.archivedItems].find(
    (item) => item.id === activeSessionId,
  );
  return (
    <ProjectWindowContent
      {...props}
      key={props.titlebarPlatform}
      newProject={newProject}
      sessionList={sessionList}
      conversationSessions={conversationSessions}
      initialSession={current}
      activeSessionId={activeSessionId}
      setActiveSessionId={setActiveSessionId}
    />
  );
}

function ProjectWindowContent({
  projectSwitcherProjects = workspaceRecentProjects,
  gitAvailable = true,
  browserUseEnabled = true,
  initialDrawer = "tools",
  interactiveProjects = false,
  newProject,
  initialSession,
  sessionList,
  conversationSessions,
  activeSessionId,
  setActiveSessionId,
  titlebarPlatform = "macos",
  windowMaximized = false,
  windowActive = true,
  onWindowMaximize,
  onWindowMinimize,
  onWindowClose,
  onTitlebarCommand,
  conversationState,
  conversationExample,
  statusbarContent,
  reviewState,
  initialChangesOpen = false,
  onApprovalDecision,
}) {
  const ubuntu = titlebarPlatform === "ubuntu";
  const windowRef = useRef(null);
  const [width, setWidth] = useState(1440);
  useLayoutEffect(() => {
    const element = windowRef.current;
    const measure = () => {
      const next = element.getBoundingClientRect().width;
      if (next) setWidth(next);
    };
    measure();
    const observer = new ResizeObserver(measure);
    observer.observe(element);
    return () => observer.disconnect();
  }, []);
  const defaultModel = useDefaultModel();
  const [turnDiff, setTurnDiff] = useState({ version: 0, path: null });
  const [navigation, setNavigation] = useState("sessions");
  const [activeFile, setActiveFile] = useState(null);
  const [activeChild, setActiveChild] = useState(null);
  const previewReviewer = conversationExample
    ? () => onTitlebarCommand?.("Open Diff Reviewer")
    : undefined;
  useEffect(() => () => closeProjectReviewer("turn"), [activeSessionId]);
  useEffect(() => () => closeProjectReviewer("git"), []);
  const [selectedContent, setCurrentContent] = useState(() =>
    initialSession
      ? contentItemForSession(initialSession)
      : { id: "empty", kind: "session", title: "No session selected" },
  );
  const [recentContent, setRecentContent] = useState(newProject ? [] : initialRecentContent);
  const [layer, setLayer] = useState(null);
  const [rightRegion, setRightRegion] = useState("review");
  const [traceFocusVersion, setTraceFocusVersion] = useState(0);
  const [toolFocusRequest, setToolFocusRequest] = useState(null);
  const [drawer, setDrawer] = useState(
    initialDrawer === "git" && !gitAvailable ? null : initialDrawer,
  );
  const sessionCommands = useRef(null);
  const [archiveRequest, setArchiveRequest] = useState(null);
  useEffect(() => {
    if (!browserUseEnabled) {
      setRightRegion((current) => (current === "preview" ? null : current));
    }
  }, [browserUseEnabled]);
  // The website walkthrough supplies scripted states and has its own responsive frame.
  const availableWidth = conversationExample ? 1440 : width;
  const effective = workspaceLayout(availableWidth, navigation, rightRegion, drawer);
  const review = reviewMode(availableWidth, rightRegion, layer === "review");
  const compactDrawer = !effective.gutters && layer === "drawer";
  const visibleDrawer = compactDrawer ? drawer : effective.drawer;
  useEffect(() => {
    if (
      (layer === "review" && availableWidth > reviewBreakpoint) ||
      (layer === "drawer" && effective.gutters)
    )
      setLayer(null);
  }, [availableWidth, effective.gutters, layer]);
  const openDrawer = (next) => {
    setLayer(!effective.gutters && next ? "drawer" : null);
    setDrawer(next);
  };
  const showReview = (toggle = false) => {
    if (availableWidth <= reviewBreakpoint) {
      setLayer("review");
    } else {
      setRightRegion(toggle && rightRegion === "review" ? null : "review");
    }
  };
  const showTool = (turnId, toolIndex) => {
    setToolFocusRequest({ turnId, toolIndex });
    openDrawer("tools");
  };
  const allSessions = [...sessionList.items, ...sessionList.archivedItems];
  const activePrimarySession = allSessions.find((session) => session.id === activeSessionId);
  const presentation = sessionPresentation(activePrimarySession);
  const activeReview = reviewState ?? presentation.review;
  const currentContent =
    selectedContent.kind === "session" && activePrimarySession
      ? contentItemForSession(activePrimarySession)
      : selectedContent;
  const recentItems = recentContent.flatMap((entry) => {
    if (entry.kind !== "session") return [entry];
    const session = allSessions.find((item) => item.id === entry.session?.id);
    return session ? [contentItemForSession(session)] : [];
  });
  const updateActiveSession = (patch) =>
    sessionList.setItems((items) =>
      items.map((item) => (item.id === activeSessionId ? { ...item, ...patch } : item)),
    );
  const selection = modelSelection(activePrimarySession?.model, activePrimarySession?.effort);
  const changeSelection = (next) =>
    updateActiveSession(next.model === selection.model ? next : { ...next, usage: null });
  const changeTurn = (active) => {
    if (active) {
      closeProjectReviewer("turn");
      if (drawer === "turn-diff") setDrawer(null);
    }
    updateActiveSession({
      status: active ? "running" : "idle",
      stopped: !active,
      ...(active && { hasHistory: false, usage: null }),
      empty: false,
      failureCode: undefined,
    });
  };
  const openTurnDiff = (path = null) => {
    if (path || drawer !== "turn-diff")
      setTurnDiff((previous) => ({ version: previous.version + 1, path }));
    openDrawer("turn-diff");
  };
  const focusInWindow = (selector) => {
    requestAnimationFrame(() => {
      const target = windowRef.current?.querySelector(selector);
      target?.focus();
      target?.scrollIntoView({ block: "nearest" });
    });
  };
  const visibleChildSessions = childSessions.filter(
    (child) => child.parentSessionId === activePrimarySession?.id,
  );
  const toggleDrawer = (next) => openDrawer(visibleDrawer === next ? null : next);
  const selectContent = (item) => {
    setCurrentContent(item);
    setActiveFile(item.kind === "file" ? item.file : null);
    setActiveChild(item.kind === "child-session" ? item.child : null);
    const nextSession =
      item.kind === "child-session" ? item.child.parentSessionId : item.session?.id;
    if (item.kind !== "file" && nextSession !== activeSessionId) {
      setLayer(null);
      setActiveSessionId(nextSession);
      setToolFocusRequest(null);
      if (drawer === "turn-diff") setDrawer(null);
    }
    if (item.kind === "child-session") {
      setRightRegion("children");
    }
    setRecentContent((current) =>
      [item, ...current.filter((entry) => entry.id !== item.id)].slice(0, 20),
    );
  };
  const selectSession = (session) => selectContent(contentItemForSession(session));
  const deleteSession = (session) => {
    conversationSessions.delete(session.id);
    setRecentContent((items) =>
      items.filter(
        (item) => item.session?.id !== session.id && item.child?.parentSessionId !== session.id,
      ),
    );
    if (activeSessionId !== session.id) return;
    if (sessionList.items.length) selectSession(sessionList.items[0]);
    else selectContent({ id: "empty", kind: "session", title: "No session selected" });
  };
  const closeDrawer = () => openDrawer(null);
  const drawerContent = (
    <>
      {gitAvailable && visibleDrawer === "git" && (
        <SourceControlPanel
          clean={newProject}
          onOpenReviewer={previewReviewer}
          onClose={closeDrawer}
        />
      )}
      {visibleDrawer === "turn-diff" && (
        <TurnDiffPanel
          key={turnDiff.version}
          turnId={completedTurnId}
          onOpenReviewer={previewReviewer}
          path={turnDiff.path}
          onClose={closeDrawer}
        />
      )}
      {visibleDrawer === "trace" && (
        <ProviderTracePanel
          key={`trace-${activeSessionId}-${traceFocusVersion}`}
          state={
            !activePrimarySession || activePrimarySession.hasHistory === false
              ? "no-turns"
              : activePrimarySession.failureCode === "authorization_denied"
                ? "missing"
                : activeReview === "failed"
                  ? "failed"
                  : "expanded"
          }
          onClose={closeDrawer}
        />
      )}
      {visibleDrawer === "tools" && (
        <ToolActivityPanel
          key={`tools-${activeSessionId}-${presentation.tools}`}
          state={presentation.tools}
          onClose={closeDrawer}
          focusRequest={toolFocusRequest}
        />
      )}
      {visibleDrawer === "terminal" && <TerminalPanel onClose={closeDrawer} />}
    </>
  );
  const renderWindow = (titlebar, keyboardHandlers = {}) => (
    <div
      ref={windowRef}
      className={`workspace-window ${ubuntu ? "is-ubuntu" : ""} ${effective.gutters ? "" : "is-compact-window"}`}
      {...keyboardHandlers}
    >
      {titlebar}
      <div className="workspace-window-body">
        {effective.gutters && (
          <aside className="workspace-gutter">
            <div>
              <IconButton
                icon="panel-left"
                label="Show sessions"
                active={navigation === "sessions"}
                onClick={() => setNavigation(navigation === "sessions" ? null : "sessions")}
              />
              <IconButton
                icon="files"
                label="Show explorer"
                active={navigation === "explorer"}
                onClick={() => setNavigation(navigation === "explorer" ? null : "explorer")}
              />
            </div>
            <div>
              {gitAvailable && (
                <IconButton
                  icon="git"
                  label="Show source control"
                  active={drawer === "git"}
                  onClick={() => toggleDrawer("git")}
                />
              )}
              <IconButton
                icon="tool"
                label="Show tool activity"
                active={drawer === "tools"}
                onClick={() => toggleDrawer("tools")}
              />
              <IconButton
                icon="activity"
                label="Show provider trace"
                active={drawer === "trace"}
                onClick={() => toggleDrawer("trace")}
              />
              <IconButton
                icon="terminal"
                label="Show terminal"
                active={drawer === "terminal"}
                onClick={() => toggleDrawer("terminal")}
              />
            </div>
          </aside>
        )}
        <div className="workspace-main-stack">
          {availableWidth <= reviewBreakpoint && isWaiting(activePrimarySession ?? {}) && (
            <button type="button" className="workspace-pending" onClick={() => showReview()}>
              <Icon name="message" size={14} />
              <strong>
                {activeReview === "question" ? "Answer required" : "Approval required"}
              </strong>
              <span>{activePrimarySession.title}</span>
              <b>Review</b>
              <Icon name="chevron-right" size={12} />
            </button>
          )}
          <div className={`workspace-main-row ${rightRegion === "preview" ? "is-preview" : ""}`}>
            <SessionPanel
              ref={sessionCommands}
              compact
              dialogsOnly={effective.navigation !== "sessions"}
              sessionList={sessionList}
              selectedModel={activePrimarySession ? selection.model : defaultModel}
              selectedSessionId={activeSessionId}
              onArchiveRequest={setArchiveRequest}
              onSelectSession={selectSession}
              onDeleteSession={deleteSession}
            />
            {effective.navigation === "explorer" && (
              <ExplorerPanel
                compact
                selectedFileId={activeFile?.id ?? ""}
                onFileSelect={(file) => selectContent(contentItemForFile(file))}
              />
            )}
            {activeFile ? (
              <EditorPanel compact file={activeFile} />
            ) : activeChild ? (
              <ChildSessionDetail
                child={activeChild}
                onBack={() => selectContent(contentItemForSession(activePrimarySession))}
              />
            ) : (
              <ConversationPanel
                compact
                key={`conversation-${activeSessionId}-${Boolean(activePrimarySession?.archived)}`}
                sessionId={activeSessionId}
                sessions={conversationSessions}
                onNewSession={() => sessionCommands.current?.create()}
                selection={selection}
                onSelectionChange={changeSelection}
                example={conversationExample}
                state={conversationState ?? presentation.conversation}
                onTurnActiveChange={conversationState ? undefined : changeTurn}
                onViewChanges={() => openTurnDiff()}
                onOpenToolActivity={showTool}
              />
            )}
            <WorkspaceLayer mode={review} name="Review" onClose={() => setLayer(null)}>
              <ReviewPanel
                compact
                key={`review-${activeSessionId}`}
                state={activeReview}
                failureCode={activePrimarySession?.failureCode}
                model={activePrimarySession?.model}
                usage={activePrimarySession?.usage}
                changes={activePrimarySession?.changes}
                todos={activePrimarySession?.todos}
                hasHistory={!!activePrimarySession && activePrimarySession.hasHistory !== false}
                fullControl={activePrimarySession?.fullControl}
                onDisableFullControl={() => updateActiveSession({ fullControl: false })}
                onQuestionResolved={() => updateActiveSession({ status: "running" })}
                onViewChanges={openTurnDiff}
                onInspectDeniedTool={() => showTool(completedTurnId, 0)}
                onInspectFailure={() => {
                  setTraceFocusVersion((version) => version + 1);
                  openDrawer("trace");
                }}
                initialChangesOpen={initialChangesOpen}
                onApprovalDecision={
                  onApprovalDecision ??
                  ((decision) => updateActiveSession(resolveApproval(decision)))
                }
              />
            </WorkspaceLayer>
            {effective.rightRegion === "children" && (
              <ChildSessionsPanel
                compact
                sessions={visibleChildSessions}
                selectedChildId={activeChild?.id}
                parentTitle={activePrimarySession?.title}
                onSelectChild={(child) => selectContent(contentItemForChildSession(child))}
              />
            )}
            {rightRegion === "preview" && browserUseEnabled && <BrowserPreviewPanel />}
          </div>
          {compactDrawer ? (
            <WorkspaceLayer name="Inspector" mode="overlay" onClose={closeDrawer}>
              {drawerContent}
            </WorkspaceLayer>
          ) : (
            drawerContent
          )}
        </div>
        {effective.gutters && (
          <aside className="workspace-gutter workspace-gutter-right">
            {browserUseEnabled && (
              <IconButton
                icon="computer"
                label="Show built-in browser"
                active={rightRegion === "preview"}
                onClick={() => {
                  setRightRegion(rightRegion === "preview" ? null : "preview");
                  setNavigation(null);
                  setActiveFile(null);
                  setActiveChild(null);
                }}
              />
            )}
            <IconButton
              icon="panel-right"
              label="Show review"
              active={review !== "hidden"}
              attention={
                activePrimarySession && isWaiting(activePrimarySession) && review === "hidden"
              }
              onClick={() => showReview(true)}
            />
            <IconButton
              icon="agent"
              label="Show child sessions"
              active={effective.rightRegion === "children"}
              attention={
                visibleChildSessions.some((child) => child.state === "approval") &&
                effective.rightRegion !== "children"
              }
              onClick={() => setRightRegion(rightRegion === "children" ? null : "children")}
            />
          </aside>
        )}
      </div>
      <WorkspaceFooter
        newProject={newProject}
        onOpenReview={!effective.gutters && activePrimarySession ? showReview : undefined}
        sessions={sessionList.items}
        gitAvailable={gitAvailable}
        showDetails={effective.gutters}
      >
        {statusbarContent}
      </WorkspaceFooter>
      <DialogWindowConfirmation
        open={Boolean(archiveRequest)}
        sessionTitle={archiveRequest?.session?.title}
        onCancel={() => setArchiveRequest(null)}
        onConfirm={() => {
          conversationSessions.clearDraft(archiveRequest.session.id);
          archiveRequest.confirm();
          setArchiveRequest(null);
        }}
      />
    </div>
  );
  return ubuntu ? (
    <NativeMenuSpecimen
      presentation="ubuntu"
      sessionContext={presentation.menu}
      selection={selection}
      onSelectionChange={changeSelection}
      gitAvailable={gitAvailable}
      browserUseEnabled={browserUseEnabled}
      renderPreview={({ menus, context, onCommand }) => (
        <WindowsMenuBar
          platform="ubuntu"
          isActive={windowActive}
          context={`${context}-${windowActive}`}
          menus={{
            ...menus,
            Navigate: menus.Navigate.map((item) => {
              if (!["Sessions", "Archived Sessions"].includes(item?.label)) return item;
              const list =
                item.label === "Sessions" ? sessionList.items : sessionList.archivedItems;
              return {
                ...item,
                children: list.length
                  ? list.map((session) => ({
                      label: session.title,
                      checked: session.id === activeSessionId,
                      radio: true,
                      action: () => selectSession(session),
                    }))
                  : [{ label: `No ${item.label}`, disabled: true }],
              };
            }),
            View: menus.View.map((item) =>
              item?.checked === undefined
                ? item
                : {
                    ...item,
                    checked: {
                      Sessions: navigation === "sessions",
                      Explorer: navigation === "explorer",
                      "Project Navigation": Boolean(navigation),
                      "Built-in Browser": rightRegion === "preview",
                      Review: rightRegion === "review",
                      "Child Sessions": rightRegion === "children",
                      "Source Control": drawer === "git",
                      "Provider Trace": drawer === "trace",
                      "Tool Activity": drawer === "tools",
                    }[item.label],
                  },
            ),
          }}
          onCommand={(item) => {
            onCommand(item);
            onTitlebarCommand?.(item.label);
            const destinations = { Sessions: "sessions", Explorer: "explorer" };
            const regions = {
              "Built-in Browser": "preview",
              Review: "review",
              "Child Sessions": "children",
            };
            const drawers = {
              "Source Control": "git",
              "Provider Trace": "trace",
              "Tool Activity": "tools",
            };
            if (item.radio) return;
            const sessionCommand = {
              "New Session…": "create",
              "Rename Session…": "rename",
              "Archive Session…": "archive",
              "Restore Archived Session…": "restore",
              "Delete Archived Session Permanently…": "delete",
            }[item.label];
            if (item.label === "Settings…") openDesktopSettings();
            else if (sessionCommand) sessionCommands.current?.[sessionCommand]();
            else if (item.label === "Focus Conversation" && activePrimarySession) {
              selectSession(activePrimarySession);
              focusInWindow(".workspace-composer textarea");
            } else if (item.label === "Stop Current Turn") changeTurn(false);
            else if (
              item.label === "Show Pending Approval" ||
              item.label === "Show Pending Question"
            ) {
              selectSession(activePrimarySession);
              showReview();
              focusInWindow(".workspace-approval-card, .workspace-question-card");
            } else if (destinations[item.label])
              setNavigation((value) =>
                value === destinations[item.label] ? null : destinations[item.label],
              );
            else if (item.label === "Project Navigation")
              setNavigation((value) => (value ? null : "sessions"));
            else if (item.label === "Review") showReview(true);
            else if (regions[item.label])
              setRightRegion((value) =>
                value === regions[item.label] ? null : regions[item.label],
              );
            else if (drawers[item.label]) toggleDrawer(drawers[item.label]);
            else if (item.label === "Minimize") onWindowMinimize?.();
            else if (item.label === "Zoom") onWindowMaximize?.();
            else if (item.label === "Close Window") onWindowClose?.();
          }}
          projectIdentity={
            <ProjectSwitcher
              projects={projectSwitcherProjects}
              interactive={interactiveProjects}
              initialOpen={false}
            />
          }
          currentContent={
            <ContentSwitcher
              currentItem={currentContent}
              items={recentItems}
              onSelect={selectContent}
            />
          }
          windowControls={
            <div className="ubuntu-menu-window-actions">
              <IconButton
                icon="settings"
                label="Open settings"
                onClick={() => {
                  openDesktopSettings();
                }}
              />
              <UbuntuWindowControls
                maximized={windowMaximized}
                isActive={windowActive}
                onMinimize={onWindowMinimize}
                onMaximize={onWindowMaximize}
                onClose={onWindowClose}
              />
            </div>
          }
          onTitleBarDoubleClick={(event) => {
            if (
              event.target === event.currentTarget ||
              event.target.matches(".windows-menu-region, .windows-menu-rest")
            )
              onWindowMaximize?.();
          }}
          renderWindow={renderWindow}
        />
      )}
    />
  ) : (
    renderWindow(
      <div className="workspace-titlebar">
        <TrafficLights />
        <ProjectSwitcher
          projects={projectSwitcherProjects}
          interactive={interactiveProjects}
          initialOpen={false}
        />
        <ContentSwitcher
          currentItem={currentContent}
          items={recentItems}
          onSelect={selectContent}
        />
        <div className="workspace-titlebar-actions">
          <IconButton
            icon="settings"
            label="Open settings"
            onClick={() => {
              openDesktopSettings();
            }}
          />
        </div>
      </div>,
    )
  );
}
