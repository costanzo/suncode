import { useCallback, useState } from "react";
import { Modal } from "../../../../../components/universal/modal/index.js";
import { useCopyFeedback } from "../../../../../shared/useCopyFeedback.js";
import { Icon } from "../../../../../shared/Icon.jsx";
import { ConversationAttachments } from "./ConversationAttachments.jsx";

export function CopyMessage({ text, label }) {
  const { status, copy } = useCopyFeedback();
  const copied = status === "copied";
  const failed = status === "failed";
  const title = failed ? "Copy failed" : copied ? "Copied" : `Copy ${label}`;
  return (
    <button
      type="button"
      className={`workspace-copy is-${status}`}
      aria-label={copied ? `Copied ${label}` : title}
      title={title}
      onClick={() => copy(text)}
      data-dialog-initial-focus
    >
      <Icon name={failed ? "warning" : copied ? "check" : "copy"} size={13} />
    </button>
  );
}

export function UserMessage({ text = "", attachments, onPreview }) {
  const [open, setOpen] = useState(false);
  const close = useCallback(() => setOpen(false), []);
  const lines = text.split(/\r?\n/);
  const long = text.length > 340 || lines.length > 5;
  return (
    <>
      <div className="workspace-message workspace-message-user">
        <ConversationAttachments attachments={attachments} onPreview={onPreview} />
        {long ? (
          <>
            <p className="workspace-message-overflow-content">
              {lines.slice(0, 5).join("\n").slice(0, 340).trimEnd()}...
            </p>
            <button
              type="button"
              className="workspace-message-view-more"
              onClick={() => setOpen(true)}
              title="View full message"
            >
              View more
            </button>
          </>
        ) : (
          text && <p>{text}</p>
        )}
      </div>
      {long && (
        <Modal
          open={open}
          title="Message"
          className="workspace-overflow-message-modal"
          onClose={close}
          actions={
            <button type="button" className="btn" onClick={close}>
              Close
            </button>
          }
        >
          <div className="workspace-overflow-message-modal-content">
            <div className="workspace-overflow-message-modal-body">{text}</div>
            <div className="workspace-overflow-message-modal-footer">
              <CopyMessage text={text} label="message" />
              {text.length} characters
            </div>
          </div>
        </Modal>
      )}
    </>
  );
}
