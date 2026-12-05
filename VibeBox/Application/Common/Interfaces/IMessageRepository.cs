using Domain.Entities;

namespace Application.Common.Interfaces;

/// <summary>
/// Represents a repository for managing messages.
/// </summary>
public interface IMessageRepository
{
    /// <summary>
    /// Adds a new message to the repository.
    /// </summary>
    /// <param name="message"></param>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    Task AddAsync(
        Message message,
        CancellationToken cancellationToken);

    /// <summary>
    /// Gets messages by channel.
    /// </summary>
    /// <param name="channelId"></param>
    /// <param name="beforeMessageId"></param>
    /// <param name="limit"></param>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    Task<IReadOnlyList<Message>> GetByChannelAsync(
        Guid channelId,
        Guid? beforeMessageId,
        int limit,
        CancellationToken cancellationToken);

    /// <summary>
    /// Asynchronously retrieves a message attachment by its unique identifier.
    /// </summary>
    /// <param name="attachmentId">The unique identifier of the attachment to retrieve.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>A task that represents the asynchronous operation. The task result contains the message attachment if found;
    /// otherwise, null.</returns>
    Task<MessageAttachment?> GetAttachmentByIdAsync(
        Guid attachmentId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Gets a message by its unique identifier.
    /// </summary>
    /// <param name="messageId">The unique identifier of the message to retrieve.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>A task that represents the asynchronous operation. The task result contains the message if found; otherwise, null. </returns>
    Task<Message?> GetByIdAsync(
        Guid messageId,
        CancellationToken cancellationToken);

    /// <summary>Gets read-only messages with the same details as <see cref="GetByIdWithDetailsAsync"/>, oldest first.</summary>
    Task<IReadOnlyList<Message>> GetByIdsWithDetailsAsync(
        IReadOnlyCollection<Guid> messageIds,
        CancellationToken cancellationToken);

    /// <summary>
    /// Gets a read-only message with its sender, attachments and reply target, ready to be mapped to a response.
    /// </summary>
    Task<Message?> GetByIdWithDetailsAsync(
        Guid messageId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Gets messages by conversation.
    /// </summary>
    /// <param name="conversationId">The unique identifier of the conversation.</param>
    /// <param name="beforeMessageId">The unique identifier of the message before which to retrieve messages.</param>
    /// <param name="limit">The maximum number of messages to retrieve.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>A task that represents the asynchronous operation. The task result contains the list of messages.</returns>
    Task<IReadOnlyList<Message>> GetByConversationAsync(
        Guid conversationId,
        Guid? beforeMessageId,
        int limit,
        CancellationToken cancellationToken);

    /// <summary>
    /// Removes a message from the repository.
    /// </summary>
    /// <param name="message">The message to remove.</param>
    void Remove(Message message);

    /// <summary>Finds the message a sender created with the given client message id, without details.</summary>
    Task<Message?> GetBySenderAndClientMessageIdAsync(
        Guid senderId,
        Guid clientMessageId,
        CancellationToken cancellationToken);
}