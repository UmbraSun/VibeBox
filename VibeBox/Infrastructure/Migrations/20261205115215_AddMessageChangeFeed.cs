using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations
{
    /// <summary>
    /// Change feed for catch-up after a reconnect (SCALING.md, D3–D5). Triggers record the writing
    /// transaction id of every message insert and update, of every reaction change (on its message),
    /// and of every deletion (as a tombstone), so no application path can forget to record a change.
    /// The columns are not mapped in the EF model; MessageChangeFeed reads them with SQL.
    /// </summary>
    public partial class AddMessageChangeFeed : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                -- Nullable without a default: adding it does not rewrite the table. Existing rows predate
                -- every cursor, so they never need to be reported.
                ALTER TABLE messages ADD COLUMN "ChangeXid" xid8;

                CREATE INDEX "IX_messages_ChannelId_ChangeXid" ON messages ("ChannelId", "ChangeXid")
                    WHERE "ChannelId" IS NOT NULL AND "ChangeXid" IS NOT NULL;
                CREATE INDEX "IX_messages_ConversationId_ChangeXid" ON messages ("ConversationId", "ChangeXid")
                    WHERE "ConversationId" IS NOT NULL AND "ChangeXid" IS NOT NULL;

                CREATE TABLE message_tombstones (
                    "MessageId" uuid PRIMARY KEY,
                    "ChannelId" uuid NULL,
                    "ConversationId" uuid NULL,
                    "DeletedAtUtc" timestamp with time zone NOT NULL DEFAULT now(),
                    "ChangeXid" xid8 NOT NULL DEFAULT pg_current_xact_id()
                );

                CREATE INDEX "IX_message_tombstones_ChannelId_ChangeXid" ON message_tombstones ("ChannelId", "ChangeXid")
                    WHERE "ChannelId" IS NOT NULL;
                CREATE INDEX "IX_message_tombstones_ConversationId_ChangeXid" ON message_tombstones ("ConversationId", "ChangeXid")
                    WHERE "ConversationId" IS NOT NULL;
                CREATE INDEX "IX_message_tombstones_DeletedAtUtc" ON message_tombstones ("DeletedAtUtc");

                CREATE FUNCTION messages_set_change_xid() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    NEW."ChangeXid" := pg_current_xact_id();
                    RETURN NEW;
                END $$;

                -- Covers inserts, edits, and replies losing their target (ON DELETE SET NULL) or having it edited.
                CREATE TRIGGER messages_change_xid
                    BEFORE INSERT OR UPDATE ON messages
                    FOR EACH ROW EXECUTE FUNCTION messages_set_change_xid();

                -- A reply shows a preview of the message it quotes, so editing that message changes its replies too.
                CREATE FUNCTION messages_touch_replies() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    UPDATE messages SET "ChangeXid" = pg_current_xact_id()
                    WHERE "ReplyToMessageId" = NEW."Id";
                    RETURN NULL;
                END $$;

                CREATE TRIGGER messages_touch_replies
                    AFTER UPDATE OF "Content" ON messages
                    FOR EACH ROW WHEN (OLD."Content" IS DISTINCT FROM NEW."Content")
                    EXECUTE FUNCTION messages_touch_replies();

                CREATE FUNCTION messages_record_tombstone() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    INSERT INTO message_tombstones ("MessageId", "ChannelId", "ConversationId")
                    VALUES (OLD."Id", OLD."ChannelId", OLD."ConversationId")
                    ON CONFLICT ("MessageId") DO NOTHING;
                    RETURN OLD;
                END $$;

                CREATE TRIGGER messages_tombstone
                    AFTER DELETE ON messages
                    FOR EACH ROW EXECUTE FUNCTION messages_record_tombstone();

                -- A reaction change is reported as a change of its message, which carries the reactions.
                CREATE FUNCTION message_reactions_touch_message() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    UPDATE messages SET "ChangeXid" = pg_current_xact_id()
                    WHERE "Id" = CASE WHEN TG_OP = 'DELETE' THEN OLD."MessageId" ELSE NEW."MessageId" END;
                    RETURN NULL;
                END $$;

                CREATE TRIGGER message_reactions_touch
                    AFTER INSERT OR DELETE ON message_reactions
                    FOR EACH ROW EXECUTE FUNCTION message_reactions_touch_message();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER message_reactions_touch ON message_reactions;
                DROP FUNCTION message_reactions_touch_message();
                DROP TRIGGER messages_touch_replies ON messages;
                DROP FUNCTION messages_touch_replies();
                DROP TRIGGER messages_tombstone ON messages;
                DROP FUNCTION messages_record_tombstone();
                DROP TRIGGER messages_change_xid ON messages;
                DROP FUNCTION messages_set_change_xid();
                DROP TABLE message_tombstones;
                DROP INDEX "IX_messages_ConversationId_ChangeXid";
                DROP INDEX "IX_messages_ChannelId_ChangeXid";
                ALTER TABLE messages DROP COLUMN "ChangeXid";
                """);
        }
    }
}
