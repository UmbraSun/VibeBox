import { useRealtimeStore, type RealtimeStatus } from "@/features/realtime/messageHubConnection";

const LABELS: Record<RealtimeStatus, string> = {
    connected: "Connected",
    connecting: "Connecting…",
    reconnecting: "Reconnecting…",
    offline: "Offline — retrying",
};

/** Live state of the shared realtime connection. */
export function ConnectionStatusBadge() {
    const status = useRealtimeStore((state) => state.status);

    return (
        <span className={`participant-count connection-status connection-status--${status}`} role="status">
            {LABELS[status]}
        </span>
    );
}
