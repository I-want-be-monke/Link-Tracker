namespace LinkTracker.Tests.Helpers
{
    /// <summary>
    /// Xunit Fact для тестов, которые требуют Docker
    /// Тесты будут пропущены если Docker недоступен
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class DockerFact : FactAttribute
    {
        private static string? _skipReason;

        public DockerFact()
        {
            if (!DockerAvailabilityHelper.IsDockerAvailable)
            {
                _skipReason = DockerAvailabilityHelper.GetDockerUnavailableReason();
                Skip = _skipReason;
            }
        }
    }

    /// <summary>
    /// Xunit Theory для тестов, которые требуют Docker
    /// Тесты будут пропущены если Docker недоступен
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class DockerTheory : TheoryAttribute
    {
        private static string? _skipReason;

        public DockerTheory()
        {
            if (!DockerAvailabilityHelper.IsDockerAvailable)
            {
                _skipReason = DockerAvailabilityHelper.GetDockerUnavailableReason();
                Skip = _skipReason;
            }
        }
    }

    /// <summary>
    /// Xunit Fact для тестов, которые требуют PostgreSQL
    /// Тесты будут пропущены если база данных недоступна
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class DatabaseFact : FactAttribute
    {
        private static string? _skipReason;

        public DatabaseFact()
        {
            if (!DockerAvailabilityHelper.IsDatabaseAvailable)
            {
                _skipReason = DockerAvailabilityHelper.GetDatabaseUnavailableReason();
                Skip = _skipReason;
            }
        }
    }

    /// <summary>
    /// Xunit Theory для тестов, которые требуют PostgreSQL
    /// Тесты будут пропущены если база данных недоступна
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class DatabaseTheory : TheoryAttribute
    {
        private static string? _skipReason;

        public DatabaseTheory()
        {
            if (!DockerAvailabilityHelper.IsDatabaseAvailable)
            {
                _skipReason = DockerAvailabilityHelper.GetDatabaseUnavailableReason();
                Skip = _skipReason;
            }
        }
    }
}
