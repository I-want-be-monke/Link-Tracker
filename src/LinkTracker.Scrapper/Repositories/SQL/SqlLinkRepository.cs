using LinkTracker.Scrapper.Models;
using Npgsql;

namespace LinkTracker.Scrapper.Repositories.SQL
{
    /// <summary>
    /// Репозиторий для управления ссылками через SQL (PostgreSQL)
    /// </summary>
    public class SqlLinkRepository : ILinkRepository
    {
        private readonly string _connectionString;
        private readonly ILogger<SqlLinkRepository> _logger;

        /// <summary>
        /// Статус ссылки - активна
        /// </summary>
        private const int LinkStatusActive = 0;

        public SqlLinkRepository(string connectionString, ILogger<SqlLinkRepository> logger)
        {
            _connectionString = connectionString;
            _logger = logger;
        }

        /// <summary>
        /// Добавляет новую ссылку с тегами и подписку чата асинхронно
        /// </summary>
        /// <param name="chatId">ID чата</param>
        /// <param name="url">URL ссылки</param>
        /// <param name="tags">Теги, разделённые запятой</param>
        /// <param name="cancellationToken">Токен отмены</param>
        public async Task AddAsync(long chatId, string url, string? tags, CancellationToken cancellationToken = default)
        {
            if (chatId <= 0)
            {
                throw new ArgumentException("Chat ID должен быть больше 0", nameof(chatId));
            }

            if (string.IsNullOrWhiteSpace(url))
            {
                throw new ArgumentException("URL не может быть пустым", nameof(url));
            }

            url = url.Trim();

            using (var connection = new NpgsqlConnection(_connectionString))
            {
                await connection.OpenAsync(cancellationToken);
                await using (var transaction = await connection.BeginTransactionAsync(cancellationToken))
                {
                    try
                    {
                        // Получаем или создаём ссылку (upsert - избегаем race condition)
                        int linkId;
                        await using (var cmd = connection.CreateCommand())
                        {
                            cmd.CommandText = @"
                                INSERT INTO links (url, added_at, status)
                                VALUES (@url, @added_at, @status)
                                ON CONFLICT (url) DO UPDATE SET url = @url
                                RETURNING id";
                            cmd.Parameters.AddWithValue("url", url);
                            cmd.Parameters.AddWithValue("added_at", DateTime.UtcNow);
                            cmd.Parameters.AddWithValue("status", LinkStatusActive);
                            linkId = Convert.ToInt32(await cmd.ExecuteScalarAsync(cancellationToken));
                        }

                        // Создаём подписку чата на ссылку (ON CONFLICT DO NOTHING для дубликатов)
                        await using (var cmd = connection.CreateCommand())
                        {
                            cmd.CommandText = @"
                                INSERT INTO link_chat (link_id, chat_id)
                                VALUES (@link_id, @chat_id)
                                ON CONFLICT DO NOTHING";
                            cmd.Parameters.AddWithValue("link_id", linkId);
                            cmd.Parameters.AddWithValue("chat_id", chatId);
                            await cmd.ExecuteNonQueryAsync(cancellationToken);
                        }

                        // Добавляем теги, если они указаны (оптимизированное добавление)
                        if (!string.IsNullOrWhiteSpace(tags))
                        {
                            var tagNames = tags.Split(',', StringSplitOptions.RemoveEmptyEntries)
                                .Select(t => t.Trim())
                                .Where(t => !string.IsNullOrEmpty(t))
                                .Distinct()
                                .ToList();

                            if (tagNames.Count > 0)
                            {
                                // Получаем или создаём все теги одним запросом
                                var tagIds = await GetOrCreateTagsAsync(connection, tagNames, cancellationToken);

                                // Вставляем связи link_tag одним запросом
                                if (tagIds.Count > 0)
                                {
                                    await using (var cmd = connection.CreateCommand())
                                    {
                                        var values = string.Join(", ", tagIds.Select((tagId, i) => $"(@link_id, @tag_id_{i})"));
                                        cmd.CommandText = $@"
                                            INSERT INTO link_tag (link_id, tag_id)
                                            VALUES {values}
                                            ON CONFLICT DO NOTHING";
                                        cmd.Parameters.AddWithValue("link_id", linkId);
                                        for (int i = 0; i < tagIds.Count; i++)
                                        {
                                            cmd.Parameters.AddWithValue($"tag_id_{i}", tagIds[i]);
                                        }
                                        await cmd.ExecuteNonQueryAsync(cancellationToken);
                                    }
                                }
                            }
                        }

                        await transaction.CommitAsync(cancellationToken);
                    }
                    catch (NpgsqlException ex)
                    {
                        await transaction.RollbackAsync(cancellationToken);
                        _logger.LogError(ex, "Ошибка при добавлении ссылки. ChatId: {ChatId}, URL: {Url}", chatId, url);
                        throw;
                    }
                    catch (Exception ex)
                    {
                        await transaction.RollbackAsync(cancellationToken);
                        _logger.LogError(ex, "Неожиданная ошибка при добавлении ссылки. ChatId: {ChatId}, URL: {Url}", chatId, url);
                        throw;
                    }
                }
            }
        }

        /// <summary>
        /// Получает или создаёт теги в БД
        /// </summary>
        private async Task<List<int>> GetOrCreateTagsAsync(NpgsqlConnection connection, List<string> tagNames, CancellationToken cancellationToken)
        {
            var tagIds = new List<int>();

            // Получаем существующие теги
            var existingTags = new Dictionary<string, int>();
            await using (var cmd = connection.CreateCommand())
            {
                cmd.CommandText = $@"
                    SELECT id, name FROM tags
                    WHERE name = ANY(@tag_names)";
                cmd.Parameters.AddWithValue("tag_names", tagNames.ToArray());

                await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
                {
                    while (await reader.ReadAsync(cancellationToken))
                    {
                        existingTags[reader.GetString(1)] = reader.GetInt32(0);
                    }
                }
            }

            // Добавляем существующие теги в результат
            foreach (var tagName in tagNames)
            {
                if (existingTags.TryGetValue(tagName, out var tagId))
                {
                    tagIds.Add(tagId);
                }
            }

            // Создаём новые теги
            var newTagNames = tagNames.Where(t => !existingTags.ContainsKey(t)).ToList();
            if (newTagNames.Count > 0)
            {
                await using (var cmd = connection.CreateCommand())
                {
                    var values = string.Join(", ", newTagNames.Select((_, i) => $"(@tag_name_{i})"));
                    cmd.CommandText = $@"
                        INSERT INTO tags (name)
                        VALUES {values}
                        RETURNING id";
                    for (int i = 0; i < newTagNames.Count; i++)
                    {
                        cmd.Parameters.AddWithValue($"tag_name_{i}", newTagNames[i]);
                    }

                    await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
                    {
                        while (await reader.ReadAsync(cancellationToken))
                        {
                            tagIds.Add(reader.GetInt32(0));
                        }
                    }
                }
            }

            return tagIds;
        }

        /// <summary>
        /// Удаляет ссылку и подписку чата асинхронно
        /// </summary>
        /// <param name="chatId">ID чата</param>
        /// <param name="url">URL ссылки</param>
        /// <param name="cancellationToken">Токен отмены</param>
        public async Task RemoveAsync(long chatId, string url, CancellationToken cancellationToken = default)
        {
            if (chatId <= 0)
            {
                throw new ArgumentException("Chat ID должен быть больше 0", nameof(chatId));
            }

            if (string.IsNullOrWhiteSpace(url))
            {
                throw new ArgumentException("URL не может быть пустым", nameof(url));
            }

            url = url.Trim();

            using (var connection = new NpgsqlConnection(_connectionString))
            {
                await connection.OpenAsync(cancellationToken);
                await using (var transaction = await connection.BeginTransactionAsync(cancellationToken))
                {
                    try
                    {
                        int? linkId = null;
                        await using (var cmd = connection.CreateCommand())
                        {
                            cmd.CommandText = "SELECT id FROM links WHERE url = @url LIMIT 1";
                            cmd.Parameters.AddWithValue("url", url);
                            var result = await cmd.ExecuteScalarAsync(cancellationToken);
                            if (result != null)
                            {
                                linkId = Convert.ToInt32(result);
                            }
                        }

                        if (linkId.HasValue)
                        {
                            // Удаляем подписку чата на ссылку
                            await using (var cmd = connection.CreateCommand())
                            {
                                cmd.CommandText = @"
                                    DELETE FROM link_chat
                                    WHERE link_id = @link_id AND chat_id = @chat_id";
                                cmd.Parameters.AddWithValue("link_id", linkId.Value);
                                cmd.Parameters.AddWithValue("chat_id", chatId);
                                await cmd.ExecuteNonQueryAsync(cancellationToken);
                            }

                            // Проверяем количество оставшихся подписок на ссылку
                            int subscriptionCount = 0;
                            await using (var cmd = connection.CreateCommand())
                            {
                                cmd.CommandText = "SELECT COUNT(*) FROM link_chat WHERE link_id = @link_id";
                                cmd.Parameters.AddWithValue("link_id", linkId.Value);
                                subscriptionCount = Convert.ToInt32(await cmd.ExecuteScalarAsync(cancellationToken));
                            }

                            // Если подписок нет, удаляем ссылку и связанные теги
                            if (subscriptionCount == 0)
                            {
                                // Удаляем связи в link_tag
                                await using (var cmd = connection.CreateCommand())
                                {
                                    cmd.CommandText = "DELETE FROM link_tag WHERE link_id = @id";
                                    cmd.Parameters.AddWithValue("id", linkId.Value);
                                    await cmd.ExecuteNonQueryAsync(cancellationToken);
                                }

                                // Удаляем саму ссылку
                                await using (var cmd = connection.CreateCommand())
                                {
                                    cmd.CommandText = "DELETE FROM links WHERE id = @id";
                                    cmd.Parameters.AddWithValue("id", linkId.Value);
                                    await cmd.ExecuteNonQueryAsync(cancellationToken);
                                }
                            }
                        }

                        await transaction.CommitAsync(cancellationToken);
                    }
                    catch (NpgsqlException ex)
                    {
                        await transaction.RollbackAsync(cancellationToken);
                        _logger.LogError(ex, "Ошибка при удалении ссылки. ChatId: {ChatId}, URL: {Url}", chatId, url);
                        throw;
                    }
                    catch (Exception ex)
                    {
                        await transaction.RollbackAsync(cancellationToken);
                        _logger.LogError(ex, "Неожиданная ошибка при удалении ссылки. ChatId: {ChatId}, URL: {Url}", chatId, url);
                        throw;
                    }
                }
            }
        }

        /// <summary>
        /// Получает все ссылки асинхронно
        /// </summary>
        /// <param name="cancellationToken">Токен отмены</param>
        /// <returns>Список ссылок</returns>
        public async Task<List<Link>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            var links = new List<Link>();

            try
            {
                using (var connection = new NpgsqlConnection(_connectionString))
                {
                    await connection.OpenAsync(cancellationToken);
                    await using (var cmd = connection.CreateCommand())
                    {
                        cmd.CommandText = @"
                            SELECT id, url, added_at, checked_at, last_updated_at, status
                            FROM links
                            ORDER BY added_at DESC";

                        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
                        {
                            while (await reader.ReadAsync(cancellationToken))
                            {
                                links.Add(new Link
                                {
                                    Id = reader.GetInt32(0),
                                    Url = reader.GetString(1),
                                    AddedAt = reader.GetDateTime(2),
                                    CheckedAt = reader.IsDBNull(3) ? null : reader.GetDateTime(3),
                                    LastKnownUpdate = reader.IsDBNull(4) ? null : reader.GetDateTime(4),
                                    Status = reader.GetInt32(5)
                                });
                            }
                        }
                    }
                }
            }
            catch (NpgsqlException ex)
            {
                _logger.LogError(ex, "Ошибка при получении всех ссылок из БД");
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Неожиданная ошибка при получении всех ссылок");
                throw;
            }

            return links;
        }

        /// <summary>
        /// Получает все ссылки для конкретного чата асинхронно
        /// </summary>
        /// <param name="chatId">ID чата</param>
        /// <param name="cancellationToken">Токен отмены</param>
        /// <returns>Список ссылок</returns>
        public async Task<List<Link>> GetByChatIdAsync(long chatId, CancellationToken cancellationToken = default)
        {
            if (chatId <= 0)
            {
                throw new ArgumentException("Chat ID должен быть больше 0", nameof(chatId));
            }

            var links = new List<Link>();

            try
            {
                using (var connection = new NpgsqlConnection(_connectionString))
                {
                    await connection.OpenAsync(cancellationToken);
                    await using (var cmd = connection.CreateCommand())
                    {
                        cmd.CommandText = @"
                            SELECT l.id, l.url, l.added_at, l.checked_at, l.last_updated_at, l.status
                            FROM links l
                            INNER JOIN link_chat lc ON l.id = lc.link_id
                            WHERE lc.chat_id = @chat_id
                            ORDER BY l.added_at DESC";
                        cmd.Parameters.AddWithValue("chat_id", chatId);

                        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
                        {
                            while (await reader.ReadAsync(cancellationToken))
                            {
                                links.Add(new Link
                                {
                                    Id = reader.GetInt32(0),
                                    Url = reader.GetString(1),
                                    AddedAt = reader.GetDateTime(2),
                                    CheckedAt = reader.IsDBNull(3) ? null : reader.GetDateTime(3),
                                    LastKnownUpdate = reader.IsDBNull(4) ? null : reader.GetDateTime(4),
                                    Status = reader.GetInt32(5)
                                });
                            }
                        }
                    }
                }
            }
            catch (NpgsqlException ex)
            {
                _logger.LogError(ex, "Ошибка при получении ссылок для чата. ChatId: {ChatId}", chatId);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Неожиданная ошибка при получении ссылок для чата. ChatId: {ChatId}", chatId);
                throw;
            }

            return links;
        }

        /// <summary>
        /// Проверяет наличие ссылки в подписках чата асинхронно
        /// </summary>
        /// <param name="chatId">ID чата</param>
        /// <param name="url">URL ссылки</param>
        /// <param name="cancellationToken">Токен отмены</param>
        /// <returns>true, если ссылка существует; иначе false</returns>
        public async Task<bool> ExistsAsync(long chatId, string url, CancellationToken cancellationToken = default)
        {
            if (chatId <= 0)
            {
                throw new ArgumentException("Chat ID должен быть больше 0", nameof(chatId));
            }

            if (string.IsNullOrWhiteSpace(url))
            {
                throw new ArgumentException("URL не может быть пустым", nameof(url));
            }

            url = url.Trim();

            try
            {
                using (var connection = new NpgsqlConnection(_connectionString))
                {
                    await connection.OpenAsync(cancellationToken);
                    await using (var cmd = connection.CreateCommand())
                    {
                        cmd.CommandText = @"
                            SELECT COUNT(*) > 0
                            FROM links l
                            INNER JOIN link_chat lc ON l.id = lc.link_id
                            WHERE lc.chat_id = @chat_id AND l.url = @url";
                        cmd.Parameters.AddWithValue("chat_id", chatId);
                        cmd.Parameters.AddWithValue("url", url);

                        return (bool)(await cmd.ExecuteScalarAsync(cancellationToken))!;
                    }
                }
            }
            catch (NpgsqlException ex)
            {
                _logger.LogError(ex, "Ошибка при проверке существования ссылки. ChatId: {ChatId}, URL: {Url}", chatId, url);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Неожиданная ошибка при проверке существования ссылки. ChatId: {ChatId}, URL: {Url}", chatId, url);
                throw;
            }
        }

        /// <summary>
        /// Обновляет время последней проверки ссылки асинхронно
        /// </summary>
        /// <param name="linkId">ID ссылки</param>
        /// <param name="cancellationToken">Токен отмены</param>
        /// <returns>true, если запись была обновлена; иначе false</returns>
        public async Task<bool> UpdateLastCheckedAtAsync(int linkId, CancellationToken cancellationToken = default)
        {
            if (linkId <= 0)
            {
                throw new ArgumentException("Link ID должен быть больше 0", nameof(linkId));
            }

            try
            {
                using (var connection = new NpgsqlConnection(_connectionString))
                {
                    await connection.OpenAsync(cancellationToken);
                    await using (var cmd = connection.CreateCommand())
                    {
                        cmd.CommandText = @"
                            UPDATE links
                            SET checked_at = @checked_at
                            WHERE id = @id";
                        cmd.Parameters.AddWithValue("id", linkId);
                        cmd.Parameters.AddWithValue("checked_at", DateTime.UtcNow);

                        int rowsAffected = await cmd.ExecuteNonQueryAsync(cancellationToken);
                        return rowsAffected > 0;
                    }
                }
            }
            catch (NpgsqlException ex)
            {
                _logger.LogError(ex, "Ошибка при обновлении времени проверки ссылки. LinkId: {LinkId}", linkId);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Неожиданная ошибка при обновлении времени проверки ссылки. LinkId: {LinkId}", linkId);
                throw;
            }
        }

        /// <summary>
        /// Updates the last known remote update time for a link
        /// </summary>
        /// <param name="linkId">Link ID</param>
        /// <param name="lastKnownUpdate">The last known update time from the remote source</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>true if the record was updated; otherwise false</returns>
        public async Task<bool> UpdateLastKnownUpdateAsync(int linkId, DateTime? lastKnownUpdate, CancellationToken cancellationToken = default)
        {
            if (linkId <= 0)
            {
                throw new ArgumentException("Link ID должен быть больше 0", nameof(linkId));
            }

            try
            {
                using (var connection = new NpgsqlConnection(_connectionString))
                {
                    await connection.OpenAsync(cancellationToken);
                    await using (var cmd = connection.CreateCommand())
                    {
                        cmd.CommandText = @"
                            UPDATE links
                            SET last_updated_at = @last_updated_at
                            WHERE id = @id";
                        cmd.Parameters.AddWithValue("id", linkId);
                        cmd.Parameters.AddWithValue("last_updated_at", lastKnownUpdate ?? DateTime.UtcNow);

                        int rowsAffected = await cmd.ExecuteNonQueryAsync(cancellationToken);
                        return rowsAffected > 0;
                    }
                }
            }
            catch (NpgsqlException ex)
            {
                _logger.LogError(ex, "Error updating last known update time for link. LinkId: {LinkId}", linkId);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error updating last known update time for link. LinkId: {LinkId}", linkId);
                throw;
            }
        }
    }
}
