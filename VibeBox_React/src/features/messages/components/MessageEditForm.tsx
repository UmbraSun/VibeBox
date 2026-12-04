import { useState, type FormEvent, type KeyboardEvent } from "react";

interface MessageEditFormProps {
    initialContent: string;
    /** Text may be cleared only when the message keeps its attachments. */
    allowEmpty: boolean;
    onSave: (content: string) => Promise<void>;
    onCancel: () => void;
}

export function MessageEditForm({
    initialContent,
    allowEmpty,
    onSave,
    onCancel,
}: MessageEditFormProps) {
    const [draft, setDraft] = useState(initialContent);
    const [isSaving, setIsSaving] = useState(false);

    const content = draft.trim();
    const canSave = !isSaving && (allowEmpty || content.length > 0);

    async function save() {
        if (!canSave) return;

        if (content === initialContent.trim()) {
            onCancel();
            return;
        }

        setIsSaving(true);

        try {
            await onSave(content);
        } catch {
            // The error is shown by the chat; keep the editor open so the draft is not lost.
            setIsSaving(false);
        }
    }

    function handleSubmit(event: FormEvent) {
        event.preventDefault();
        void save();
    }

    function handleKeyDown(event: KeyboardEvent<HTMLTextAreaElement>) {
        if (event.key === "Escape") {
            event.preventDefault();
            onCancel();
        } else if (event.key === "Enter" && !event.shiftKey) {
            event.preventDefault();
            void save();
        }
    }

    return (
        <form className="channel-chat-edit-form" onSubmit={handleSubmit}>
            <textarea
                value={draft}
                onChange={(event) => setDraft(event.target.value)}
                onKeyDown={handleKeyDown}
                maxLength={4000}
                rows={3}
                disabled={isSaving}
                aria-label="Edit message"
                autoFocus
            />

            <div className="channel-chat-edit-actions">
                <span>Enter to save · Esc to cancel</span>

                <button type="button" onClick={onCancel} disabled={isSaving}>
                    Cancel
                </button>

                <button type="submit" disabled={!canSave}>
                    {isSaving ? "Saving..." : "Save"}
                </button>
            </div>
        </form>
    );
}
