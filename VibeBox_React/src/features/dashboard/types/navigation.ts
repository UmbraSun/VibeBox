/** A place in the dashboard to open: a conversation, a channel in a space, or a space. */
export interface NavigationTarget {
    spaceId?: string | null;
    channelId?: string | null;
    conversationId?: string | null;
}
