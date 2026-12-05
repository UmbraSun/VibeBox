const BASE_DELAY_MS = 1000;
const MAX_DELAY_MS = 30_000;

/**
 * Exponential backoff with jitter: 1 s, 2 s, 4 s… capped at 30 s, each randomised to 50–100 %
 * so that many clients that lost the connection together do not retry together.
 */
export function getRetryDelay(attempt: number): number {
    const delay = Math.min(MAX_DELAY_MS, BASE_DELAY_MS * 2 ** attempt);
    return delay * (0.5 + Math.random() / 2);
}
