import { useEffect, useId, useRef, useState } from "react";
import { Button } from "../../../../../components/universal/button/index.js";
import { Icon } from "../../../../../shared/Icon.jsx";
import { singleQuestion } from "../../data/questions.js";
import {
  completedTurnChangeSet,
  completedTurnId as turnId,
  currentTurnTodos,
} from "../../data/review.js";
import { ContextUsage } from "../../shared/ContextUsage.jsx";
import { displayChangePath } from "../../shared/changePath.js";
import { QuestionCard } from "./QuestionCard.jsx";

const sampleModel = "gpt-5.6-sol";
// Match the sample provider trace and the model catalog's auto-compaction limit.
const sampleUsage = { input: 18_420, output: 1_284, cached: 12_160 };
const sampleLimit = 1_032_192;
const headers = {
  idle: ["No active process", "Agent is idle"],
  running: ["1 active process", "Agent running"],
  compacting: ["Compacting context", "Compacting conversation context"],
  approval: ["Awaiting approval", "Waiting for approval"],
  question: ["Awaiting answer", "Waiting for your answer"],
  denied: ["Turn stopped", "Approval denied"],
  cancelled: ["Turn stopped", "Stopped by user"],
  failed: ["Turn stopped", "Turn failed"],
};

function latestActivity(hasData, changes, todos) {
  if (hasData && changes.length) return "Running a shell command";
  if (hasData && todos.length) return "Todo list updated";
  return "No tool activity yet";
}

function ApprovalCard({ onDecision }) {
  const scopeId = useId();
  return (
    <div
      className="workspace-approval-card"
      tabIndex={-1}
      role="group"
      aria-label="Approval required"
    >
      <strong>Run a shell command</strong>
      <code>vite build</code>
      <div className="workspace-approval-directory">
        <span>Working directory</span>
        <code>design-system</code>
      </div>
      <div className="workspace-approval-actions">
        <Button variant="primary" size="sm" onClick={() => onDecision("allow-once")}>
          Allow once
        </Button>
        <Button variant="danger" size="sm" onClick={() => onDecision("deny")}>
          Deny
        </Button>
      </div>
      <div className="workspace-session-approval">
        <p id={scopeId}>
          Full Control runs this command and lets the agent edit project files, run commands and
          access the network without asking again in this session. Browser access and computer input
          still need approval. Turn it off in Review.
        </p>
        <Button size="sm" aria-describedby={scopeId} onClick={() => onDecision("allow-session")}>
          Enable Full Control for session
        </Button>
      </div>
    </div>
  );
}

function TurnChanges({ changes, running, initialChangesOpen, onViewChanges }) {
  const [expanded, setExpanded] = useState(initialChangesOpen);
  const added = changes.filter((change) => change.status === "A").length;
  const deleted = changes.filter((change) => change.status === "D").length;
  const edited = changes.length - added - deleted;
  return (
    <div className="workspace-turn-changes">
      <button
        type="button"
        className="workspace-turn-changes-summary"
        aria-expanded={expanded}
        onClick={() => setExpanded((open) => !open)}
      >
        <span className="workspace-turn-changes-summary-title">
          <Icon name="chevron-right" size={12} />
          <strong>Changes</strong>
          <small>
            {changes.length} {changes.length === 1 ? "file" : "files"}
          </small>
        </span>
        <span className="workspace-turn-changes-summary-meta">
          <small className="is-added">{added} added</small>
          <small className="is-edited">{edited} edited</small>
          {deleted > 0 && <small className="is-deleted">{deleted} deleted</small>}
          {running && <small className="is-live">LIVE</small>}
        </span>
      </button>
      {expanded && (
        <div className="workspace-turn-changes-list">
          {changes.map((change) => (
            <button
              key={change.path}
              type="button"
              className="workspace-turn-change"
              title={change.path}
              aria-label={change.path}
              onClick={() => onViewChanges(change.path)}
            >
              <b className={`workspace-change-status is-${change.kind}`}>{change.status}</b>
              <code>
                <bdi dir="ltr">{displayChangePath(change.path, changes)}</bdi>
              </code>
              <small>{change.binary ? "BIN" : `+${change.additions} -${change.deletions}`}</small>
            </button>
          ))}
        </div>
      )}
    </div>
  );
}

function TurnFailure({
  failureCode,
  failureKind,
  onInspectFailure,
  onInspectDeniedTool,
  onInspectFailedTool,
  inspectingFailure,
}) {
  if (failureCode === "authorization_denied") {
    return (
      <div className="workspace-denied-card">
        <strong>Approval denied</strong>
        <span>The command did not run. This turn has stopped.</span>
        {onInspectDeniedTool && (
          <Button size="sm" onClick={() => onInspectDeniedTool()}>
            View denied tool
          </Button>
        )}
      </div>
    );
  }
  if (failureKind === "tool" || failureKind === "network") {
    const tool = failureKind === "tool";
    return (
      <div className="workspace-failure-card workspace-failure-explanation">
        <strong>{tool ? "Tool execution failed" : "Network unavailable"}</strong>
        <span>
          {tool
            ? "The agent couldn’t find manifest.json. Check the requested file path in Tool activity."
            : "Check your internet connection, then send your message again when you’re back online."}
        </span>
        {tool && onInspectFailedTool && (
          <Button size="sm" onClick={onInspectFailedTool}>
            View failed tool
          </Button>
        )}
      </div>
    );
  }
  const reason = failureCode || "OpenAI request transport failed. Connection reset by peer";
  return (
    <div className="workspace-failure-card">
      <button
        type="button"
        className="workspace-failure-summary"
        onClick={() => onInspectFailure(failureCode ? "missing" : "failed")}
        disabled={inspectingFailure}
        aria-busy={inspectingFailure}
      >
        <strong>{failureCode ? "Turn failed" : "Provider request failed"}</strong>
        {!failureCode && <span>OpenAI · {sampleModel}</span>}
        <span className="workspace-failure-reason" title={reason}>
          {reason}
        </span>
        <span className="workspace-failure-link">
          {inspectingFailure ? "Loading request details…" : "View request details"}
          <Icon name="chevron-right" size={12} />
        </span>
      </button>
      <dl>
        <div>
          <dt>Turn</dt>
          <dd>
            <code>{turnId}</code>
          </dd>
        </div>
      </dl>
    </div>
  );
}

const todoLabels = {
  completed: "Completed",
  "in-progress": "In progress",
  pending: "Pending",
  cancelled: "Cancelled",
};

function TodoCard({ todos }) {
  return (
    <div className="workspace-todo-card">
      <div>
        <span>TODO</span>
        <small>
          {todos.length} {todos.length === 1 ? "item" : "items"}
        </small>
      </div>
      {todos.map((todo) => (
        <p
          key={todo.content}
          className={`workspace-todo-item is-${todo.status}`}
          title={todoLabels[todo.status]}
          aria-description={todoLabels[todo.status]}
        >
          <span className="workspace-todo-marker">
            <Icon name={todo.icon} size={13} />
          </span>
          <span>{todo.content}</span>
        </p>
      ))}
    </div>
  );
}

export function ReviewPanel({
  compact = false,
  standalone = false,
  state: requestedState = "approval",
  model = sampleModel,
  hasHistory = true,
  fullControl = false,
  onDisableFullControl,
  questions = singleQuestion,
  questionOutcome = "success",
  pendingWithoutTurn = false,
  onQuestionResolved,
  initialChangesOpen = false,
  onApprovalDecision,
  onViewChanges,
  onInspectFailure,
  onInspectDeniedTool,
  onInspectFailedTool,
  failureKind = "provider",
  failureCode,
  usage = model === sampleModel && (requestedState !== "failed" || failureCode)
    ? sampleUsage
    : null,
  inspectingFailure = false,
  todos,
  changes,
}) {
  const [questionResolution, setQuestionResolution] = useState(null);
  const headingRef = useRef(null);
  const state = requestedState === "question" && questionResolution ? "running" : requestedState;
  useEffect(() => setQuestionResolution(null), [requestedState, questions]);
  const previousState = useRef(state);
  useEffect(() => {
    if (
      previousState.current !== state &&
      ["approval", "question"].includes(previousState.current)
    ) {
      headingRef.current?.focus({ preventScroll: true });
      headingRef.current?.scrollIntoView({ block: "nearest" });
    }
    previousState.current = state;
  }, [state]);
  const noSession = state === "no-session";
  const waiting = state === "approval" || state === "question";
  const running = state === "running" || state === "running-no-changes";
  const idle = noSession || ["idle", "completed", "interrupted"].includes(state);
  const denied = state === "failed" && failureCode === "authorization_denied";
  const tone = denied ? "denied" : running ? "running" : idle ? "idle" : state;
  const [heading, status] = headers[tone];
  const hasData = !noSession && hasHistory;
  const turnChanges = changes ?? (state === "running-no-changes" ? [] : completedTurnChangeSet);
  const turnTodos = todos ?? currentTurnTodos;
  const hasTurnSummary = hasData && (turnChanges.length > 0 || turnTodos.length > 0);
  return (
    <aside
      className={`workspace-panel workspace-review ${compact ? "is-compact" : ""} ${standalone ? "is-standalone" : ""}`}
      aria-label="Review"
    >
      <div className={`workspace-review-heading is-${tone}`}>
        <h2 ref={headingRef} tabIndex={-1} aria-live="polite">
          {idle && hasTurnSummary ? "Latest turn" : heading}
        </h2>
        <i role="status" aria-label={status} title={status} />
      </div>
      {idle && !hasTurnSummary && (
        <div className="workspace-review-empty">
          <Icon name="activity" size={22} />
          <span>
            {noSession
              ? "Select a session to review its activity."
              : "Send a message to start a turn."}
          </span>
        </div>
      )}
      {fullControl && !noSession && (
        <div className="workspace-full-control">
          <strong>Full Control enabled</strong>
          <Button size="sm" variant="danger" onClick={onDisableFullControl}>
            Turn off
          </Button>
        </div>
      )}
      {state === "approval" && <ApprovalCard onDecision={onApprovalDecision} />}
      {state === "cancelled" && (
        <div className="workspace-review-empty">
          <Icon name="activity" size={22} />
          <span>You stopped this turn. Send another message to continue.</span>
        </div>
      )}
      {state === "question" && (
        <QuestionCard
          questions={questions}
          outcome={questionOutcome}
          onResolved={(message) => {
            setQuestionResolution(message);
            onQuestionResolved?.(message);
          }}
        />
      )}
      {state === "failed" && (
        <TurnFailure
          failureCode={failureCode}
          failureKind={failureKind}
          onInspectFailure={onInspectFailure}
          onInspectDeniedTool={onInspectDeniedTool}
          onInspectFailedTool={onInspectFailedTool}
          inspectingFailure={inspectingFailure}
        />
      )}
      {(running || (waiting && !pendingWithoutTurn)) && (
        <div className="workspace-process-card">
          <strong>
            {waiting ? "Turn paused" : latestActivity(hasData, turnChanges, turnTodos)}
          </strong>
          <span title={model}>
            {model}
            {hasData && ` · Turn ${turnId}`}
          </span>
        </div>
      )}
      {hasData && turnChanges.length > 0 && (
        <TurnChanges
          changes={turnChanges}
          running={running}
          initialChangesOpen={initialChangesOpen}
          onViewChanges={onViewChanges}
        />
      )}
      {hasData && turnTodos.length > 0 && <TodoCard todos={turnTodos} />}
      {!noSession && (
        <ContextUsage
          key={model}
          limit={model === sampleModel ? sampleLimit : null}
          {...(hasData ? usage : null)}
        />
      )}
    </aside>
  );
}
