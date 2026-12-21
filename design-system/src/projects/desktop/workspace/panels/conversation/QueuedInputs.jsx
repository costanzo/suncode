import { useId, useState } from "react";
import { Icon } from "../../../../../shared/Icon.jsx";

function QueuedMessage({ queued, position, canSteer, onSteer, onEdit, onRemove }) {
  const textId = useId();
  const [expanded, setExpanded] = useState(false);
  const { text = "", attachments = [], mode } = queued;
  const steering = mode === "steering";
  const longText = text.length > 140 || text.split("\n").length > 3;

  return (
    <li>
      <span className="workspace-queue-position" aria-hidden="true">
        {position}
      </span>
      <div className="workspace-queue-content">
        <p id={textId} className={`workspace-queue-text ${expanded ? "is-expanded" : ""}`}>
          {longText && !expanded ? `${text.slice(0, 140).trimEnd()}...` : text}
        </p>
        <small>{steering ? "Steering · Next model request" : "Follow-up · After this turn"}</small>
        {longText && (
          <button
            type="button"
            className="workspace-queue-text-toggle"
            aria-expanded={expanded}
            aria-controls={textId}
            aria-label={`${expanded ? "Collapse" : "Expand"} queued message ${position} text`}
            onClick={() => setExpanded((current) => !current)}
          >
            {expanded ? "Show less" : "Show more"}
          </button>
        )}
        {attachments.length > 0 && (
          <div className="workspace-queue-images">
            {attachments.map(({ id, name, url }) => (
              <img key={id} src={url} title={name} alt={name} />
            ))}
          </div>
        )}
      </div>
      <div className="workspace-queue-actions">
        <div>
          <button
            type="button"
            className="workspace-queue-steer"
            disabled={!canSteer || steering}
            onClick={() => onSteer(queued)}
            title="Include at the next model request"
          >
            {steering ? "Steering queued" : "Steer now"}
          </button>
          <button
            type="button"
            onClick={() => onEdit(queued)}
            aria-label={`Take back and edit queued message ${position}`}
            title="Take back and edit"
          >
            <Icon name="edit" size={12} />
          </button>
          <button
            type="button"
            onClick={() => onRemove(queued)}
            aria-label={`Remove queued message ${position}`}
            title="Remove from queue"
          >
            <Icon name="close" size={12} />
          </button>
        </div>
        {attachments.length > 0 && (
          <small>
            {attachments.length} attached image{attachments.length === 1 ? "" : "s"}
          </small>
        )}
      </div>
    </li>
  );
}

export function QueuedInputs({
  messages,
  onUndo,
  onEdit,
  onRemove,
  canSteer,
  onSteer,
  collapsed,
  onToggleCollapsed,
  toggleButtonRef,
}) {
  if (!messages.length) return null;
  const collapseLabel = collapsed ? "Expand queued messages" : "Collapse queued messages";
  return (
    <section className="workspace-queued-inputs" aria-label="Queued messages">
      <header>
        <span>
          <Icon name="message" size={12} /> <strong>Up next</strong> {messages.length}
          <small>After this turn</small>
        </span>
        <span>
          {onUndo && (
            <button type="button" title="Undo remove" onClick={onUndo}>
              Undo
            </button>
          )}
          <button
            ref={toggleButtonRef}
            type="button"
            onClick={onToggleCollapsed}
            aria-label={collapseLabel}
            aria-expanded={!collapsed}
            title={collapseLabel}
          >
            <Icon name={collapsed ? "arrow-up" : "arrow-down"} size={12} />
          </button>
        </span>
      </header>
      <ol hidden={collapsed}>
        {messages.map((queued, index) => (
          <QueuedMessage
            key={queued.id}
            queued={queued}
            position={index + 1}
            canSteer={canSteer}
            onSteer={onSteer}
            onEdit={onEdit}
            onRemove={onRemove}
          />
        ))}
      </ol>
    </section>
  );
}
