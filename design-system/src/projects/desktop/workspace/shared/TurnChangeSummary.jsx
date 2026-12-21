import { Icon } from "../../../../shared/Icon.jsx";

export function TurnChangeSummary({ added = 0, edited = 0, deleted = 0, onViewChanges }) {
  if (added + edited + deleted === 0) return null;
  const stats = [
    ["added", added, "is-added"],
    ["edited", edited, "is-edited"],
  ];
  if (deleted > 0) stats.push(["deleted", deleted, "is-deleted"]);
  const description = stats
    .map(([label, count]) => `${count} ${count === 1 ? "file" : "files"} ${label}`)
    .join(", ");
  const content = (
    <>
      <span className="workspace-turn-summary-heading">
        <Icon name="check" size={12} />
        <strong>Changes</strong>
      </span>
      <span className="workspace-turn-summary-stats">
        {stats.map(([label, count, tone]) => (
          <span key={label} className={`workspace-turn-summary-stat ${tone}`}>
            <b>{count}</b>
            <small>{label}</small>
          </span>
        ))}
      </span>
    </>
  );
  if (!onViewChanges) {
    return (
      <div
        className="workspace-turn-summary"
        role="status"
        aria-label={`Turn complete: ${description}`}
      >
        {content}
      </div>
    );
  }
  return (
    <button
      type="button"
      className="workspace-turn-summary is-actionable"
      aria-label={`View changes from this turn: ${description}`}
      title="View turn changes"
      onClick={onViewChanges}
    >
      {content}
    </button>
  );
}
