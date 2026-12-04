import axios from "axios";

/** Readable message for a failed request: the server's `message`/`error` field, else the fallback. */
export function getErrorMessage(
    error: unknown,
    fallback: string,
): string {
    if (axios.isAxiosError(error)) {
        const data = error.response?.data;

        // Blob responses (file downloads) carry no readable error body.
        if (data instanceof Blob) {
            return fallback;
        }

        return data?.message ?? data?.error ?? fallback;
    }

    if (error instanceof Error) {
        return error.message;
    }

    return fallback;
}