import { useState, type FormEvent } from "react";
import { getErrorMessage } from "@/features/messages/utils/errorUtils";

const MAX_LENGTH = 64;

interface DisplayNameFormProps {
    displayName: string;
    mentionHandle: string;
    onSave: (displayName: string) => Promise<void>;
}

export function DisplayNameForm({
    displayName,
    mentionHandle,
    onSave,
}: DisplayNameFormProps) {
    const [value, setValue] = useState(displayName);
    const [isSaving, setIsSaving] = useState(false);
    const [error, setError] = useState<string | null>(null);
    const [saved, setSaved] = useState(false);

    const trimmed = value.trim();
    const canSave = trimmed.length > 0 && trimmed !== displayName && !isSaving;

    async function handleSubmit(event: FormEvent) {
        event.preventDefault();

        if (!canSave) return;

        setIsSaving(true);
        setError(null);
        setSaved(false);

        try {
            await onSave(trimmed);
            setSaved(true);
        } catch (requestError: unknown) {
            setError(getErrorMessage(requestError, "Unable to save the display name."));
        } finally {
            setIsSaving(false);
        }
    }

    return (
        <form className="auth-form profile-section" onSubmit={handleSubmit}>
            <label>
                Display name
                <input
                    value={value}
                    maxLength={MAX_LENGTH}
                    onChange={(event) => {
                        setValue(event.target.value);
                        setSaved(false);
                    }}
                />
            </label>

            <p className="rooms-message">
                Others mention you as <strong>@{mentionHandle}</strong>.
            </p>

            {error && (
                <p className="form-error" role="alert">
                    {error}
                </p>
            )}

            {saved && <p className="profile-success">Display name saved.</p>}

            <button type="submit" disabled={!canSave}>
                {isSaving ? "Saving..." : "Save name"}
            </button>
        </form>
    );
}
