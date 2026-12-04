const SNIPPET_LENGTH = 140;
const WORD_PATTERN = /[\p{L}\p{N}]+/gu;

export interface TextPart {
    text: string;
    isMatch: boolean;
}

/** Lowercased search words, split the same way as on the server (letters and digits only). */
export function getSearchWords(query: string): string[] {
    return query.toLowerCase().match(WORD_PATTERN) ?? [];
}

/**
 * Cuts long content to a snippet around the first matching word, then splits it into parts
 * so words starting with a search word can be highlighted (the server matches word prefixes).
 */
export function highlightMatches(content: string, words: string[]): TextPart[] {
    const isMatch = (word: string) =>
        words.some((searchWord) => word.toLowerCase().startsWith(searchWord));

    const matches = [...content.matchAll(WORD_PATTERN)];
    const firstMatch = matches.find((match) => isMatch(match[0]));

    let start = 0;
    let end = content.length;

    if (content.length > SNIPPET_LENGTH) {
        start = Math.max(0, (firstMatch?.index ?? 0) - SNIPPET_LENGTH / 3);
        end = Math.min(content.length, start + SNIPPET_LENGTH);
    }

    const parts: TextPart[] = [];
    let position = start;

    for (const match of matches) {
        const matchStart = match.index ?? 0;
        const matchEnd = matchStart + match[0].length;

        if (matchEnd <= start || matchStart >= end || !isMatch(match[0])) continue;

        if (matchStart > position) {
            parts.push({ text: content.slice(position, matchStart), isMatch: false });
        }

        parts.push({ text: match[0], isMatch: true });
        position = matchEnd;
    }

    if (position < end) {
        parts.push({ text: content.slice(position, end), isMatch: false });
    }

    if (start > 0) parts.unshift({ text: "…", isMatch: false });
    if (end < content.length) parts.push({ text: "…", isMatch: false });

    return parts;
}
