import { useEffect, useRef } from "react";
import { useRealtimeStore } from "@/features/realtime/messageHubConnection";

/**
 * Runs `callback` after every reconnect of the message hub that follows this component's mount,
 * for state that is loaded on mount and may have missed events while disconnected.
 */
export function useOnReconnect(callback: () => void) {
    const connectedVersion = useRealtimeStore((state) => state.connectedVersion);
    const mountedVersionRef = useRef(connectedVersion);
    const callbackRef = useRef(callback);

    useEffect(() => {
        callbackRef.current = callback;
    });

    useEffect(() => {
        // The first connection after a mount while offline also counts: the initial load may have failed.
        if (connectedVersion > mountedVersionRef.current) callbackRef.current();
    }, [connectedVersion]);
}
