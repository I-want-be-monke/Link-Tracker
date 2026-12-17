using LinkTracker.Bot.Models;
using Npgsql;

namespace LinkTracker.Bot.Repositories.SQL
{
    /// <summary>
    /// Репозиторий для управления ссылками через SQL (PostgreSQL)
    /// </summary>
    public class SqlLinkRepository : ILinkRepository
    {
        private readonly string _connectionString;
        private readonly ILogger<SqlLinkRepository> _logger;

        public SqlLinkRepository(string connectionString, ILogger<SqlLinkRepository> logger)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new ArgumentException("Connection string cannot be null or empty.", nameof(connectionString));
            }

            _connectionString = connectionString;
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// Добавляет новую ссылку с тегами и подписку пользователя (асинхронно)
        /// </summary>
        public async Task AddAsync(long chatId, string url, IEnumerable<string> tags, CancellationToken cancellationToken = default)
        {
            ValidateInput(url, nameof(url));
            if (chatId <= 0)
            {
                throw new ArgumentException("Chat ID must be greater than 0", nameof(chatId));
            }

            try
            {
                using (var connection = new NpgsqlConnection(_connectionString))
                {
                    await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                    using (var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false))
                    {
                        try
                        {
                            // Получаем или создаём ссылку используя INSERT ... ON CONFLICT
                            int linkId;
                            using (var cmd = connection.CreateCommand())
                            {
                                cmd.CommandText = @"
                                    INSERT INTO links (url, added_at, status)
                                    VALUES (@url, @added_at, 0)
                                    ON CONFLICT (url) DO UPDATE SET url = EXCLUDED.url
                                    RETURNING id";
                                cmd.Parameters.AddWithValue("url", url);
                                cmd.Parameters.AddWithValue("added_at", DateTime.UtcNow);
                                var result = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                                linkId = result != null && result != DBNull.Value ? (int)result : 0;

                                if (linkId == 0)
                                {
                                    _logger.LogError("Failed to insert or retrieve link for URL: {Url}", url);
                                    throw new InvalidOperationException("Failed to get link ID from database.");
                                }
                            }

                            // Создаём подписку чата на ссылку (INSERT ... ON CONFLICT DO NOTHING)
                            using (var cmd = connection.CreateCommand())
                            {
                                cmd.CommandText = @"
                                    INSERT INTO link_chat (link_id, chat_id)
                                    VALUES (@link_id, @chat_id)
                                    ON CONFLICT DO NOTHING";
                                cmd.Parameters.AddWithValue("link_id", linkId);
                                cmd.Parameters.AddWithValue("chat_id", chatId);
                                await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                            }

                            // Добавляем теги, если они указаны
                            var tagList = tags?.ToList() ?? new List<string>();
                            if (tagList.Count > 0)
                            {
                                var tagNames = tagList.Distinct();

                                foreach (var tagName in tagNames)
                                {
                                    int tagId;
                                    using (var cmd = connection.CreateCommand())
                                    {
                                        cmd.CommandText = @"
                                            INSERT INTO tags (name)
                                            VALUES (@name)
                                            ON CONFLICT (name) DO UPDATE SET name = EXCLUDED.name
                                            RETURNING id";
                                        cmd.Parameters.AddWithValue("name", tagName);
                                        var result = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                                        tagId = result != null && result != DBNull.Value ? (int)result : 0;

                                        if (tagId == 0)
                                        {
                                            _logger.LogError("Failed to insert or retrieve tag: {TagName}", tagName);
                                            throw new InvalidOperationException($"Failed to get tag ID for '{tagName}'.");
                                        }
                                    }

                                    using (var cmd = connection.CreateCommand())
                                    {
                                        cmd.CommandText = @"
                                            INSERT INTO link_tag (link_id, tag_id)
                                            VALUES (@link_id, @tag_id)
                                            ON CONFLICT DO NOTHING";
                                        cmd.Parameters.AddWithValue("link_id", linkId);
                                        cmd.Parameters.AddWithValue("tag_id", tagId);
                                        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                                    }
                                }
                            }

                            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                            _logger.LogInformation("Link added successfully: {Url} for chat {ChatId}", url, chatId);
                        }
                        catch (Exception ex)
                        {
                            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                            _logger.LogError(ex, "Error adding link {Url} for chat {ChatId}", url, chatId);
                            throw;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unhandled exception in AddAsync for URL: {Url}", url);
                throw;
            }
        }

        /// <summary>
        /// Удаляет ссылку и подписку пользователя (асинхронно)
        /// </summary>
        public async Task<bool> RemoveAsync(long chatId, string url, CancellationToken cancellationToken = default)
        {
            ValidateInput(url, nameof(url));
            if (chatId <= 0)
            {
                throw new ArgumentException("Chat ID must be greater than 0", nameof(chatId));
            }

            try
            {
                using (var connection = new NpgsqlConnection(_connectionString))
                {
                    await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                    using (var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false))
                    {
                        try
                        {
                            // Проверяем, существует ли подписка
                            bool exists = false;
                            using (var cmd = connection.CreateCommand())
                            {
                                cmd.CommandText = @"
                                    SELECT EXISTS(
                                        SELECT 1
                                        FROM link_chat lc
                                        INNER JOIN links l ON lc.link_id = l.id
                                        WHERE lc.chat_id = @chat_id AND l.url = @url
                                    )";
                                cmd.Parameters.AddWithValue("chat_id", chatId);
                                cmd.Parameters.AddWithValue("url", url);
                                var result = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                                exists = result != null && result != DBNull.Value && (bool)result;
                            }

                            if (!exists)
                            {
                                _logger.LogDebug("Link not found to remove: {Url} for chat {ChatId}", url, chatId);
                                return false;
                            }

                            // Удаляем подписку чата на ссылку
                            using (var cmd = connection.CreateCommand())
                            {
                                cmd.CommandText = @"
                                    DELETE FROM link_chat
                                    WHERE link_id = (SELECT id FROM links WHERE url = @url)
                                    AND chat_id = @chat_id";
                                cmd.Parameters.AddWithValue("url", url);
                                cmd.Parameters.AddWithValue("chat_id", chatId);
                                await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                            }

                            // Проверяем, есть ли ещё подписки на эту ссылку
                            using (var cmd = connection.CreateCommand())
                            {
                                cmd.CommandText = @"
                                    DELETE FROM links
                                    WHERE url = @url
                                    AND NOT EXISTS (
                                        SELECT 1 FROM link_chat WHERE link_id = links.id
                                    )";
                                cmd.Parameters.AddWithValue("url", url);
                                await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                            }

                            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                            _logger.LogInformation("Link removed successfully: {Url} for chat {ChatId}", url, chatId);
                            return true;
                        }
                        catch (Exception ex)
                        {
                            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                            _logger.LogError(ex, "Error removing link {Url} for chat {ChatId}", url, chatId);
                            throw;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unhandled exception in RemoveAsync for URL: {Url}", url);
                throw;
            }
        }

        /// <summary>
        /// Получает ссылки для конкретного чата с опциональным фильтром по тегу (асинхронно)
        /// </summary>
        public async Task<IReadOnlyList<Link>> GetByChatIdAsync(long chatId, string? tag = null, CancellationToken cancellationToken = default)
        {
            if (chatId <= 0)
            {
                throw new ArgumentException("Chat ID must be greater than 0", nameof(chatId));
            }

            var links = new List<Link>();

            try
            {
                using (var connection = new NpgsqlConnection(_connectionString))
                {
                    await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                    using (var cmd = connection.CreateCommand())
                    {
                        if (tag == null)
                        {
                            cmd.CommandText = @"
                                SELECT
                                    l.id,
                                    l.url,
                                    l.added_at,
                                    string_agg(DISTINCT t.name, ', ' ORDER BY t.name) FILTER (WHERE t.name IS NOT NULL) as tags
                                FROM links l
                                INNER JOIN link_chat lc ON l.id = lc.link_id
                                LEFT JOIN link_tag lt ON l.id = lt.link_id
                                LEFT JOIN tags t ON lt.tag_id = t.id
                                WHERE lc.chat_id = @chat_id
                                GROUP BY l.id, l.url, l.added_at
                                ORDER BY l.added_at DESC";
                        }
                        else
                        {
                            cmd.CommandText = @"
                                SELECT DISTINCT
                                    l.id,
                                    l.url,
                                    l.added_at,
                                    string_agg(DISTINCT t2.name, ', ' ORDER BY t2.name) FILTER (WHERE t2.name IS NOT NULL) as tags
                                FROM links l
                                INNER JOIN link_chat lc ON l.id = lc.link_id
                                INNER JOIN link_tag lt ON l.id = lt.link_id
                                INNER JOIN tags t ON lt.tag_id = t.id AND t.name = @tag
                                LEFT JOIN link_tag lt2 ON l.id = lt2.link_id
                                LEFT JOIN tags t2 ON lt2.tag_id = t2.id
                                WHERE lc.chat_id = @chat_id
                                GROUP BY l.id, l.url, l.added_at
                                ORDER BY l.added_at DESC";
                            cmd.Parameters.AddWithValue("tag", tag);
                        }

                        cmd.Parameters.AddWithValue("chat_id", chatId);

                        using (var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
                        {
                            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                            {
                                var tagsString = reader.IsDBNull(3) ? null : reader.GetString(3);
                                var tagsList = new List<string>();
                                if (!string.IsNullOrWhiteSpace(tagsString))
                                {
                                    tagsList = tagsString
                                        .Split(",", StringSplitOptions.RemoveEmptyEntries)
                                        .Select(t => t.Trim())
                                        .Where(t => !string.IsNullOrEmpty(t))
                                        .ToList();
                                }

                                links.Add(new Link
                                {
                                    Id = reader.GetInt32(0),
                                    ChatId = chatId,
                                    Url = reader.GetString(1),
                                    AddedAt = reader.GetDateTime(2),
                                    Tags = tagsList
                                });
                            }
                        }
                    }
                }

                _logger.LogDebug("Retrieved {LinkCount} links for chat {ChatId}{TagFilter}", links.Count, chatId, tag != null ? $" with tag '{tag}'" : "");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving links for chat {ChatId}", chatId);
                throw;
            }

            return links.AsReadOnly();
        }

        /// <summary>
        /// Проверяет наличие ссылки в подписках чата (асинхронно)
        /// </summary>
        public async Task<bool> ExistsAsync(long chatId, string url, CancellationToken cancellationToken = default)
        {
            ValidateInput(url, nameof(url));
            if (chatId <= 0)
            {
                throw new ArgumentException("Chat ID must be greater than 0", nameof(chatId));
            }

            try
            {
                using (var connection = new NpgsqlConnection(_connectionString))
                {
                    await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                    using (var cmd = connection.CreateCommand())
                    {
                        cmd.CommandText = @"
                            SELECT EXISTS(
                                SELECT 1
                                FROM links l
                                INNER JOIN link_chat lc ON l.id = lc.link_id
                                WHERE lc.chat_id = @chat_id AND l.url = @url
                            )";
                        cmd.Parameters.AddWithValue("chat_id", chatId);
                        cmd.Parameters.AddWithValue("url", url);

                        var result = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                        return result != null && result != DBNull.Value && (bool)result;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error checking if link exists: {Url} for chat {ChatId}", url, chatId);
                throw;
            }
        }

        /// <summary>
        /// Получает все уникальные теги для конкретного чата
        /// </summary>
        public async Task<IReadOnlyList<string>> GetAllTagsForChatAsync(long chatId, CancellationToken cancellationToken = default)
        {
            if (chatId <= 0)
            {
                throw new ArgumentException("Chat ID must be greater than 0", nameof(chatId));
            }

            var tags = new List<string>();

            try
            {
                using (var connection = new NpgsqlConnection(_connectionString))
                {
                    await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                    using (var cmd = connection.CreateCommand())
                    {
                        cmd.CommandText = @"
                            SELECT DISTINCT t.name
                            FROM tags t
                            INNER JOIN link_tag lt ON t.id = lt.tag_id
                            INNER JOIN link_chat lc ON lt.link_id = lc.link_id
                            WHERE lc.chat_id = @chat_id
                            ORDER BY t.name";
                        cmd.Parameters.AddWithValue("chat_id", chatId);

                        using (var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
                        {
                            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                            {
                                tags.Add(reader.GetString(0));
                            }
                        }
                    }
                }

                _logger.LogDebug("Retrieved {TagCount} unique tags for chat {ChatId}", tags.Count, chatId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving tags for chat {ChatId}", chatId);
                throw;
            }

            return tags.AsReadOnly();
        }

        /// <summary>
        /// Обновляет теги существующей ссылки в подписках чата
        /// </summary>
        public async Task<bool> UpdateTagsAsync(long chatId, string url, IEnumerable<string> newTags, CancellationToken cancellationToken = default)
        {
            ValidateInput(url, nameof(url));
            if (chatId <= 0)
            {
                throw new ArgumentException("Chat ID must be greater than 0", nameof(chatId));
            }

            try
            {
                using (var connection = new NpgsqlConnection(_connectionString))
                {
                    await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                    using (var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false))
                    {
                        try
                        {
                            // Проверяем, существует ли ссылка с подпиской для этого чата
                            int linkId;
                            using (var cmd = connection.CreateCommand())
                            {
                                cmd.CommandText = @"
                                    SELECT l.id
                                    FROM links l
                                    INNER JOIN link_chat lc ON l.id = lc.link_id
                                    WHERE lc.chat_id = @chat_id AND l.url = @url";
                                cmd.Parameters.AddWithValue("chat_id", chatId);
                                cmd.Parameters.AddWithValue("url", url);

                                var result = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                                if (result == null || result == DBNull.Value)
                                {
                                    _logger.LogDebug("Link not found to update tags: {Url} for chat {ChatId}", url, chatId);
                                    return false;
                                }
                                linkId = (int)result;
                            }

                            // Удаляем старые теги
                            using (var cmd = connection.CreateCommand())
                            {
                                cmd.CommandText = @"DELETE FROM link_tag WHERE link_id = @link_id";
                                cmd.Parameters.AddWithValue("link_id", linkId);
                                await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                            }

                            // Добавляем новые теги
                            var tagList = newTags?.ToList() ?? new List<string>();
                            if (tagList.Count > 0)
                            {
                                var tagNames = tagList.Distinct();

                                foreach (var tagName in tagNames)
                                {
                                    int tagId;
                                    using (var cmd = connection.CreateCommand())
                                    {
                                        cmd.CommandText = @"
                                            INSERT INTO tags (name)
                                            VALUES (@name)
                                            ON CONFLICT (name) DO UPDATE SET name = EXCLUDED.name
                                            RETURNING id";
                                        cmd.Parameters.AddWithValue("name", tagName);
                                        var result = await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                                        tagId = result != null && result != DBNull.Value ? (int)result : 0;

                                        if (tagId == 0)
                                        {
                                            _logger.LogError("Failed to insert or retrieve tag: {TagName}", tagName);
                                            throw new InvalidOperationException($"Failed to get tag ID for '{tagName}'.");
                                        }
                                    }

                                    using (var cmd = connection.CreateCommand())
                                    {
                                        cmd.CommandText = @"
                                            INSERT INTO link_tag (link_id, tag_id)
                                            VALUES (@link_id, @tag_id)
                                            ON CONFLICT DO NOTHING";
                                        cmd.Parameters.AddWithValue("link_id", linkId);
                                        cmd.Parameters.AddWithValue("tag_id", tagId);
                                        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                                    }
                                }
                            }

                            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                            _logger.LogInformation("Tags updated for link: {Url} in chat {ChatId}", url, chatId);
                            return true;
                        }
                        catch (Exception ex)
                        {
                            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                            _logger.LogError(ex, "Error updating tags for link {Url} in chat {ChatId}", url, chatId);
                            throw;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unhandled exception in UpdateTagsAsync for URL: {Url}", url);
                throw;
            }
        }

        private static void ValidateInput(string input, string parameterName)
        {
            if (string.IsNullOrWhiteSpace(input))
            {
                throw new ArgumentException($"{parameterName} cannot be null or empty.", parameterName);
            }
        }
    }
}
