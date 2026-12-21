import { useEffect, useState } from "react";

function imageUrls({ attachments, submittedMessages, queuedMessages, removedMessage }) {
  const images = [
    ...attachments,
    ...submittedMessages.flatMap((message) => message.attachments ?? []),
    ...queuedMessages.flatMap((message) => message.attachments ?? []),
    ...(removedMessage?.message.attachments ?? []),
  ];
  return new Set(images.map(({ url }) => url).filter((url) => url.startsWith("blob:")));
}

// The window owns the snapshots so switching sessions or opening another panel
// cannot transfer the current draft or dispose images that still belong to it.
export function useConversationSessions() {
  const [sessions] = useState(() => {
    const entries = new Map();
    return {
      get: (id) => entries.get(id),
      save(id, snapshot) {
        const previous = entries.get(id);
        const imagesChanged =
          !previous ||
          previous.attachments !== snapshot.attachments ||
          previous.submittedMessages !== snapshot.submittedMessages ||
          previous.queuedMessages !== snapshot.queuedMessages ||
          previous.removedMessage !== snapshot.removedMessage;
        const urls = imagesChanged ? imageUrls(snapshot) : previous.urls;
        if (imagesChanged) {
          previous?.urls.forEach((url) => {
            if (!urls.has(url)) URL.revokeObjectURL(url);
          });
        }
        entries.set(id, { ...snapshot, urls });
      },
      clearDraft(id) {
        const saved = entries.get(id);
        if (saved) this.save(id, { ...saved, message: "", attachments: [] });
      },
      delete(id) {
        entries.get(id)?.urls.forEach((url) => URL.revokeObjectURL(url));
        entries.delete(id);
      },
      clear() {
        for (const id of entries.keys()) this.delete(id);
      },
    };
  });
  useEffect(() => () => sessions.clear(), [sessions]);
  return sessions;
}
