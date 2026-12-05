function readClaims(token: string | null): Record<string, unknown> | null {
    if (!token) return null;

    try {
        const payload = token.split(".")[1];
        if (!payload) return null;

        const normalized = payload.replace(/-/g, "+").replace(/_/g, "/");
        const decoded = atob(
            normalized.padEnd(Math.ceil(normalized.length / 4) * 4, "="),
        );

        return JSON.parse(decoded) as Record<string, unknown>;
    } catch {
        return null;
    }
}

export function getCurrentUserId(token: string | null): string | null {
    const claims = readClaims(token);
    if (!claims) return null;

    const userId =
        claims.nameid ??
        claims.sub ??
        claims.userId ??
        claims[
            "http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier"
        ];

    return typeof userId === "string" ? userId : null;
}

/** Expiry of the token in epoch milliseconds, or null if it has none or cannot be read. */
export function getTokenExpiresAt(token: string | null): number | null {
    const exp = readClaims(token)?.exp;
    return typeof exp === "number" ? exp * 1000 : null;
}
