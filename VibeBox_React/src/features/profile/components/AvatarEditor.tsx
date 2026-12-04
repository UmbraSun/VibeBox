import { useRef, useState, type ChangeEvent } from "react";
import type { CurrentUserResponse } from "@/api/usersApi";
import { getErrorMessage } from "@/features/messages/utils/errorUtils";
import { UserAvatar } from "@/features/profile/components/UserAvatar";

const MAX_AVATAR_BYTES = 2 * 1024 * 1024;
const ACCEPTED_TYPES = "image/png,image/jpeg,image/webp";

interface AvatarEditorProps {
    user: CurrentUserResponse;
    onUpload: (file: File) => Promise<void>;
    onRemove: () => Promise<void>;
}

export function AvatarEditor({ user, onUpload, onRemove }: AvatarEditorProps) {
    const inputRef = useRef<HTMLInputElement>(null);
    const [isBusy, setIsBusy] = useState(false);
    const [error, setError] = useState<string | null>(null);

    async function run(action: () => Promise<void>, fallback: string) {
        setIsBusy(true);
        setError(null);

        try {
            await action();
        } catch (requestError: unknown) {
            setError(getErrorMessage(requestError, fallback));
        } finally {
            setIsBusy(false);
        }
    }

    function handleFileChange(event: ChangeEvent<HTMLInputElement>) {
        const file = event.target.files?.[0];
        event.target.value = "";

        if (!file) return;

        if (file.size > MAX_AVATAR_BYTES) {
            setError("The image must be at most 2 MB.");
            return;
        }

        void run(() => onUpload(file), "Unable to upload the avatar.");
    }

    return (
        <section className="profile-section profile-avatar">
            <UserAvatar
                displayName={user.displayName}
                avatarId={user.avatarId}
                size="large"
            />

            <div className="profile-avatar__actions">
                <input
                    ref={inputRef}
                    type="file"
                    accept={ACCEPTED_TYPES}
                    hidden
                    onChange={handleFileChange}
                />

                <button
                    type="button"
                    className="profile-button"
                    disabled={isBusy}
                    onClick={() => inputRef.current?.click()}
                >
                    {isBusy ? "Saving..." : "Upload photo"}
                </button>

                {user.avatarId && (
                    <button
                        type="button"
                        className="profile-button profile-button--secondary"
                        disabled={isBusy}
                        onClick={() =>
                            void run(onRemove, "Unable to remove the avatar.")
                        }
                    >
                        Remove
                    </button>
                )}

                <p className="rooms-message">PNG, JPEG or WebP, up to 2 MB.</p>

                {error && (
                    <p className="form-error" role="alert">
                        {error}
                    </p>
                )}
            </div>
        </section>
    );
}
