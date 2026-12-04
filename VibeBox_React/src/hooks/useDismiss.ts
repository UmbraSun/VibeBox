import { useEffect, type RefObject } from "react";

/** While active, calls `onDismiss` on Escape or on a pointer press outside `containerRef`. */
export function useDismiss(
    containerRef: RefObject<HTMLElement | null>,
    isActive: boolean,
    onDismiss: () => void,
) {
    useEffect(() => {
        if (!isActive) return;

        function handlePointerDown(event: PointerEvent) {
            if (!containerRef.current?.contains(event.target as Node)) {
                onDismiss();
            }
        }

        function handleKeyDown(event: KeyboardEvent) {
            if (event.key === "Escape") {
                onDismiss();
            }
        }

        document.addEventListener("pointerdown", handlePointerDown);
        document.addEventListener("keydown", handleKeyDown);

        return () => {
            document.removeEventListener("pointerdown", handlePointerDown);
            document.removeEventListener("keydown", handleKeyDown);
        };
    }, [containerRef, isActive, onDismiss]);
}
