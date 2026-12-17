using Testcontainers.Kafka;

namespace LinkTracker.Tests.Helpers
{
    /// <summary>
    /// Fixture для поднятия контейнера Kafka в тестах
    /// </summary>
    public class KafkaContainerFixture : IAsyncLifetime
    {
        private KafkaContainer? _container;

        /// <summary>
        /// Bootstrap servers для подключения к Kafka
        /// </summary>
        public string BootstrapServers { get; private set; } = string.Empty;

        public KafkaContainerFixture()
        {
            if (DockerAvailabilityHelper.IsDockerAvailable)
            {
                InitializeContainer();
            }
        }

        private void InitializeContainer()
        {
            try
            {
                _container = new KafkaBuilder()
                    .WithCleanUp(true)
                    .Build();
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Failed to create Kafka container. Ensure Docker is running and accessible.", ex);
            }
        }

        /// <summary>
        /// Инициализация контейнера при запуске теста
        /// </summary>
        public async Task InitializeAsync()
        {
            if (_container == null)
            {
                return;
            }

            try
            {
                await _container!.StartAsync();
                // Извлекаем адрес bootstrap servers из запущенного контейнера
                var hostname = _container.Hostname;
                var port = _container.GetMappedPublicPort(9092);
                BootstrapServers = $"{hostname}:{port}";
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"Failed to start Kafka container: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// Остановка и удаление контейнера после теста
        /// </summary>
        public async Task DisposeAsync()
        {
            if (_container != null)
            {
                try
                {
                    await _container.StopAsync();
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Error stopping Kafka container: {ex.Message}");
                }
            }
        }
    }

    /// <summary>
    /// Коллекция тестов, использующих общий Kafka контейнер
    /// Позволяет сэкономить время на запуск контейнера - поднимается один раз для всех тестов
    /// </summary>
    [CollectionDefinition("Kafka collection")]
    public class KafkaCollection : ICollectionFixture<KafkaContainerFixture>
    {
        // Этот класс не содержит тестов, используется только для определения коллекции
    }
}
