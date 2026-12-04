import { useState, type FormEvent } from "react";
import { getErrorMessage } from "@/features/messages/utils/errorUtils";

const MIN_LENGTH = 8;

interface PasswordFormProps {
    onChangePassword: (currentPassword: string, newPassword: string) => Promise<void>;
}

export function PasswordForm({ onChangePassword }: PasswordFormProps) {
    const [currentPassword, setCurrentPassword] = useState("");
    const [newPassword, setNewPassword] = useState("");
    const [confirmation, setConfirmation] = useState("");
    const [isSaving, setIsSaving] = useState(false);
    const [error, setError] = useState<string | null>(null);
    const [saved, setSaved] = useState(false);

    async function handleSubmit(event: FormEvent) {
        event.preventDefault();
        setSaved(false);

        if (newPassword.length < MIN_LENGTH) {
            setError(`The new password must be at least ${MIN_LENGTH} characters.`);
            return;
        }

        if (newPassword !== confirmation) {
            setError("The new passwords do not match.");
            return;
        }

        setIsSaving(true);
        setError(null);

        try {
            await onChangePassword(currentPassword, newPassword);
            setCurrentPassword("");
            setNewPassword("");
            setConfirmation("");
            setSaved(true);
        } catch (requestError: unknown) {
            setError(getErrorMessage(requestError, "Unable to change the password."));
        } finally {
            setIsSaving(false);
        }
    }

    return (
        <form className="auth-form profile-section" onSubmit={handleSubmit}>
            <h3>Change password</h3>

            <label>
                Current password
                <input
                    type="password"
                    autoComplete="current-password"
                    value={currentPassword}
                    onChange={(event) => setCurrentPassword(event.target.value)}
                    required
                />
            </label>

            <label>
                New password
                <input
                    type="password"
                    autoComplete="new-password"
                    value={newPassword}
                    onChange={(event) => setNewPassword(event.target.value)}
                    required
                />
            </label>

            <label>
                Confirm new password
                <input
                    type="password"
                    autoComplete="new-password"
                    value={confirmation}
                    onChange={(event) => setConfirmation(event.target.value)}
                    required
                />
            </label>

            {error && (
                <p className="form-error" role="alert">
                    {error}
                </p>
            )}

            {saved && (
                <p className="profile-success">
                    Password changed. Your other sessions have been signed out.
                </p>
            )}

            <button type="submit" disabled={isSaving}>
                {isSaving ? "Saving..." : "Change password"}
            </button>
        </form>
    );
}
