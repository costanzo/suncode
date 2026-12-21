import { useLayoutEffect, useRef } from "react";
import { IconButton } from "../shared/IconButton.jsx";

// Keep the same panel mounted as the project window resizes. In particular, a
// partially answered question belongs to the session, not to a layout mode.
export function WorkspaceLayer({ mode, name, onClose, children }) {
  const container = useRef(null);
  const overlay = mode === "overlay";
  useLayoutEffect(() => {
    if (!overlay) return;
    const element = container.current;
    const prior = document.activeElement;
    const projectWindow = element.closest(".workspace-window");
    const target =
      element.querySelector(".workspace-approval-card, .workspace-question-card") ??
      element.querySelector(".workspace-tool-detail-heading, .workspace-trace-error h4") ??
      element.querySelector("button:not(:disabled)");
    target?.focus({ preventScroll: true });
    target?.scrollIntoView({ block: "nearest" });
    return () => {
      // A resolved request removes its banner. Return to the persistent Review
      // control if the original trigger is no longer on screen.
      const trigger =
        prior?.isConnected &&
        prior !== document.body &&
        !element.contains(prior) &&
        prior.getClientRects().length
          ? prior
          : projectWindow?.querySelector(
              '.workspace-footer-review, button[aria-label="Show review"]',
            );
      trigger?.focus({ preventScroll: true });
    };
  }, [overlay]);

  const handleKey = (event) => {
    if (!overlay || !container.current.contains(event.target) || event.defaultPrevented) return;
    if (event.key === "Escape") {
      event.preventDefault();
      event.stopPropagation();
      onClose();
    }
    if (event.key !== "Tab") return;
    const buttons = [
      ...container.current.querySelectorAll("button, input, textarea, select, [href], [tabindex]"),
    ].filter(
      (item) => item.tabIndex >= 0 && !item.matches(":disabled") && item.getClientRects().length,
    );
    if (!buttons.length) return;
    const index = buttons.indexOf(document.activeElement);
    if (event.shiftKey ? index <= 0 : index === buttons.length - 1) {
      event.preventDefault();
      (event.shiftKey ? buttons.at(-1) : buttons[0]).focus();
    }
  };

  return (
    <div
      ref={container}
      className={`workspace-layer is-${mode}`}
      role={overlay ? "dialog" : undefined}
      aria-modal={overlay || undefined}
      aria-label={overlay ? name : undefined}
      onKeyDown={handleKey}
      onMouseDown={(event) => {
        if (overlay && event.target === event.currentTarget) onClose();
      }}
    >
      <div className="workspace-layer-content">
        {overlay && name === "Review" && (
          <div className="workspace-layer-header">
            <strong>Review</strong>
            <IconButton label="Close review" icon="close" onClick={onClose} />
          </div>
        )}
        {children}
      </div>
    </div>
  );
}
