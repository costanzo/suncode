import { useCallback, useEffect, useRef, useState } from "react";
import { Modal } from "../../../../../components/universal/modal/index.js";
import { Icon } from "../../../../../shared/Icon.jsx";
import { ConversationAttachments } from "./ConversationAttachments.jsx";

export function CopyMessage({ text, label }) {
  const [copied, setCopied] = useState(false);
  const timer = useRef(null);
  useEffect(() => () => window.clearTimeout(timer.current), []);
  const copy = async () => {
    await navigator.clipboard.writeText(text);
    setCopied(true);
    window.clearTimeout(timer.current);
    timer.current = window.setTimeout(() => setCopied(false), 1400);
  };

  return (
    <button
      type="button"
      className={`workspace-copy ${copied ? "is-copied" : ""}`}
      aria-label={copied ? `Copied ${label}` : `Copy ${label}`}
      title={copied ? "Copied" : `Copy ${label}`}
      onClick={copy}
      data-dialog-initial-focus
    >
      <Icon name={copied ? "check" : "copy"} size={13} />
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
