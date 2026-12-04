# VibeBox — Project Status

## Current status

The core functionality of the platform has been implemented. The project is currently in the phase of verifying integrations, finalizing user scenarios, and preparing for further development.

### Implemented

- Authorization with JWT Access and Refresh Tokens.
- Managing spaces, members, and channels.
- Text and voice channels.
- Individual and group conversations.
- Sending, receiving, editing, and deleting messages.
- Replies to messages.
- Reactions to messages.
- Message history pagination.
- Tracking read and unread messages.
- Real-time updates via SignalR.
- Notifications for mentions, replies, and being added to a space or group conversation, with read/unread state and real-time delivery.
- Loading and displaying attachments.
- Checking the types, sizes, and content of uploaded files.
- Storing media files in S3-compatible Object Storage.
- Streaming files without loading them entirely into memory.
- Checking access to attachments.
- Storage-based deletion outbox with retries, locking, and protection against concurrent processing.
- Basic LiveKit integration on the backend.
- LiveKit video calls on the frontend (audited and manually verified): device preview before joining, selected devices applied in the call, adaptive stream and dynacast for group calls, explicit handling of disconnect reasons and media device failures, LiveKit bundle loaded on demand.
- Legacy WebRTC/SignalR call signaling removed from the frontend.

## Future development plan

The stages are listed in the recommended order. Before carrying out each task, you should check the current state of the code to avoid duplicating work that has already been done.

### 1. Ending and verifying video calls — completed

The frontend LiveKit integration was audited, fixed, and manually verified: device preview, camera/microphone toggling, one-on-one and group calls, disconnects, connection recovery, and error states. Legacy WebRTC components were removed.

### 2. Finalizing Messaging Functionality

Completed and manually verified:

- Message editing in channels and conversations (author only; text may be cleared only if attachments remain), with an "(edited)" marker and a `MessageUpdated` real-time event.
- Consistency: edits update reply previews; deletes detach replies on the client as on the server (`SET NULL`), cascade reactions, and queue attachment deletion via the outbox; the composer drops a reply target that was deleted.
- Access checks for edit/delete share one ownership check (`OwnMessageAccessor`); all message operations were audited for membership checks.
- Invalid reaction and empty conversation message requests now return 400 instead of 500.

Known limitation: in conversations, a message deleted while the client was disconnected remains visible until the chat is reloaded.

### 3. Notifications

Implemented, pending manual verification:

- Types: `Mention` (`@name`, where name is the email local part of a current member of the space/conversation), `Reply` (to your message), `AddedToSpace`, `AddedToConversation` (group creation or member addition). A reply that also mentions its recipient yields one `Reply`. The sender is never notified. Ordinary new messages are not notified: conversations already have unread counters.
- Storage: `notifications` table; deleting the related message, channel, space, or conversation cascades to its notifications.
- Read state: mark one or all as read; lists and counters only include notifications whose space/conversation the user can still access.
- Delivery: the `NotificationsChanged` SignalR event is sent to affected users after saving; the client refetches. UI: bell with unread badge in the dashboard header; clicking a notification opens its channel, space, or conversation.

Not covered (by decision, revisit if needed): mentions added by editing a message; scrolling to the exact message when opening a notification.

### 4. Reliability and Performance

- Manually verify core end-to-end user flows and edge cases (error recovery, lock expiration).
- Analyze the most frequent and resource-intensive PostgreSQL queries using `EXPLAIN ANALYZE` and EF Core logging.
- Review database indexes and execution plans for critical queries.
- Stress-test concurrent file uploads/downloads and SignalR connections using lightweight scripts (e.g., k6 or simple console/HTTP scripts) without adding test projects to the solution.
- Verify the "Storage Deletion Outbox" mechanism under concurrent worker execution (idempotency, retry limits, and stale lock recovery).
- Optimize only bottlenecks confirmed by profiling or query plans.

### 5. Preparation for Deployment

- Prepare configurations for Development and Production environments.
- Set up secure storage for secrets.
- Prepare the deployment of the backend and frontend.
- Deploy PostgreSQL and Object Storage.
- Configure HTTPS, CORS, and request rate limiting.
- Add health checks.
- Set up structured logging.
- Implement basic monitoring.
- Define a backup and recovery strategy for PostgreSQL.
- Verify the functionality of authorization, file uploads, and video calls in the target environment.

### 6. Further Platform Development

Once the core stages are complete, the following may be considered:

- User profile editing and account settings.
- Searching for users, messages, and spaces.
- Expanded management of members and roles.
- Enhanced user experience for video calls, including calls from direct and group conversations.
- Improved handling of media files and previews.
- Additional privacy settings.
- Options for managing sessions and active devices.

The specific sequence of these tasks will be determined by project priorities and feedback gathered from platform usage.

## Deferred Technologies and Solutions

Do not implement prematurely without a proven need:

- **Redis** — unless a measurable need arises for distributed caching or shared state across application instances.
- **Kafka** — unless current event-handling mechanisms prove insufficient.
- **Dedicated queues and workers** — unless the existing background processing architecture can no longer handle the load.
- **FFmpeg** — unless a need arises for transcoding, thumbnail generation, or video processing.
- **Additional scaling infrastructure** — pending the results of load testing.

## Current Development Status

Stages 1 (video calls) and 2 (messaging) are complete. Stage 3 (notifications) is implemented, including the `AddNotifications` migration (applied automatically at startup).

**Next Steps:** Manually verify Stage 3 with two or three users, then proceed to Stage 4 (reliability and performance).