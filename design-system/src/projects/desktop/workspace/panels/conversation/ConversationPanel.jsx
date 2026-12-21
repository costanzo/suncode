import { useCallback, useEffect, useRef, useState } from "react";
import { openDesktopSettings, usePreviewCredentials } from "../../../desktopPreview.js";
import { Button } from "../../../../../components/universal/button/index.js";
import {
  ModelDropdown,
  SingleDropdown,
} from "../../../../../components/universal/dropdown/index.js";
import { Modal } from "../../../../../components/universal/modal/index.js";
import "../../../../../components/universal/markdown/Markdown.css";

import { Icon } from "../../../../../shared/Icon.jsx";
import { ConversationAttachments } from "./ConversationAttachments.jsx";
import { useConversationSessions } from "./useConversationSessions.js";
import { CopyMessage, UserMessage } from "./UserMessage.jsx";
import { QueuedInputs } from "./QueuedInputs.jsx";

import { TurnChangeSummary } from "../../shared/TurnChangeSummary.jsx";
import {
  composerModel,
  modelSelection,
  conversationExamples,
  workspaceConversationExample,
  workspaceModelGroups,
} from "../../data/conversation.js";
import { completedTurnChanges } from "../../data/review.js";

export { useConversationSessions };

const activeStates = new Set([
  "content-updating",
  "content-thinking",
  "content-retrying",
  "live-tool-stream",
  "queued-input",
  "approval",
  "question",
]);

const createSampleAttachment = (name, title, detail) => {
  const svg = `<svg xmlns="http://www.w3.org/2000/svg" width="320" height="200" viewBox="0 0 320 200"><rect width="320" height="200" fill="#f2f3f5"/><rect x="18" y="18" width="284" height="164" rx="8" fill="#ffffff" stroke="#d6d9de"/><rect x="34" y="38" width="68" height="10" rx="3" fill="#23262b"/><rect x="34" y="62" width="112" height="8" rx="3" fill="#d6d9de"/><rect x="34" y="82" width="210" height="8" rx="3" fill="#e7e9ed"/><rect x="34" y="112" width="${title === "Workspace" ? 152 : 184}" height="28" rx="5" fill="#${title === "Workspace" ? "dfe3e8" : "eceef1"}"/><circle cx="270" cy="48" r="8" fill="#${detail}"/><text x="34" y="164" fill="#7d848e" font-family="Arial,sans-serif" font-size="10">${title}</text></svg>`;
  return {
    id: `sample-${name}`,
    name,
    type: "image/svg+xml",
    url: `data:image/svg+xml,${encodeURIComponent(svg)}`,
  };
};

export const sampleConversationAttachments = [
  createSampleAttachment("workspace-layout.svg", "Workspace", "626a73"),
  createSampleAttachment("settings-reference.svg", "Settings", "8a919b"),
];

export function ConversationPanel({
  compact = false,
  standalone = false,
  state = "content-waiting",
  initialAttachments = [],
  initialSentAttachments = [],
  sessions,
  sessionId,
  selection,
  onSelectionChange,
  onNewSession,
  onTurnActiveChange,
  initialQueuedSteering = null,
  initialQueuedMessages = null,
  initialQueueCollapsed = false,
  onViewChanges,
  onOpenToolActivity,
  example: customExample,
}) {
  const localSessions = useConversationSessions();
  const cache = sessions ?? localSessions;
  const [saved] = useState(() => cache.get(sessionId));
  const [historyState] = useState(saved?.historyState ?? state);
  const example =
    customExample ?? conversationExamples[historyState] ?? workspaceConversationExample;
  const [localSelection, setLocalSelection] = useState(() =>
    modelSelection(
      saved?.model ?? (state === "model-unavailable" ? "glm-5.2" : undefined),
      saved?.effort,
    ),
  );
  const { model, effort } = selection ?? localSelection;
  const changeSelection = onSelectionChange ?? setLocalSelection;
  usePreviewCredentials();
  const { configured, provider, providerId, vision, efforts } = composerModel(model);
  const [message, setMessage] = useState(
    saved?.message ??
      (state === "immersive-composer"
        ? "Please refactor the conversation layout into focused review states, preserve the existing attachment behavior, and keep the visual language aligned with Quiet Control Desk. I want the resulting specimen to stay calm even when the prompt is several paragraphs long.\n\nAlso add a clearer tool-inspection state so long-running commands can be observed without leaving the conversation surface."
        : state === "queued-input"
          ? "Change the report layout, then verify it with the existing tests."
          : ""),
  );
  const [attachments, setAttachments] = useState(saved?.attachments ?? initialAttachments);
  const [submittedMessages, setSubmittedMessages] = useState(saved?.submittedMessages ?? []);
  const [previewAttachment, setPreviewAttachment] = useState(null);
  const [composerExpanded, setComposerExpanded] = useState(false);
  const [queuedMessages, setQueuedMessages] = useState(
    saved?.queuedMessages ??
      initialQueuedMessages ??
      (state === "queued-input"
        ? [
            {
              id: "queued-1",
              mode: "followup",
              text: "Keep the composer available while the build is running.",
            },
            {
              id: "queued-2",
              mode: initialQueuedSteering ? "steering" : "followup",
              text: "Also preserve the queue if I edit the next instruction.",
              attachments: [sampleConversationAttachments[0]],
            },
          ]
        : []),
  );
  const [removedMessage, setRemovedMessage] = useState(saved?.removedMessage ?? null);
  const [undoPaused, setUndoPaused] = useState(false);
  useEffect(() => {
    if (!removedMessage || undoPaused) return;
    const timer = window.setTimeout(() => setRemovedMessage(null), 10000);
    return () => window.clearTimeout(timer);
  }, [removedMessage, undoPaused]);
  const [attachmentError, setAttachmentError] = useState("");
  const [queueCollapsed, setQueueCollapsed] = useState(
    saved?.queueCollapsed ?? initialQueueCollapsed,
  );
  const queueToggleRef = useRef(null);
  const composerRef = useRef(null);
  const [showScrollToBottom, setShowScrollToBottom] = useState(state === "scrolled-up");
  const conversationScrollRef = useRef(null);
  const attachmentInputRef = useRef(null);
  const modelPicker = useRef(null);
  const hasSession = state !== "no-session";
  const hasInitialHistory = historyState !== "new-session";
  const archived = state === "archived";
  const [localActive, setLocalActive] = useState(activeStates.has(state));
  const turnActive = onTurnActiveChange ? activeStates.has(state) : localActive;
  const setTurnActive = onTurnActiveChange ?? setLocalActive;
  const initialTurnActive = turnActive && !submittedMessages.length;
  const hasFinalResponse = !activeStates.has(historyState) && Boolean(example.response);
  const thinking = initialTurnActive && state === "content-thinking";
  const retrying = initialTurnActive && state === "content-retrying";
  const activeTool =
    initialTurnActive && ["content-updating", "live-tool-stream", "queued-input"].includes(state)
      ? example.tools?.find((tool) => tool.tone === "running")
      : null;

  useEffect(() => {
    if (!hasSession) return;
    cache.save(sessionId, {
      historyState,
      model,
      effort,
      message,
      attachments,
      submittedMessages,
      queuedMessages,
      removedMessage,
      queueCollapsed,
    });
  }, [
    cache,
    sessionId,
    hasSession,
    historyState,
    model,
    effort,
    message,
    attachments,
    submittedMessages,
    queuedMessages,
    removedMessage,
    queueCollapsed,
  ]);

  useEffect(() => {
    if (standalone || saved || historyState !== "new-session") return;
    const frame = window.requestAnimationFrame(() => composerRef.current?.focus());
    return () => window.cancelAnimationFrame(frame);
  }, [historyState, saved, standalone]);

  useEffect(() => {
    if (!turnActive) {
      // Unconsumed steering becomes a follow-up when its turn ends.
      setQueuedMessages((messages) =>
        messages.some((item) => item.mode === "steering")
          ? messages.map((item) => ({ ...item, mode: "followup" }))
          : messages,
      );
    }
  }, [turnActive]);

  useEffect(() => {
    if (archived) {
      setMessage("");
      setAttachments([]);
      setComposerExpanded(false);
    }
  }, [archived]);

  const [retrySeconds, setRetrySeconds] = useState(58);
  useEffect(() => {
    if (!retrying) return undefined;
    const deadline = performance.now() + 58000;
    setRetrySeconds(58);
    const timer = window.setInterval(() => {
      const remaining = Math.max(0, Math.ceil((deadline - performance.now()) / 1000));
      setRetrySeconds(remaining);
      if (remaining === 0) window.clearInterval(timer);
    }, 1000);
    return () => window.clearInterval(timer);
  }, [retrying]);
  const hasDraft = Boolean(message.trim() || attachments.length);
  const canSend = configured && hasDraft;
  const canAttach = configured && vision && attachments.length < 3;
  const showStop = turnActive && !hasDraft;
  const sendLabel = turnActive ? "Queue follow-up" : "Send message";
  const submitLabel = showStop ? "Stop turn" : sendLabel;
  const selectModel = (next) => {
    changeSelection(modelSelection(next, effort));
    setAttachmentError("");
  };
  const focusComposer = () => window.requestAnimationFrame(() => composerRef.current?.focus());
  const closeExpanded = useCallback(() => setComposerExpanded(false), []);
  const scrollToBottom = () => {
    conversationScrollRef.current?.scrollTo({
      top: conversationScrollRef.current.scrollHeight,
      behavior: "smooth",
    });
    setShowScrollToBottom(false);
  };
  const toggleQueueCollapsed = () => {
    const history = conversationScrollRef.current;
    const wasFollowing =
      history && history.scrollHeight - history.clientHeight - history.scrollTop <= 32;
    setQueueCollapsed((current) => !current);
    window.requestAnimationFrame(() => {
      if (wasFollowing) {
        history.scrollTo({ top: history.scrollHeight, behavior: "instant" });
        setShowScrollToBottom(false);
      }
      queueToggleRef.current?.focus();
    });
  };
  const addImages = (files) => {
    if (!canAttach) return;
    const valid = files.filter(
      (file) => file.type.startsWith("image/") && file.size <= 20 * 1024 * 1024,
    );
    const available = Math.max(0, 3 - attachments.length);
    const selected = valid.slice(0, available).map((file) => {
      const url = URL.createObjectURL(file);
      return { id: crypto.randomUUID(), name: file.name, type: file.type, url };
    });
    setAttachments((current) => [...current, ...selected]);
    setAttachmentError(
      valid.length !== files.length
        ? "Choose image files up to 20 MiB each."
        : valid.length > available
          ? "Maximum 3 images per message. Extra images were not added."
          : "",
    );
  };
  const sendMessage = () => {
    if (!canSend) return;
    if (!turnActive && attachments.length && !vision) {
      setAttachmentError("Selected model does not support image input.");
      return;
    }
    closeExpanded();
    const submitted = { id: crypto.randomUUID(), text: message.trim(), attachments };
    if (turnActive) {
      setQueuedMessages((current) => [...current, { ...submitted, mode: "followup" }]);
    } else {
      setSubmittedMessages((current) => [...current, submitted]);
      setTurnActive(true);
      window.requestAnimationFrame(scrollToBottom);
    }
    setMessage("");
    setAttachments([]);
    setAttachmentError("");
    focusComposer();
  };
  const takeBackQueuedMessage = (queued) => {
    const savedDraft = hasDraft
      ? { id: crypto.randomUUID(), mode: "followup", text: message, attachments }
      : null;
    setQueuedMessages((current) =>
      current.flatMap((item) =>
        item.id === queued.id ? (savedDraft ? [savedDraft] : []) : [item],
      ),
    );
    setMessage(queued.text);
    setAttachments(queued.attachments ?? []);
    setAttachmentError("");
    focusComposer();
  };
  const removeQueuedMessage = (queued) => {
    setUndoPaused(false);
    setRemovedMessage({
      message: queued,
      position: queuedMessages.findIndex((item) => item.id === queued.id),
    });
    setQueuedMessages((current) => current.filter((item) => item.id !== queued.id));
  };
  const undoRemove = () => {
    setUndoPaused(false);
    focusComposer();
    setQueuedMessages((current) => {
      const next = [...current];
      next.splice(
        Math.min(removedMessage.position, next.length),
        0,
        turnActive ? removedMessage.message : { ...removedMessage.message, mode: "followup" },
      );
      return next;
    });
    setRemovedMessage(null);
  };
  const steerQueuedMessage = (queued) => {
    setQueuedMessages((current) =>
      current.map((item) => (item.id === queued.id ? { ...item, mode: "steering" } : item)),
    );
  };
  const handleComposerKeyDown = (event) => {
    if (!canSend || event.nativeEvent.isComposing || event.key !== "Enter" || event.shiftKey)
      return;
    event.preventDefault();
    sendMessage();
  };
  return (
    <section
      className={`workspace-conversation ${compact ? "is-compact" : ""} ${standalone ? "is-standalone" : ""} workspace-conversation-${state}`}
    >
      {!hasSession && (
        <div className="workspace-conversation-empty">
          <Icon name="panel-left" size={24} />
          <strong>No session selected</strong>
          <span>Create or select a session to start a conversation.</span>
          {onNewSession && (
            <Button variant="primary" onClick={onNewSession}>
              Create session
            </Button>
          )}
        </div>
      )}
      {hasSession && (
        <div
          ref={conversationScrollRef}
          className="workspace-conversation-scroll"
          onScroll={(event) => {
            const element = event.currentTarget;
            setShowScrollToBottom(
              element.scrollHeight - element.clientHeight - element.scrollTop > 32,
            );
          }}
        >
          {hasInitialHistory && (
            <>
              <UserMessage
                text={example.prompt}
                attachments={initialSentAttachments}
                onPreview={setPreviewAttachment}
              />
              {state === "intermediate-assistant" && (
                <div className="workspace-message workspace-message-assistant workspace-message-assistant-intermediate">
                  <p>
                    Let me confirm the module types and dependency relationships before I summarize
                    the project structure.
                  </p>
                </div>
              )}
              {!hasFinalResponse && example.progress && (
                <div className="workspace-message workspace-message-assistant workspace-message-assistant-intermediate">
                  <p>{example.progress}</p>
                </div>
              )}
              {activeTool && (
                <div className="workspace-current-tool">
                  <div className="workspace-assistant-duration">Working for 18s</div>
                  <button
                    type="button"
                    className="workspace-active-tool"
                    title="View in Tool activity"
                    aria-label={`View ${activeTool.title} in Tool activity`}
                    onClick={() =>
                      onOpenToolActivity
                        ? onOpenToolActivity(
                            activeTool.turnId ?? "0198e82c",
                            activeTool.toolIndex ?? 1,
                          )
                        : (window.location.hash = "/projects/desktop/workspace/tool-activity")
                    }
                  >
                    <span>{activeTool.title}</span>
                    <small>Running</small>
                    <Icon name="chevron-right" size={12} />
                  </button>
                </div>
              )}
              {hasFinalResponse && (
                <div className="workspace-message workspace-message-assistant">
                  <div className="workspace-assistant-duration">Worked for 42s</div>
                  <div className="markdown">
                    {example.responseContent ?? <p>{example.response}</p>}
                  </div>
                  <div className="workspace-message-footer">
                    <div className="workspace-message-actions">
                      <CopyMessage text={example.response} label="response" />
                      <time
                        className="workspace-message-completed-time"
                        dateTime="2026-09-12T14:32:18+08:00"
                        title="Completed at 14:32"
                      >
                        14:32
                      </time>
                    </div>
                    <TurnChangeSummary
                      {...(example.changes === undefined ? completedTurnChanges : example.changes)}
                      onViewChanges={onViewChanges}
                    />
                  </div>
                </div>
              )}
            </>
          )}
          {submittedMessages.map((submitted) => (
            <UserMessage key={submitted.id} {...submitted} onPreview={setPreviewAttachment} />
          ))}
          {retrying && (
            <div className="workspace-retry-indicator" role="status">
              {retrySeconds > 0
                ? `Retrying request in ${retrySeconds}s · retry 1 of 2`
                : "Waiting for retry to start · retry 1 of 2"}
            </div>
          )}
          {thinking && (
            <div
              className="workspace-thinking-indicator"
              role="status"
              aria-label="Assistant is thinking"
            >
              <span>Thinking</span>
            </div>
          )}
          {turnActive && !thinking && !retrying && (
            <div
              className="workspace-running-indicator"
              role="status"
              aria-label="Agent is working"
            >
              <i />
              <i />
              <i />
            </div>
          )}
        </div>
      )}
      {hasSession && !archived && (
        <div className="workspace-composer-dock">
          {showScrollToBottom && (
            <button
              type="button"
              className="workspace-scroll-to-bottom"
              onClick={scrollToBottom}
              aria-label="Scroll to bottom"
              title="Scroll to bottom"
            >
              <Icon name="arrow-down" size={14} />
            </button>
          )}
          <QueuedInputs
            messages={queuedMessages}
            onEdit={takeBackQueuedMessage}
            onRemove={removeQueuedMessage}
            canSteer={turnActive}
            onSteer={steerQueuedMessage}
            collapsed={queueCollapsed}
            onToggleCollapsed={toggleQueueCollapsed}
            toggleButtonRef={queueToggleRef}
          />
          {removedMessage && (
            <div
              className="workspace-undo-remove"
              role="status"
              onPointerEnter={() => setUndoPaused(true)}
              onPointerLeave={(event) => {
                if (!event.currentTarget.contains(document.activeElement)) setUndoPaused(false);
              }}
              onFocus={() => setUndoPaused(true)}
              onBlur={() => setUndoPaused(false)}
            >
              <span>Message removed</span>
              <button type="button" onClick={undoRemove} title="Restore queued message">
                Undo
              </button>
            </div>
          )}
          <ConversationAttachments
            attachments={attachments}
            onPreview={setPreviewAttachment}
            onRemove={(id) => {
              setAttachments((current) => current.filter((item) => item.id !== id));
              setAttachmentError("");
            }}
          />
          <div className={`workspace-composer ${configured ? "" : "is-model-unavailable"}`}>
            {attachmentError && (
              <p className="workspace-attachment-error" role="alert">
                {attachmentError}
              </p>
            )}
            {!configured && (
              <div className="workspace-composer-status" role="status">
                <span>{provider} requires an API key.</span>
                <button type="button" onClick={() => openDesktopSettings({ providerId })}>
                  Configure API key
                </button>
                <button type="button" onClick={() => modelPicker.current?.click()}>
                  Switch model
                </button>
              </div>
            )}
            <textarea
              value={message}
              onChange={(event) => setMessage(event.target.value)}
              ref={composerRef}
              onKeyDown={handleComposerKeyDown}
              placeholder={
                !configured
                  ? ""
                  : turnActive
                    ? "Add a follow-up while SunCode works"
                    : "Ask SunCode to work on this project"
              }
              aria-label="Message SunCode"
              disabled={!configured}
              onPaste={(event) => {
                const images = Array.from(event.clipboardData.files).filter((file) =>
                  file.type.startsWith("image/"),
                );
                if (!canAttach || !images.length) return;
                event.preventDefault();
                addImages(images);
              }}
            />
            <div className="workspace-composer-footer">
              <div className="workspace-composer-actions">
                <button
                  type="button"
                  className="workspace-attach"
                  aria-label="Add image attachment"
                  title="Add image (requires a model with image input)"
                  disabled={!canAttach}
                  onClick={() => attachmentInputRef.current?.click()}
                >
                  <Icon name="plus" size={14} />
                </button>
                <button
                  type="button"
                  className="workspace-expand-composer"
                  aria-label="Open expanded composer"
                  title="Open expanded composer"
                  onClick={() => setComposerExpanded(true)}
                  disabled={!configured}
                >
                  <Icon name="expand" size={13} />
                </button>
              </div>
              <input
                ref={attachmentInputRef}
                className="workspace-attachment-input"
                type="file"
                accept="image/*"
                multiple
                tabIndex={-1}
                onChange={(event) => {
                  addImages(Array.from(event.target.files));
                  event.target.value = "";
                }}
              />
              {turnActive && hasDraft && (
                <button
                  type="button"
                  className="workspace-draft-stop"
                  aria-label="Stop turn"
                  title="Stop turn and keep draft"
                  onClick={() => setTurnActive(false)}
                >
                  <Icon name="stop" size={14} />
                  <span>Stop</span>
                </button>
              )}
              <div className="workspace-composer-options">
                <div className="workspace-composer-settings">
                  <ModelDropdown
                    triggerRef={modelPicker}
                    groups={workspaceModelGroups}
                    value={model}
                    onChange={selectModel}
                    ariaLabel="Choose model"
                    className="workspace-model-dropdown"
                  />
                  <fieldset disabled={!configured || !efforts.length}>
                    <SingleDropdown
                      options={efforts.length ? efforts : [""]}
                      value={effort}
                      onChange={(value) => changeSelection({ model, effort: value })}
                      ariaLabel="Reasoning effort"
                      className="workspace-reasoning-dropdown"
                    />
                  </fieldset>
                </div>
                <Button
                  variant={showStop ? "danger" : "primary"}
                  className="workspace-send"
                  icon={showStop ? "stop" : "arrow-up"}
                  aria-label={submitLabel}
                  title={submitLabel}
                  disabled={!showStop && !canSend}
                  onClick={showStop ? () => setTurnActive(false) : sendMessage}
                />
              </div>
            </div>
          </div>
        </div>
      )}
      <Modal
        open={Boolean(previewAttachment)}
        title={previewAttachment?.name ?? "Image preview"}
        onClose={() => setPreviewAttachment(null)}
        className="workspace-image-modal"
      >
        <div className="workspace-image-preview">
          {previewAttachment && <img src={previewAttachment.url} alt={previewAttachment.name} />}
        </div>
      </Modal>
      <Modal
        open={composerExpanded}
        onClose={closeExpanded}
        className="workspace-composer-modal"
        hideTitle
        ariaLabel="Expanded composer"
        hideClose
        actions={
          <>
            {turnActive && (
              <button
                type="button"
                className="btn workspace-draft-stop"
                onClick={() => setTurnActive(false)}
              >
                <Icon name="stop" size={14} /> Stop turn
              </button>
            )}
            <button type="button" className="btn" onClick={closeExpanded}>
              Close
            </button>
            <button
              type="button"
              className="btn btn-primary"
              disabled={!canSend || (!turnActive && !vision && attachments.length > 0)}
              onClick={sendMessage}
            >
              {sendLabel}
            </button>
          </>
        }
      >
        <div className="workspace-composer-modal-content">
          <textarea
            data-dialog-initial-focus
            value={message}
            onChange={(event) => setMessage(event.target.value)}
            aria-label="Expanded message composer"
          />
          <div className="workspace-composer-modal-footer" aria-live="polite">
            {message.length} characters
            {!configured && (
              <span> · Configure {provider} in Settings or switch model to send.</span>
            )}
            {configured && !turnActive && !vision && attachments.length > 0 && (
              <span> · Switch to a model with image support or remove the images to send.</span>
            )}
          </div>
        </div>
      </Modal>
    </section>
  );
}
