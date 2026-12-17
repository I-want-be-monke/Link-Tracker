namespace LinkTracker.Tests.Helpers
{
    /// <summary>
    /// Helper для проверки доступности Docker и других зависимостей для интеграционных тестов
    /// </summary>
    public static class DockerAvailabilityHelper
    {
        /// <summary>
        /// Проверить, доступен ли Docker на текущей машине
        /// </summary>
        private static readonly Lazy<bool> DockerAvailable = new(CheckDocker);
        public static bool IsDockerAvailable => DockerAvailable.Value;

        private static bool CheckDocker()
        {
            if (Environment.GetEnvironmentVariable("SKIP_DOCKER_TESTS") == "true")
            {
                return false;
            }

            try
            {
                var info = new System.Diagnostics.ProcessStartInfo("docker", "version --format {{.Server.Version}}")
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using var process = System.Diagnostics.Process.Start(info);
                return process != null && process.WaitForExit(10000) && process.ExitCode == 0;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// Проверить, доступна ли PostgreSQL база данных
        /// </summary>
        public static bool IsDatabaseAvailable
        {
            get
            {
                // Проверить переменную окружения для явного отключения DB тестов
                var skipDbTests = Environment.GetEnvironmentVariable("SKIP_DB_TESTS");
                if (skipDbTests == "true")
                {
                    return false;
                }

                try
                {
                    var connectionString = Environment.GetEnvironmentVariable("TEST_DB_CONNECTION")
                        ?? "Host=localhost;Port=5432;Database=linktracker_test;Username=postgres;Password=postgres";

                    using (var connection = new Npgsql.NpgsqlConnection(connectionString))
                    {
                        connection.Open();
                        connection.Close();
                        return true;
                    }
                }
                catch
                {
                    // База данных недоступна
                }

                return false;
            }
        }

        /// <summary>
        /// Получить причину недоступности Docker
        /// </summary>
        public static string GetDockerUnavailableReason()
        {
            var skipDockerTests = Environment.GetEnvironmentVariable("SKIP_DOCKER_TESTS");
            if (skipDockerTests == "true")
            {
                return "Docker tests disabled via SKIP_DOCKER_TESTS environment variable";
            }

            if (!IsDockerAvailable)
            {
                return "Docker is not available or not running";
            }

            return "Unknown";
        }

        /// <summary>
        /// Получить причину недоступности БД
        /// </summary>
        public static string GetDatabaseUnavailableReason()
        {
            var skipDbTests = Environment.GetEnvironmentVariable("SKIP_DB_TESTS");
            if (skipDbTests == "true")
            {
                return "Database tests disabled via SKIP_DB_TESTS environment variable";
            }

            if (!IsDatabaseAvailable)
            {
                return "Database is not available or not accessible";
            }

            return "Unknown";
        }
    }
}
