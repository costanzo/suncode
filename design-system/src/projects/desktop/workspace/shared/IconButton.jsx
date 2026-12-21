import { Icon } from "../../../../shared/Icon.jsx";

export function IconButton({
  icon,
  label,
  active = false,
  attention = false,
  onClick,
  disabled = false,
}) {
  return (
    <button
      type="button"
      className={`workspace-icon-button ${active ? "is-active" : ""} ${attention ? "has-attention" : ""}`}
      aria-label={label}
      title={label}
      aria-description={attention ? "Waiting for your input" : undefined}
      aria-pressed={active}
      onClick={onClick}
      disabled={disabled}
    >
      <Icon name={icon} size={15} />
    </button>
  );
}
