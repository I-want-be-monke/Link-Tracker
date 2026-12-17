using Confluent.Kafka;

namespace LinkTracker.Tests.Helpers
{
    /// <summary>
    /// Вспомогательный класс для работы с Kafka в тестах
    /// </summary>
    public class KafkaTestHelper
    {
        private readonly IProducer<string, string> _producer;
        private readonly IConsumer<string, string> _consumer;

        public KafkaTestHelper(string bootstrapServers = "localhost:9092", string groupId = "test-group")
        {
            var producerConfig = new ProducerConfig
            {
                BootstrapServers = bootstrapServers,
                Acks = Acks.All,
                CompressionType = CompressionType.Snappy,
                EnableIdempotence = true
            };

            var consumerConfig = new ConsumerConfig
            {
                BootstrapServers = bootstrapServers,
                GroupId = groupId,
                AutoOffsetReset = AutoOffsetReset.Earliest,
                EnableAutoCommit = false
            };

            _producer = new ProducerBuilder<string, string>(producerConfig).Build();
            _consumer = new ConsumerBuilder<string, string>(consumerConfig).Build();
        }

        /// <summary>
        /// Получает Kafka продьюсер
        /// </summary>
        public IProducer<string, string> GetProducer() => _producer;

        /// <summary>
        /// Получает Kafka консьюмер
        /// </summary>
        public IConsumer<string, string> GetConsumer() => _consumer;

        /// <summary>
        /// Отправляет сообщение в топик
        /// </summary>
        public async Task<DeliveryResult<string, string>> SendMessageAsync(string topic, string key, string value)
        {
            return await _producer.ProduceAsync(topic, new Message<string, string>
            {
                Key = key,
                Value = value
            });
        }

        /// <summary>
        /// Читает сообщение из топика
        /// </summary>
        public ConsumeResult<string, string>? ConsumeMessage(string topic, TimeSpan timeout)
        {
            _consumer.Subscribe(topic);
            return _consumer.Consume(timeout);
        }

        /// <summary>
        /// Освобождает ресурсы
        /// </summary>
        public void Dispose()
        {
            _producer?.Dispose();
            _consumer?.Dispose();
        }
    }
}
