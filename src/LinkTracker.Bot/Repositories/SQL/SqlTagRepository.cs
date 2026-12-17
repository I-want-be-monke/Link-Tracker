using Npgsql;

namespace LinkTracker.Bot.Repositories.SQL
{
    /// <summary>
    /// Репозиторий для управления тегами через SQL (PostgreSQL)
    /// </summary>
    public class SqlTagRepository : ITagRepository
    {
        private readonly string _connectionString;
        private readonly ILogger<SqlTagRepository> _logger;

        public SqlTagRepository(string connectionString, ILogger<SqlTagRepository> logger)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// Добавляет новый тег асинхронно (если его ещё нет)
        /// </summary>
        public async Task AddAsync(string tagName, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(tagName);

            var normalizedTagName = tagName.Trim().ToLowerInvariant();

            try
            {
                await using (var connection = new NpgsqlConnection(_connectionString))
                {
                    await connection.OpenAsync(cancellationToken);
                    await using (var cmd = connection.CreateCommand())
                    {
                        cmd.CommandText = "INSERT INTO tags (name) VALUES (@name) ON CONFLICT (name) DO NOTHING";
                        cmd.Parameters.AddWithValue("name", normalizedTagName);
                        await cmd.ExecuteNonQueryAsync(cancellationToken);
                    }
                }

                _logger.LogInformation("Tag '{TagName}' successfully added", normalizedTagName);
            }
            catch (PostgresException ex) when (ex.SqlState == "23505") // Unique constraint violation
            {
                _logger.LogDebug("Tag '{TagName}' was added concurrently, ignoring duplicate", normalizedTagName);
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("Add operation was cancelled for tag '{TagName}'", normalizedTagName);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error adding tag '{TagName}'", normalizedTagName);
                throw;
            }
        }

        /// <summary>
        /// Удаляет тег по названию асинхронно, если он не связан с ссылками
        /// </summary>
        /// <returns>true, если тег был удалён; false, если тег не найден</returns>
        public async Task<bool> RemoveAsync(string tagName, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(tagName);

            var normalizedTagName = tagName.Trim().ToLowerInvariant();

            try
            {
                await using (var connection = new NpgsqlConnection(_connectionString))
                {
                    await connection.OpenAsync(cancellationToken);

                    // Атомарное удаление: проверка отсутствия связей и удаление в одном запросе
                    await using (var cmd = connection.CreateCommand())
                    {
                        cmd.CommandText = @"
                            DELETE FROM tags
                            WHERE name = @name
                              AND NOT EXISTS (
                                SELECT 1 FROM link_tag lt
                                WHERE lt.tag_id = tags.id
                              )
                            RETURNING id";
                        cmd.Parameters.AddWithValue("name", normalizedTagName);
                        var result = await cmd.ExecuteScalarAsync(cancellationToken);

                        if (result == null || result == DBNull.Value)
                        {
                            // Тег либо не существует, либо используется в link_tag
                            // Проверим, существует ли тег с этим именем
                            await using (var checkCmd = connection.CreateCommand())
                            {
                                checkCmd.CommandText = @"
                                    SELECT EXISTS(SELECT 1 FROM tags WHERE name = @name)";
                                checkCmd.Parameters.AddWithValue("name", normalizedTagName);
                                var checkResult = await checkCmd.ExecuteScalarAsync(cancellationToken);
                                var tagExists = Convert.ToBoolean(checkResult);

                                if (tagExists)
                                {
                                    _logger.LogWarning("Cannot remove tag '{TagName}' because it is associated with links", normalizedTagName);
                                    throw new InvalidOperationException(
                                        $"Tag '{normalizedTagName}' cannot be removed because it is associated with one or more links. " +
                                        "Remove the tag from all links first or delete the associated links.");
                                }
                            }

                            _logger.LogDebug("Tag '{TagName}' not found for removal", normalizedTagName);
                            return false;
                        }

                        _logger.LogInformation("Tag '{TagName}' successfully removed", normalizedTagName);
                        return true;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("Remove operation was cancelled for tag '{TagName}'", normalizedTagName);
                throw;
            }
            catch (InvalidOperationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error removing tag '{TagName}'", normalizedTagName);
                throw;
            }
        }

        /// <summary>
        /// Получает все теги отсортированные по названию асинхронно
        /// </summary>
        public async Task<List<string>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            var tags = new List<string>();

            try
            {
                await using (var connection = new NpgsqlConnection(_connectionString))
                {
                    await connection.OpenAsync(cancellationToken);
                    await using (var cmd = connection.CreateCommand())
                    {
                        cmd.CommandText = "SELECT name FROM tags ORDER BY name";
                        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
                        {
                            while (await reader.ReadAsync(cancellationToken))
                            {
                                tags.Add(reader.GetString(0));
                            }
                        }
                    }
                }

                _logger.LogDebug("Retrieved {TagCount} tags", tags.Count);
                return tags;
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("GetAll operation was cancelled");
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving all tags");
                throw;
            }
        }

        /// <summary>
        /// Проверяет существование тега асинхронно
        /// </summary>
        public async Task<bool> ExistsAsync(string tagName, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(tagName);

            var normalizedTagName = tagName.Trim().ToLowerInvariant();

            try
            {
                await using (var connection = new NpgsqlConnection(_connectionString))
                {
                    await connection.OpenAsync(cancellationToken);
                    await using (var cmd = connection.CreateCommand())
                    {
                        cmd.CommandText = "SELECT EXISTS(SELECT 1 FROM tags WHERE name = @name)";
                        cmd.Parameters.AddWithValue("name", normalizedTagName);
                        var result = await cmd.ExecuteScalarAsync(cancellationToken);
                        return Convert.ToBoolean(result);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("Exists operation was cancelled for tag '{TagName}'", normalizedTagName);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error checking existence of tag '{TagName}'", normalizedTagName);
                throw;
            }
        }
    }
}
