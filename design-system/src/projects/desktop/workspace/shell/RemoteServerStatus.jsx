/** Footer status for a configured Remote Server connection. */
export function RemoteServerStatus({
  configured = false,
  connected = false,
  connecting = false,
  showDetails = true,
}) {
  if (!configured) return null;

  const state = connected ? "connected" : connecting ? "connecting" : "disconnected";
  const label = `Remote ${state}`;

  return (
    <span
      className={`workspace-remote-server-status is-${state}`}
      role="status"
      aria-label={label}
      title={label}
    >
      <i aria-hidden="true" />
      {showDetails && <code>{label}</code>}
    </span>
  );
}
