using Npgsql;

namespace LinkTracker.Scrapper.Repositories.SQL
{
    /// <summary>
    /// Репозиторий для управления чатами Telegram через SQL (PostgreSQL)
    /// </summary>
    public class SqlTelegramChatRepository : ITelegramChatRepository
    {
        private readonly string _connectionString;
        private readonly ILogger<SqlTelegramChatRepository> _logger;

        /// <summary>
        /// Инициализирует новый экземпляр репозитория
        /// </summary>
        /// <param name="connectionString">Строка подключения к PostgreSQL</param>
        /// <param name="logger">Логгер для записи событий</param>
        /// <exception cref="ArgumentNullException">Выброшено, если connectionString или logger равны null</exception>
        public SqlTelegramChatRepository(string connectionString, ILogger<SqlTelegramChatRepository> logger)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new ArgumentException("Connection string не может быть пустой", nameof(connectionString));
            }

            _connectionString = connectionString;
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// Добавляет новый чат Telegram асинхронно.
        /// При повторном добавлении обновляет поле <c>last_seen</c>
        /// </summary>
        /// <param name="chatId">ID чата в Telegram (должен быть больше 0)</param>
        /// <param name="cancellationToken">Токен отмены операции</param>
        /// <exception cref="ArgumentException">Выброшено, если chatId меньше или равен 0</exception>
        public async Task AddAsync(long chatId, CancellationToken cancellationToken = default)
        {
            if (chatId <= 0)
            {
                _logger.LogWarning("Попытка добавить чат с некорректным ID: {ChatId}", chatId);
                throw new ArgumentException("Chat ID должен быть больше 0", nameof(chatId));
            }

            try
            {
                using (var connection = new NpgsqlConnection(_connectionString))
                {
                    await connection.OpenAsync(cancellationToken);
                    await using (var cmd = connection.CreateCommand())
                    {
                        cmd.CommandText = @"
                            INSERT INTO chats (id, first_seen, last_seen)
                            VALUES (@id, @first_seen, @last_seen)
                            ON CONFLICT (id) DO UPDATE SET last_seen = EXCLUDED.last_seen";
                        cmd.Parameters.AddWithValue("id", chatId);
                        cmd.Parameters.AddWithValue("first_seen", DateTime.UtcNow);
                        cmd.Parameters.AddWithValue("last_seen", DateTime.UtcNow);
                        var affectedRows = await cmd.ExecuteNonQueryAsync(cancellationToken);

                        if (affectedRows > 0)
                        {
                            _logger.LogInformation("Чат {ChatId} успешно добавлен или обновлен", chatId);
                        }
                    }
                }
            }
            catch (NpgsqlException ex)
            {
                _logger.LogError(ex, "Ошибка PostgreSQL при добавлении чата {ChatId}. Состояние: {SqlState}, Сообщение: {ErrorMessage}",
                    chatId, ex.SqlState, ex.Message);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Неожиданная ошибка при добавлении чата {ChatId}: {ErrorMessage}", chatId, ex.Message);
                throw;
            }
        }

        /// <summary>
        /// Удаляет чат Telegram по ID асинхронно.
        /// Выбросит исключение если чат не существует
        /// </summary>
        /// <param name="chatId">ID чата в Telegram (должен быть больше 0)</param>
        /// <param name="cancellationToken">Токен отмены операции</param>
        /// <exception cref="ArgumentException">Выброшено, если chatId меньше или равен 0</exception>
        /// <exception cref="InvalidOperationException">Выброшено, если чат с указанным ID не найден</exception>
        public async Task RemoveAsync(long chatId, CancellationToken cancellationToken = default)
        {
            if (chatId <= 0)
            {
                _logger.LogWarning("Попытка удалить чат с некорректным ID: {ChatId}", chatId);
                throw new ArgumentException("Chat ID должен быть больше 0", nameof(chatId));
            }

            try
            {
                using (var connection = new NpgsqlConnection(_connectionString))
                {
                    await connection.OpenAsync(cancellationToken);
                    await using (var cmd = connection.CreateCommand())
                    {
                        cmd.CommandText = "DELETE FROM chats WHERE id = @id";
                        cmd.Parameters.AddWithValue("id", chatId);
                        var affectedRows = await cmd.ExecuteNonQueryAsync(cancellationToken);

                        if (affectedRows == 0)
                        {
                            _logger.LogWarning("Попытка удалить несуществующий чат {ChatId}", chatId);
                            throw new InvalidOperationException($"Чат с ID {chatId} не найден");
                        }

                        _logger.LogInformation("Чат {ChatId} успешно удален", chatId);
                    }
                }
            }
            catch (InvalidOperationException)
            {
                throw;
            }
            catch (NpgsqlException ex)
            {
                _logger.LogError(ex, "Ошибка PostgreSQL при удалении чата {ChatId}. Состояние: {SqlState}, Сообщение: {ErrorMessage}",
                    chatId, ex.SqlState, ex.Message);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Неожиданная ошибка при удалении чата {ChatId}: {ErrorMessage}", chatId, ex.Message);
                throw;
            }
        }

        /// <summary>
        /// Проверяет существование чата по ID асинхронно
        /// </summary>
        /// <param name="chatId">ID чата в Telegram</param>
        /// <param name="cancellationToken">Токен отмены операции</param>
        /// <returns>true если чат существует, иначе false</returns>
        public async Task<bool> ExistsAsync(long chatId, CancellationToken cancellationToken = default)
        {
            if (chatId <= 0)
            {
                return false;
            }

            try
            {
                using (var connection = new NpgsqlConnection(_connectionString))
                {
                    await connection.OpenAsync(cancellationToken);
                    await using (var cmd = connection.CreateCommand())
                    {
                        cmd.CommandText = "SELECT EXISTS(SELECT 1 FROM chats WHERE id = @id)";
                        cmd.Parameters.AddWithValue("id", chatId);
                        return (bool)(await cmd.ExecuteScalarAsync(cancellationToken))!;
                    }
                }
            }
            catch (NpgsqlException ex)
            {
                _logger.LogError(ex, "Ошибка PostgreSQL при проверке существования чата {ChatId}. Состояние: {SqlState}",
                    chatId, ex.SqlState);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Неожиданная ошибка при проверке существования чата {ChatId}: {ErrorMessage}",
                    chatId, ex.Message);
                throw;
            }
        }

        /// <summary>
        /// Получает все чаты отсортированные по ID асинхронно.
        /// Внимание: для больших объемов данных рекомендуется использовать пагинацию
        /// </summary>
        /// <param name="cancellationToken">Токен отмены операции</param>
        /// <returns>Список ID всех зарегистрированных чатов</returns>
        public async Task<List<long>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            var chats = new List<long>();

            try
            {
                using (var connection = new NpgsqlConnection(_connectionString))
                {
                    await connection.OpenAsync(cancellationToken);
                    await using (var cmd = connection.CreateCommand())
                    {
                        cmd.CommandText = "SELECT id FROM chats ORDER BY id";

                        await using (var reader = await cmd.ExecuteReaderAsync(cancellationToken))
                        {
                            while (await reader.ReadAsync(cancellationToken))
                            {
                                chats.Add(reader.GetInt64(0));
                            }
                        }
                    }
                }

                _logger.LogDebug("Получено {ChatCount} чатов из базы данных", chats.Count);
            }
            catch (NpgsqlException ex)
            {
                _logger.LogError(ex, "Ошибка PostgreSQL при получении списка чатов. Состояние: {SqlState}, Сообщение: {ErrorMessage}",
                    ex.SqlState, ex.Message);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Неожиданная ошибка при получении списка чатов: {ErrorMessage}", ex.Message);
                throw;
            }

            return chats;
        }

        /// <summary>
        /// Обновляет время последней активности чата асинхронно
        /// </summary>
        /// <param name="chatId">ID чата в Telegram (должен быть больше 0)</param>
        /// <param name="cancellationToken">Токен отмены операции</param>
        /// <exception cref="ArgumentException">Выброшено, если chatId меньше или равен 0</exception>
        /// <exception cref="InvalidOperationException">Выброшено, если чат с указанным ID не найден</exception>
        public async Task UpdateLastSeenAsync(long chatId, CancellationToken cancellationToken = default)
        {
            if (chatId <= 0)
            {
                _logger.LogWarning("Попытка обновить last_seen для чата с некорректным ID: {ChatId}", chatId);
                throw new ArgumentException("Chat ID должен быть больше 0", nameof(chatId));
            }

            try
            {
                using (var connection = new NpgsqlConnection(_connectionString))
                {
                    await connection.OpenAsync(cancellationToken);
                    await using (var cmd = connection.CreateCommand())
                    {
                        cmd.CommandText = "UPDATE chats SET last_seen = @last_seen WHERE id = @id";
                        cmd.Parameters.AddWithValue("id", chatId);
                        cmd.Parameters.AddWithValue("last_seen", DateTime.UtcNow);
                        var affectedRows = await cmd.ExecuteNonQueryAsync(cancellationToken);

                        if (affectedRows == 0)
                        {
                            _logger.LogWarning("Попытка обновить last_seen для несуществующего чата {ChatId}", chatId);
                            throw new InvalidOperationException($"Чат с ID {chatId} не найден");
                        }

                        _logger.LogDebug("Время последней активности чата {ChatId} успешно обновлено", chatId);
                    }
                }
            }
            catch (InvalidOperationException)
            {
                throw;
            }
            catch (NpgsqlException ex)
            {
                _logger.LogError(ex, "Ошибка PostgreSQL при обновлении last_seen для чата {ChatId}. Состояние: {SqlState}",
                    chatId, ex.SqlState);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Неожиданная ошибка при обновлении last_seen для чата {ChatId}: {ErrorMessage}",
                    chatId, ex.Message);
                throw;
            }
        }
    }
}