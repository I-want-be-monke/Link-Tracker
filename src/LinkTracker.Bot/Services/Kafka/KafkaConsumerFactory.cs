using Confluent.Kafka;

namespace LinkTracker.Bot.Services.Kafka
{
    /// <summary>
    /// Фабрика для создания Kafka консьюмера для сервиса Bot
    /// </summary>
    public class KafkaConsumerFactory
    {
        /// <summary>
        /// Создает Kafka консьюмер с указанной конфигурацией
        /// </summary>
        public static IConsumer<string, string> CreateConsumer(string bootstrapServers, string groupId)
        {
            var config = new ConsumerConfig
            {
                BootstrapServers = bootstrapServers,
                GroupId = groupId,
                AutoOffsetReset = AutoOffsetReset.Earliest,
                EnableAutoCommit = false,
                SessionTimeoutMs = 30000,
                MaxPollIntervalMs = 300000,
                ConnectionsMaxIdleMs = 540000,
                ReconnectBackoffMs = 50,
                ReconnectBackoffMaxMs = 1000,
                ApiVersionRequest = true,
                ApiVersionRequestTimeoutMs = 10000,
                SocketTimeoutMs = 60000,
                SocketKeepaliveEnable = true,
                BrokerVersionFallback = "0.10"
            };

            return new ConsumerBuilder<string, string>(config).Build();
        }
    }
}
