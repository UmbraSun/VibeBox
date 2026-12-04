import { apiClient } from "@/api/apiClient";
import type { LoginResponse } from "@/api/authApi";

export interface UserSearchResponse {
    id: string;
    email: string;
    displayName: string;
    avatarId: string | null;
}

export interface CurrentUserResponse {
    id: string;
    email: string;
    displayName: string;
    avatarId: string | null;
    createdAtUtc: string;
}

export const usersApi = {
    /** Matches users by email or display name. */
    async search(query: string): Promise<UserSearchResponse[]> {
        const response = await apiClient.get<UserSearchResponse[]>(
            "/users/search",
            {
                params: { email: query },
            },
        );

        return response.data;
    },

    async getMe(): Promise<CurrentUserResponse> {
        const response = await apiClient.get<CurrentUserResponse>("/users/me");

        return response.data;
    },

    async updateProfile(displayName: string): Promise<CurrentUserResponse> {
        const response = await apiClient.put<CurrentUserResponse>(
            "/users/me/profile",
            { displayName },
        );

        return response.data;
    },

    async uploadAvatar(file: File): Promise<CurrentUserResponse> {
        const formData = new FormData();
        formData.append("file", file);

        const response = await apiClient.put<CurrentUserResponse>(
            "/users/me/avatar",
            formData,
        );

        return response.data;
    },

    async removeAvatar(): Promise<CurrentUserResponse> {
        const response = await apiClient.delete<CurrentUserResponse>(
            "/users/me/avatar",
        );

        return response.data;
    },

    /** Returns new tokens for this session; the server revokes all other sessions. */
    async changePassword(
        currentPassword: string,
        newPassword: string,
    ): Promise<LoginResponse> {
        const response = await apiClient.put<LoginResponse>(
            "/users/me/password",
            { currentPassword, newPassword },
        );

        return response.data;
    },
};
