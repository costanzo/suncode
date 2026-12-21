import { useEffect, useRef, useState } from "react";
import { Button } from "../../../../../components/universal/button/index.js";
import { Icon } from "../../../../../shared/Icon.jsx";
import { singleQuestion } from "../../data/questions.js";
import {
  completedTurnChangeSet,
  completedTurnId as turnId,
  currentTurnTodos,
} from "../../data/review.js";
import { ContextUsage } from "../../shared/ContextUsage.jsx";
import { QuestionCard } from "./QuestionCard.jsx";

const sampleModel = "gpt-5.6-sol";
// Match the sample provider trace and the model catalog's auto-compaction limit.
const sampleUsage = { input: 18_420, output: 1_284, cached: 12_160 };
const sampleLimit = 1_032_192;
const headers = {
  idle: ["No active process", "Agent is idle"],
  running: ["1 active process", "Agent running"],
  compacting: ["Compacting context", "Compacting conversation context"],
  approval: ["Awaiting input", "Waiting for approval"],
  question: ["Awaiting input", "The agent is waiting for your answer"],
  failed: ["Turn stopped", "Turn failed"],
};

function latestActivity(state, hasData, changes, todos) {
  if (state === "approval") return "Approval required for bash";
  if (state === "question") return "Waiting for an answer";
  if (hasData && changes.length) return "Command output · stdout";
  if (hasData && todos.length) return "Todo list updated";
  return "No tool activity yet";
}

function ApprovalCard({ onDecision }) {
  return (
    <div
      className="workspace-approval-card"
      tabIndex={-1}
      role="group"
      aria-label="Approval required"
    >
      <div>
        <div>
          <strong>Approval required</strong>
          <span>Run a shell command</span>
        </div>
        <b>REVIEW</b>
      </div>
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
      <Button
        size="sm"
        className="workspace-session-approval"
        onClick={() => onDecision("allow-session")}
      >
        Allow for session
      </Button>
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
          <strong>CHANGES</strong>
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
              <code>{change.path}</code>
              <small>{change.binary ? "BIN" : `+${change.additions} -${change.deletions}`}</small>
            </button>
          ))}
        </div>
      )}
    </div>
  );
}

function TurnFailure({ failureCode, onInspectFailure, inspectingFailure }) {
  const reason = failureCode || "OpenAI request transport failed. Connection reset by peer";
  return (
    <div className="workspace-failure-card">
      <div>
        <span>TURN STOPPED</span>
        <b>FAILED</b>
      </div>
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
        <small>{todos.length} items</small>
      </div>
      {todos.map((todo) => (
        <p
          key={todo.content}
          className={`workspace-todo-item is-${todo.status}`}
          title={todoLabels[todo.status]}
          aria-description={todoLabels[todo.status]}
        >
          <span className="workspace-todo-marker">
            <Icon name={todo.icon} size={11} />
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
  useEffect(() => {
    if (questionResolution) headingRef.current?.focus();
  }, [questionResolution]);
  const noSession = state === "no-session";
  const waiting = state === "approval" || state === "question";
  // A pending request can still belong to an active turn. The header follows the turn.
  const running =
    state === "running" || state === "running-no-changes" || (waiting && !pendingWithoutTurn);
  const idle = noSession || ["idle", "completed", "cancelled", "interrupted"].includes(state);
  const tone = running ? "running" : idle ? "idle" : state;
  const [heading, status] = headers[tone];
  const hasData = !noSession && hasHistory;
  const turnChanges = changes ?? (state === "running-no-changes" ? [] : completedTurnChangeSet);
  const turnTodos = todos ?? currentTurnTodos;
  return (
    <aside
      className={`workspace-panel workspace-review ${compact ? "is-compact" : ""} ${standalone ? "is-standalone" : ""}`}
      aria-label="Review"
    >
      <div className={`workspace-review-heading is-${tone}`}>
        <h2 ref={headingRef} tabIndex={-1}>
          {heading}
        </h2>
        <i role="status" aria-label={status} title={status} />
      </div>
      {!noSession && (
        <ContextUsage
          key={model}
          limit={model === sampleModel ? sampleLimit : null}
          {...(hasData ? usage : null)}
        />
      )}
      {idle && (
        <div className="workspace-review-empty">
          <Icon name="activity" size={22} />
          <strong>Agent is idle</strong>
          <span>Start a turn from the conversation composer.</span>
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
      {waiting && (
        <>
          <div className="workspace-review-divider" />
          <span className="workspace-label">REVIEW QUEUE</span>
          {state === "approval" ? (
            <ApprovalCard onDecision={onApprovalDecision} />
          ) : (
            <QuestionCard
              questions={questions}
              outcome={questionOutcome}
              onResolved={(message) => {
                setQuestionResolution(message);
                onQuestionResolved?.(message);
              }}
            />
          )}
        </>
      )}
      {hasData && turnChanges.length > 0 && (
        <TurnChanges
          changes={turnChanges}
          running={running}
          initialChangesOpen={initialChangesOpen}
          onViewChanges={onViewChanges}
        />
      )}
      {running && (
        <div className="workspace-process-card">
          <div>
            <i />
            <strong>Agent loop</strong>
            <small>Running</small>
          </div>
          {hasData && <code>Turn&nbsp; {turnId}</code>}
          <span>Model&nbsp; {model}</span>
          <span>{latestActivity(state, hasData, turnChanges, turnTodos)}</span>
        </div>
      )}
      {state === "failed" && (
        <TurnFailure
          failureCode={failureCode}
          onInspectFailure={onInspectFailure}
          inspectingFailure={inspectingFailure}
        />
      )}
      {hasData && turnTodos.length > 0 && <TodoCard todos={turnTodos} />}
    </aside>
  );
}
