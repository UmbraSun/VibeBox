import { useCallback, useEffect, useState } from "react";
import { usersApi, type CurrentUserResponse } from "@/api/usersApi";
import { useAuthStore } from "@/features/auth/store/authStore";

/** The signed-in user's profile with the account actions that change it. Actions throw on failure. */
export function useProfile() {
    const [user, setUser] = useState<CurrentUserResponse | null>(null);
    const setTokens = useAuthStore((state) => state.setTokens);

    useEffect(() => {
        let active = true;

        usersApi
            .getMe()
            .then((result) => {
                if (active) setUser(result);
            })
            .catch((error: unknown) => {
                // The header falls back to a generic label; the dialog reports action errors itself.
                console.warn("Unable to load the current user:", error);
            });

        return () => {
            active = false;
        };
    }, []);

    const updateDisplayName = useCallback(async (displayName: string) => {
        setUser(await usersApi.updateProfile(displayName));
    }, []);

    const uploadAvatar = useCallback(async (file: File) => {
        setUser(await usersApi.uploadAvatar(file));
    }, []);

    const removeAvatar = useCallback(async () => {
        setUser(await usersApi.removeAvatar());
    }, []);

    // Other sessions are signed out by the server; this one continues with the returned tokens.
    const changePassword = useCallback(
        async (currentPassword: string, newPassword: string) => {
            const tokens = await usersApi.changePassword(
                currentPassword,
                newPassword,
            );

            setTokens(tokens.accessToken, tokens.refreshToken);
        },
        [setTokens],
    );

    return {
        user,
        updateDisplayName,
        uploadAvatar,
        removeAvatar,
        changePassword,
    };
}

export type ProfileActions = ReturnType<typeof useProfile>;
