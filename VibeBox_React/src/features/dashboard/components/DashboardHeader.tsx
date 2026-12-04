import { useCallback, useState } from "react";
import type { NavigationTarget } from "@/features/dashboard/types/navigation";
import { NotificationBell } from "@/features/notifications/components/NotificationBell";
import { ProfileDialog } from "@/features/profile/components/ProfileDialog";
import { UserAvatar } from "@/features/profile/components/UserAvatar";
import { useProfile } from "@/features/profile/hooks/useProfile";
import { SearchBox } from "@/features/search/components/SearchBox";

interface DashboardHeaderProps {
    onLogout: () => void;
    onNavigate: (target: NavigationTarget) => void;
}

export function DashboardHeader({
    onLogout,
    onNavigate,
}: DashboardHeaderProps) {
    const profile = useProfile();
    const [isProfileOpen, setIsProfileOpen] = useState(false);
    const closeProfile = useCallback(() => setIsProfileOpen(false), []);

    return (
        <header className="dashboard-header">
            <span className="brand">VibeBox</span>

            <SearchBox onOpen={onNavigate} />

            <div className="dashboard-header__actions">
                <NotificationBell onOpenNotification={onNavigate} />

                {profile.user && (
                    <button
                        type="button"
                        className="profile-trigger"
                        onClick={() => setIsProfileOpen(true)}
                    >
                        <UserAvatar
                            displayName={profile.user.displayName}
                            avatarId={profile.user.avatarId}
                            size="small"
                        />
                        <span>{profile.user.displayName}</span>
                    </button>
                )}

                <button
                    type="button"
                    className="secondary-button"
                    onClick={onLogout}
                >
                    Sign out
                </button>
            </div>

            {isProfileOpen && profile.user && (
                <ProfileDialog
                    user={profile.user}
                    actions={profile}
                    onClose={closeProfile}
                />
            )}
        </header>
    );
}
