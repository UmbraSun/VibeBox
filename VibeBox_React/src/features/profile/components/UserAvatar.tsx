import { useState } from "react";

interface UserAvatarProps {
    displayName: string;
    avatarId?: string | null;
    size?: "small" | "medium" | "large";
}

export function getAvatarUrl(avatarId: string): string {
    return `${import.meta.env.VITE_API_BASE_URL}/avatars/${avatarId}`;
}

function getInitials(displayName: string): string {
    const initials = displayName
        .trim()
        .split(/\s+/)
        .slice(0, 2)
        .map((part) => part[0]?.toUpperCase() ?? "")
        .join("");

    return initials || "?";
}

/** Shows the user's avatar image, or their initials when there is none or it fails to load. */
export function UserAvatar({
    displayName,
    avatarId,
    size = "medium",
}: UserAvatarProps) {
    const [failedAvatarId, setFailedAvatarId] = useState<string | null>(null);
    const className = `user-avatar user-avatar--${size}`;

    if (avatarId && avatarId !== failedAvatarId) {
        return (
            <img
                className={className}
                src={getAvatarUrl(avatarId)}
                alt=""
                loading="lazy"
                onError={() => setFailedAvatarId(avatarId)}
            />
        );
    }

    return (
        <span className={className} aria-hidden="true">
            {getInitials(displayName)}
        </span>
    );
}
