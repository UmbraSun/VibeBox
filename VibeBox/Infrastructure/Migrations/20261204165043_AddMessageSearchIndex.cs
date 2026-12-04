using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMessageSearchIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Expression index for message full-text search; EF cannot model it. The expression must
            // match the one SearchRepository queries with, or PostgreSQL will not use the index.
            migrationBuilder.Sql(
                """
                CREATE INDEX "IX_messages_Content_FullText"
                ON messages USING GIN (to_tsvector('simple', "Content"));
                """);

            // Statistics for the indexed expression exist only after ANALYZE; without them the
            // planner badly misestimates how many messages a search term matches.
            migrationBuilder.Sql("ANALYZE messages;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX "IX_messages_Content_FullText";""");
        }
    }
}
