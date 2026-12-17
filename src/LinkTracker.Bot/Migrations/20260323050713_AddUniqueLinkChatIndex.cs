using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LinkTracker.Bot.Migrations
{
    /// <inheritdoc />
    public partial class AddUniqueLinkChatIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                @"DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_indexes
        WHERE schemaname = 'public'
        AND tablename = 'LinkChats'
        AND indexname = 'IX_LinkChats_LinkId_ChatId'
    ) THEN
        CREATE UNIQUE INDEX ""IX_LinkChats_LinkId_ChatId"" ON ""LinkChats"" (""LinkId"", ""ChatId"");
    END IF;
END $$;");

            migrationBuilder.Sql(
                @"DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_indexes
        WHERE schemaname = 'public'
        AND tablename = 'LinkTags'
        AND indexname = 'IX_LinkTags_LinkId_TagId'
    ) THEN
        CREATE UNIQUE INDEX ""IX_LinkTags_LinkId_TagId"" ON ""LinkTags"" (""LinkId"", ""TagId"");
    END IF;
END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                @"DO $$
BEGIN
    IF EXISTS (
        SELECT 1 FROM pg_indexes
        WHERE schemaname = 'public'
        AND tablename = 'LinkChats'
        AND indexname = 'IX_LinkChats_LinkId_ChatId'
    ) THEN
        DROP INDEX ""IX_LinkChats_LinkId_ChatId"";
    END IF;
END $$;");

            migrationBuilder.Sql(
                @"DO $$
BEGIN
    IF EXISTS (
        SELECT 1 FROM pg_indexes
        WHERE schemaname = 'public'
        AND tablename = 'LinkTags'
        AND indexname = 'IX_LinkTags_LinkId_TagId'
    ) THEN
        DROP INDEX ""IX_LinkTags_LinkId_TagId"";
    END IF;
END $$;");
        }
    }
}
