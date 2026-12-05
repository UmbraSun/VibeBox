using Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configurations;

public sealed class MessageConfiguration : IEntityTypeConfiguration<Message>
{
    public void Configure(EntityTypeBuilder<Message> builder)
    {
        builder.ToTable("messages", table =>
        {
            table.HasCheckConstraint(
                "CK_messages_ChannelOrConversation",
                """
                ("ChannelId" IS NOT NULL AND "ConversationId" IS NULL)
                OR
                ("ChannelId" IS NULL AND "ConversationId" IS NOT NULL)
                """);
        });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.Content)
            .HasMaxLength(4000)
            .IsRequired(false);

        builder.Property(x => x.CreatedAtUtc)
            .IsRequired();

        builder.Property(x => x.UpdatedAtUtc);

        builder.HasOne(x => x.Channel)
            .WithMany()
            .HasForeignKey(x => x.ChannelId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Conversation)
            .WithMany(x => x.Messages)
            .HasForeignKey(x => x.ConversationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Sender)
            .WithMany()
            .HasForeignKey(x => x.SenderId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.ReplyToMessage)
            .WithMany(x => x.Replies)
            .HasForeignKey(x => x.ReplyToMessageId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(x => x.ReplyToMessageId);

        builder.HasIndex(x => new { x.ChannelId, x.CreatedAtUtc });

        builder.HasIndex(x => new { x.ConversationId, x.CreatedAtUtc });

        builder.HasIndex(x => x.SenderId);

        // Makes retried sends idempotent (see DuplicateClientMessageException); the name is matched in ApplicationDbContext.
        builder.HasIndex(x => new { x.SenderId, x.ClientMessageId })
            .IsUnique()
            .HasFilter("\"ClientMessageId\" IS NOT NULL")
            .HasDatabaseName(ApplicationDbContext.ClientMessageIdIndexName);

        // Full-text search uses the GIN expression index IX_messages_Content_FullText on
        // to_tsvector('simple', "Content"), created by the AddMessageSearchIndex migration:
        // EF cannot model expression indexes, and a stored column would be loaded with every message.
    }
}