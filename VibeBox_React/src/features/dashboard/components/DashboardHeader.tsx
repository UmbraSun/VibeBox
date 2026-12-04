import type { NotificationResponse } from "@/api/notificationsApi";
import { NotificationBell } from "@/features/notifications/components/NotificationBell";

interface DashboardHeaderProps {
    onLogout: () => void;
    onOpenNotification: (notification: NotificationResponse) => void;
}

export function DashboardHeader({
    onLogout,
    onOpenNotification,
}: DashboardHeaderProps) {
    return (
        <header className="dashboard-header">
            <span className="brand">VibeBox</span>

            <div className="dashboard-header__actions">
                <NotificationBell onOpenNotification={onOpenNotification} />

                <button
                    type="button"
                    className="secondary-button"
                    onClick={onLogout}
                >
                    Sign out
                </button>
            </div>
        </header>
    );
}
