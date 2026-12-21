import { useEffect, useRef, useState } from "react";

async function copyText(text) {
  if (navigator.clipboard?.writeText) {
    try {
      await navigator.clipboard.writeText(text);
      return;
    } catch {}
  }

  const textArea = document.createElement("textarea");
  textArea.value = text;
  textArea.setAttribute("readonly", "");
  textArea.setAttribute("aria-hidden", "true");
  textArea.style.position = "fixed";
  textArea.style.opacity = "0";
  const trigger = document.activeElement;
  document.body.appendChild(textArea);
  textArea.focus();
  textArea.select();

  let copied = false;
  try {
    copied = document.execCommand("copy");
  } finally {
    textArea.remove();
    trigger?.focus({ preventScroll: true });
  }

  if (!copied) {
    throw new Error("Copy command failed");
  }
}

export function useCopyFeedback() {
  const [status, setStatus] = useState("idle");
  const timer = useRef(null);
  const version = useRef(0);
  useEffect(
    () => () => {
      version.current++;
      window.clearTimeout(timer.current);
    },
    [],
  );

  async function copy(text) {
    const attempt = ++version.current;
    let result;
    try {
      await copyText(text);
      result = "copied";
    } catch {
      result = "failed";
    }
    if (attempt !== version.current) return;
    setStatus(result);
    window.clearTimeout(timer.current);
    timer.current = window.setTimeout(() => setStatus("idle"), 1600);
  }

  return { status, copy };
}
