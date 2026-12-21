import { useState } from "react";
import { Icon } from "../../../../shared/Icon.jsx";

function formatContextTokens(value) {
  if (value == null) return "--";
  if (value >= 1_000_000) return `${Number((value / 1_000_000).toFixed(1))}m`;
  if (value >= 1_000) return `${Number((value / 1_000).toFixed(1))}k`;
  return `${value}`;
}

export function ContextUsage({ limit, input, output, cached }) {
  const [expanded, setExpanded] = useState(false);
  const percentage = input != null && limit > 0 ? Math.min(100, (input * 100) / limit) : null;
  const tone =
    percentage === null
      ? "unknown"
      : percentage >= 90
        ? "danger"
        : percentage >= 75
          ? "warning"
          : "normal";
  const valueLabel =
    percentage === null
      ? "Unavailable"
      : `${formatContextTokens(input)} / ${formatContextTokens(limit)} tokens`;

  return (
    <section className={`workspace-context-usage is-${tone}`} aria-label="Context window usage">
      <button
        type="button"
        className="workspace-context-usage-toggle"
        aria-expanded={expanded}
        onClick={() => setExpanded((open) => !open)}
      >
        <span>
          <small>CONTEXT WINDOW</small>
          <strong title={valueLabel}>{valueLabel}</strong>
        </span>
        <b>{percentage === null ? "--" : `${Math.round(percentage)}%`}</b>
        <Icon name="chevron-right" size={12} />
      </button>
      <div
        className="workspace-context-usage-bar"
        role="progressbar"
        aria-label="Context window used"
        aria-valuemin="0"
        aria-valuemax="100"
        aria-valuenow={Math.round(percentage ?? 0)}
        aria-valuetext={percentage === null ? "Unavailable" : undefined}
      >
        <span style={{ width: `${percentage ?? 0}%` }} />
      </div>
      {expanded && (
        <dl className="workspace-context-usage-details">
          <div>
            <dt>Input</dt>
            <dd>{formatContextTokens(input)}</dd>
          </div>
          <div>
            <dt>Output</dt>
            <dd>{formatContextTokens(output)}</dd>
          </div>
          <div>
            <dt>Cached</dt>
            <dd>{formatContextTokens(cached)}</dd>
          </div>
        </dl>
      )}
    </section>
  );
}
