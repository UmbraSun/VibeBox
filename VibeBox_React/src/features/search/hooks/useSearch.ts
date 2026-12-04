import { useCallback, useEffect, useRef, useState } from "react";
import axios from "axios";
import {
    MESSAGE_PAGE_SIZE,
    SEARCH_MIN_LENGTH,
    searchApi,
    type SearchResponse,
} from "@/api/searchApi";
import { getErrorMessage } from "@/features/messages/utils/errorUtils";

const DEBOUNCE_MS = 300;

const EMPTY_RESULTS: SearchResponse = { spaces: [], channels: [], messages: [] };

/** Debounced search for the given text; stale responses are cancelled and ignored. */
export function useSearch(query: string) {
    const [results, setResults] = useState<SearchResponse>(EMPTY_RESULTS);
    const [hasMoreMessages, setHasMoreMessages] = useState(false);
    const [isLoading, setIsLoading] = useState(false);
    const [error, setError] = useState<string | null>(null);

    // The query the current results belong to; "load more" must use the same one.
    const resultsQueryRef = useRef("");

    const trimmed = query.trim();
    const isQueryValid = trimmed.length >= SEARCH_MIN_LENGTH;

    useEffect(() => {
        if (!isQueryValid) {
            resultsQueryRef.current = "";
            setResults(EMPTY_RESULTS);
            setHasMoreMessages(false);
            setIsLoading(false);
            setError(null);
            return;
        }

        const controller = new AbortController();
        setIsLoading(true);

        const timer = setTimeout(async () => {
            try {
                const response = await searchApi.search(trimmed, controller.signal);

                resultsQueryRef.current = trimmed;
                setResults(response);
                setHasMoreMessages(response.messages.length === MESSAGE_PAGE_SIZE);
                setError(null);
            } catch (requestError: unknown) {
                if (axios.isCancel(requestError)) return;

                setError(getErrorMessage(requestError, "Search failed."));
            } finally {
                if (!controller.signal.aborted) {
                    setIsLoading(false);
                }
            }
        }, DEBOUNCE_MS);

        return () => {
            clearTimeout(timer);
            controller.abort();
        };
    }, [isQueryValid, trimmed]);

    const loadMoreMessages = useCallback(async () => {
        const last = results.messages.at(-1);
        const resultsQuery = resultsQueryRef.current;

        if (!last || !resultsQuery || isLoading) return;

        setIsLoading(true);

        try {
            const page = await searchApi.searchMessages(resultsQuery, last.messageId);

            // Ignore the page if the user changed the query meanwhile.
            if (resultsQueryRef.current !== resultsQuery) return;

            setResults((current) => ({
                ...current,
                messages: [...current.messages, ...page],
            }));
            setHasMoreMessages(page.length === MESSAGE_PAGE_SIZE);
        } catch (requestError: unknown) {
            setError(getErrorMessage(requestError, "Search failed."));
        } finally {
            setIsLoading(false);
        }
    }, [isLoading, results.messages]);

    return {
        results,
        hasMoreMessages,
        isLoading,
        error,
        isQueryValid,
        loadMoreMessages,
    };
}
