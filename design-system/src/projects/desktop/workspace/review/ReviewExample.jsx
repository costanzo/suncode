import { useEffect, useRef, useState } from "react";
import { Button } from "../../../../components/universal/button/index.js";
import { ProviderTracePanel } from "../panels/provider-trace/ProviderTracePanel.jsx";
import { ReviewPanel } from "../panels/review/index.js";
import { TurnDiffPanel } from "../panels/source-control/index.js";
import { ToolActivityPanel } from "../panels/tool-activity/index.js";
import { completedTurnId } from "../data/review.js";
import { resolveApproval } from "../shell/workspacePresentation.js";

export function ReviewExample({ state, fullControl = false, ...props }) {
  const [session, setSession] = useState({ status: state, fullControl });
  const [drawer, setDrawer] = useState(null);
  const details = useRef(null);
  const opener = useRef(null);

  useEffect(() => {
    if (!drawer || drawer.kind === "failed" || drawer.kind === "tool") return;
    details.current?.focus({ preventScroll: true });
    details.current?.scrollIntoView({ block: "nearest" });
  }, [drawer]);

  function open(kind, options) {
    opener.current = document.activeElement;
    setDrawer((previous) => ({ kind, ...options, version: (previous?.version ?? 0) + 1 }));
  }

  function close() {
    setDrawer(null);
    opener.current?.focus();
  }

  return (
    <>
      <ReviewPanel
        {...props}
        standalone
        state={session.status}
        fullControl={session.fullControl}
        failureCode={session.failureCode ?? props.failureCode}
        onApprovalDecision={(decision) => setSession(resolveApproval(decision))}
        onDisableFullControl={() => setSession({ ...session, fullControl: false })}
        onQuestionResolved={() => setSession({ ...session, status: "running" })}
        onViewChanges={(path) => open("turn", { path })}
        onInspectFailure={open}
        onInspectDeniedTool={() => open("tool", { state: "denied" })}
        onInspectFailedTool={() => open("tool", { state: "failed" })}
      />
      {(session.status !== state || (fullControl && !session.fullControl)) && (
        <Button
          size="sm"
          className="workspace-review-reset"
          onClick={() => {
            setSession({ status: state, fullControl });
            setDrawer(null);
          }}
        >
          Reset example
        </Button>
      )}
      {drawer && (
        <div
          key={drawer.version}
          className="workspace-failure-specimen workspace-review-detail"
          tabIndex={-1}
          ref={details}
        >
          {drawer.kind === "turn" ? (
            <TurnDiffPanel standalone path={drawer.path} onClose={close} />
          ) : drawer.kind === "tool" ? (
            <ToolActivityPanel
              standalone
              state={drawer.state}
              focusRequest={{ turnId: completedTurnId, toolIndex: 0 }}
              onClose={close}
            />
          ) : (
            <ProviderTracePanel standalone state={drawer.kind} onClose={close} />
          )}
        </div>
      )}
    </>
  );
}
