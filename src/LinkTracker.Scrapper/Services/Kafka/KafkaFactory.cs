using Confluent.Kafka;
using LinkTracker.Scrapper.Configuration;

namespace LinkTracker.Scrapper.Services.Kafka
{
    /// <summary>
    /// Фабрика для создания Kafka продьюсера
    /// </summary>
    public static class KafkaProducerFactory
    {
        /// <summary>
        /// Создает Kafka продьюсер с указанной конфигурацией
        /// </summary>
        public static IProducer<string, string> CreateProducer(KafkaSettings settings)
        {
            var config = new ProducerConfig
            {
                BootstrapServers = settings.BootstrapServers,
                Acks = Acks.All, // Ждет подтверждения от всех синхронизированных реплик
                MessageTimeoutMs = settings.OperationTimeoutMs,
                CompressionType = CompressionType.Snappy,
                // Обеспечивает упорядочивание на раздел
                EnableIdempotence = true
            };

            return new ProducerBuilder<string, string>(config).Build();
        }
    }

    /// <summary>
    /// Фабрика для создания Kafka консьюмера
    /// </summary>
    public static class KafkaConsumerFactory
    {
        /// <summary>
        /// Создает Kafka консьюмер с указанной конфигурацией
        /// </summary>
        public static IConsumer<string, string> CreateConsumer(KafkaSettings settings)
        {
            var config = new ConsumerConfig
            {
                BootstrapServers = settings.BootstrapServers,
                GroupId = settings.ConsumerGroupId,
                AutoOffsetReset = AutoOffsetReset.Earliest,
                EnableAutoCommit = false,
                SessionTimeoutMs = 30000,
                MaxPollIntervalMs = 300000
            };

            return new ConsumerBuilder<string, string>(config).Build();
        }
    }
}
