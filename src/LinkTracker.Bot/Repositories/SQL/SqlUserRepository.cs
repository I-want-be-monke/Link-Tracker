using Npgsql;

namespace LinkTracker.Bot.Repositories.SQL
{
    /// <summary>
    /// Repository for managing users via SQL (PostgreSQL)
    /// </summary>
    public class SqlUserRepository : IUserRepository
    {
        private readonly string _connectionString;
        private readonly ILogger<SqlUserRepository> _logger;

        public SqlUserRepository(string connectionString, ILogger<SqlUserRepository> logger)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// Adds a new user or updates an existing one.
        /// </summary>
        /// <param name="userId">The unique identifier of the user (must be positive).</param>
        /// <param name="username">The username to set. If null or empty string, the existing username is preserved.</param>
        /// <param name="cancellationToken">Cancellation token for async operations.</param>
        public async ValueTask AddOrUpdateAsync(long userId, string username, CancellationToken cancellationToken = default)
        {
            if (userId <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(userId), "User ID must be positive.");
            }

            try
            {
                await using (var connection = new NpgsqlConnection(_connectionString))
                {
                    await connection.OpenAsync(cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();

                    using (var cmd = connection.CreateCommand())
                    {
                        cmd.CommandText = @"
                            INSERT INTO chats (id, username, first_seen, last_seen)
                            VALUES (@id, @username, @first_seen, @last_seen)
                            ON CONFLICT (id) DO UPDATE SET
                                username = COALESCE(NULLIF(@username, ''), chats.username),
                                last_seen = @last_seen";
                        cmd.Parameters.AddWithValue("id", userId);
                        cmd.Parameters.AddWithValue("username", username ?? (object)DBNull.Value);
                        cmd.Parameters.AddWithValue("first_seen", DateTime.UtcNow);
                        cmd.Parameters.AddWithValue("last_seen", DateTime.UtcNow);

                        await cmd.ExecuteNonQueryAsync(cancellationToken);

                        if (!string.IsNullOrEmpty(username))
                        {
                            _logger.LogInformation("User {UserId} added or updated with username {Username}", userId, username);
                        }
                        else
                        {
                            _logger.LogDebug("User {UserId} updated (username unchanged)", userId);
                        }
                    }
                }
            }
            catch (NpgsqlException ex)
            {
                _logger.LogError(ex, "PostgreSQL error while saving user {UserId}", userId);
                throw;
            }
            catch (OperationCanceledException ex)
            {
                _logger.LogWarning(ex, "AddOrUpdateAsync operation for user {UserId} was cancelled", userId);
                throw;
            }
        }

        /// <summary>
        /// Checks whether a user with the specified ID exists.
        /// </summary>
        /// <param name="userId">The unique identifier of the user (must be positive).</param>
        /// <param name="cancellationToken">Cancellation token for async operations.</param>
        /// <returns>true if the user exists; otherwise, false.</returns>
        public async ValueTask<bool> ContainsAsync(long userId, CancellationToken cancellationToken = default)
        {
            if (userId <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(userId), "User ID must be positive.");
            }

            try
            {
                await using (var connection = new NpgsqlConnection(_connectionString))
                {
                    await connection.OpenAsync(cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();

                    using (var cmd = connection.CreateCommand())
                    {
                        cmd.CommandText = "SELECT EXISTS(SELECT 1 FROM chats WHERE id = @id)";
                        cmd.Parameters.AddWithValue("id", userId);
                        var result = await cmd.ExecuteScalarAsync(cancellationToken);
                        return result is bool b ? b : false;
                    }
                }
            }
            catch (OperationCanceledException ex)
            {
                _logger.LogWarning(ex, "ContainsAsync operation for user {UserId} was cancelled", userId);
                throw;
            }
        }
    }
}
