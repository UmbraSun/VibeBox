import { useEffect } from "react";
import type { CurrentUserResponse } from "@/api/usersApi";
import type { ProfileActions } from "@/features/profile/hooks/useProfile";
import { AvatarEditor } from "@/features/profile/components/AvatarEditor";
import { DisplayNameForm } from "@/features/profile/components/DisplayNameForm";
import { PasswordForm } from "@/features/profile/components/PasswordForm";

interface ProfileDialogProps {
    user: CurrentUserResponse;
    actions: ProfileActions;
    onClose: () => void;
}

export function ProfileDialog({ user, actions, onClose }: ProfileDialogProps) {
    useEffect(() => {
        function handleKeyDown(event: KeyboardEvent) {
            if (event.key === "Escape") onClose();
        }

        document.addEventListener("keydown", handleKeyDown);

        return () => document.removeEventListener("keydown", handleKeyDown);
    }, [onClose]);

    return (
        <div className="profile-overlay" onMouseDown={onClose}>
            <div
                className="profile-dialog"
                role="dialog"
                aria-modal="true"
                aria-labelledby="profile-dialog-title"
                onMouseDown={(event) => event.stopPropagation()}
            >
                <div className="profile-dialog__header">
                    <div>
                        <h2 id="profile-dialog-title">Profile</h2>
                        <p className="rooms-message">{user.email}</p>
                    </div>

                    <button
                        type="button"
                        className="profile-dialog__close"
                        aria-label="Close"
                        onClick={onClose}
                    >
                        ×
                    </button>
                </div>

                <AvatarEditor
                    user={user}
                    onUpload={actions.uploadAvatar}
                    onRemove={actions.removeAvatar}
                />

                <DisplayNameForm
                    displayName={user.displayName}
                    mentionHandle={user.email.split("@")[0]}
                    onSave={actions.updateDisplayName}
                />

                <PasswordForm onChangePassword={actions.changePassword} />
            </div>
        </div>
    );
}
