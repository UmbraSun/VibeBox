import { useCallback, useRef, useState } from "react";
import { SEARCH_MIN_LENGTH } from "@/api/searchApi";
import type { NavigationTarget } from "@/features/dashboard/types/navigation";
import { useDismiss } from "@/hooks/useDismiss";
import { MessageSearchItem } from "@/features/search/components/MessageSearchItem";
import { useSearch } from "@/features/search/hooks/useSearch";
import { getSearchWords } from "@/features/search/utils/highlight";

interface SearchBoxProps {
    onOpen: (target: NavigationTarget) => void;
}

export function SearchBox({ onOpen }: SearchBoxProps) {
    const [query, setQuery] = useState("");
    const [isOpen, setIsOpen] = useState(false);
    const containerRef = useRef<HTMLDivElement>(null);

    const { results, hasMoreMessages, isLoading, error, isQueryValid, loadMoreMessages } =
        useSearch(query);

    const close = useCallback(() => setIsOpen(false), []);
    useDismiss(containerRef, isOpen, close);

    function open(target: NavigationTarget) {
        setIsOpen(false);
        onOpen(target);
    }

    const words = getSearchWords(query);
    const hasResults =
        results.spaces.length + results.channels.length + results.messages.length > 0;

    return (
        <div className="search-box" ref={containerRef}>
            <input
                type="search"
                className="search-box__input"
                placeholder="Search messages, channels, spaces"
                aria-label="Search"
                value={query}
                onChange={(event) => {
                    setQuery(event.target.value);
                    setIsOpen(true);
                }}
                onFocus={() => setIsOpen(true)}
            />

            {isOpen && query.trim().length > 0 && (
                <div className="search-panel" role="dialog" aria-label="Search results">
                    {!isQueryValid && (
                        <p className="rooms-message">
                            Type at least {SEARCH_MIN_LENGTH} characters.
                        </p>
                    )}

                    {error && (
                        <p className="form-error" role="alert">
                            {error}
                        </p>
                    )}

                    {results.spaces.length > 0 && (
                        <section>
                            <h4>Spaces</h4>
                            {results.spaces.map((space) => (
                                <button
                                    key={space.id}
                                    type="button"
                                    className="search-item"
                                    onClick={() => open({ spaceId: space.id })}
                                >
                                    {space.name}
                                </button>
                            ))}
                        </section>
                    )}

                    {results.channels.length > 0 && (
                        <section>
                            <h4>Channels</h4>
                            {results.channels.map((channel) => (
                                <button
                                    key={channel.id}
                                    type="button"
                                    className="search-item"
                                    onClick={() =>
                                        open({ spaceId: channel.spaceId, channelId: channel.id })
                                    }
                                >
                                    {channel.type === "Voice" ? "🔊" : "#"}
                                    {channel.name}
                                    <span className="search-item__hint">{channel.spaceName}</span>
                                </button>
                            ))}
                        </section>
                    )}

                    {results.messages.length > 0 && (
                        <section>
                            <h4>Messages</h4>
                            {results.messages.map((message) => (
                                <MessageSearchItem
                                    key={message.messageId}
                                    message={message}
                                    words={words}
                                    onOpen={open}
                                />
                            ))}

                            {hasMoreMessages && !isLoading && (
                                <button
                                    type="button"
                                    className="notification-panel__more"
                                    onClick={() => void loadMoreMessages()}
                                >
                                    Load more
                                </button>
                            )}
                        </section>
                    )}

                    {isQueryValid && isLoading && (
                        <p className="rooms-message">Searching...</p>
                    )}

                    {isQueryValid && !isLoading && !error && !hasResults && (
                        <p className="rooms-message">Nothing found.</p>
                    )}
                </div>
            )}
        </div>
    );
}
