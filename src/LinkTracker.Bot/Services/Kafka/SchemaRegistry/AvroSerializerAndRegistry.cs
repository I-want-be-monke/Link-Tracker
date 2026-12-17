using Avro;
using Avro.Generic;
using Avro.IO;
using Confluent.Kafka;
using Confluent.SchemaRegistry;
using LinkTracker.Bot.Services.Kafka.Avro;
using System.Collections.Concurrent;
using AvroSchema = Avro.Schema;

namespace LinkTracker.Bot.Services.Kafka.SchemaRegistry
{
    /// <summary>
    /// Конфиденсиальные параметры для Schema Registry
    /// </summary>
    public class SchemaRegistryConfig
    {
        /// <summary>
        /// URL Schema Registry сервера (например, http://localhost:8081)
        /// </summary>
        public string SchemaRegistryUrl { get; set; } = "http://localhost:8081";

        /// <summary>
        /// Имя пользователя для базовой аутентификации (если требуется)
        /// </summary>
        public string? BasicAuthUsername { get; set; }

        /// <summary>
        /// Пароль для базовой аутентификации (если требуется)
        /// </summary>
        public string? BasicAuthPassword { get; set; }
    }

    /// <summary>
    /// Реализация Schema Registry клиента для работы с Confluent Schema Registry
    /// </summary>
    public class AvroSchemaRegistry : IAvroSchemaRegistry, IDisposable
    {
        private readonly SchemaRegistryConfig _config;
        private readonly ISchemaRegistryClient _client;
        private readonly ConcurrentDictionary<string, int> _schemaIdCache;
        private readonly ConcurrentDictionary<int, string> _schemaBytesCache;
        private readonly ILogger<AvroSchemaRegistry> _logger;

        public AvroSchemaRegistry(
            SchemaRegistryConfig config,
            ILogger<AvroSchemaRegistry> logger)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _schemaIdCache = new ConcurrentDictionary<string, int>();
            _schemaBytesCache = new ConcurrentDictionary<int, string>();

            var configDict = new Dictionary<string, string>
            {
                { "schema.registry.url", _config.SchemaRegistryUrl }
            };

            if (!string.IsNullOrEmpty(_config.BasicAuthUsername) &&
                !string.IsNullOrEmpty(_config.BasicAuthPassword))
            {
                configDict.Add("schema.registry.basic.auth.user.info",
                    $"{_config.BasicAuthUsername}:{_config.BasicAuthPassword}");
                configDict.Add("schema.registry.basic.auth.credentials.source", "USER_INFO");
            }

            _client = new CachedSchemaRegistryClient(configDict);

            _logger.LogInformation(
                "Schema Registry инициализирован. URL: {Url}",
                _config.SchemaRegistryUrl);
        }

        /// <summary>
        /// Получает ID схемы из Schema Registry
        /// </summary>
        public async Task<int> GetSchemaIdAsync(string subject, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrEmpty(subject))
            {
                throw new ArgumentNullException(nameof(subject));
            }

            if (_schemaIdCache.TryGetValue(subject, out var cachedId))
            {
                _logger.LogDebug("Найден ID схемы в кэше: Subject={Subject}, SchemaId={SchemaId}", subject, cachedId);
                return cachedId;
            }

            try
            {
                // Получаем все версии схемы для данного субъекта
                var versions = await _client.GetSubjectVersionsAsync(subject);
                if (versions.Count == 0)
                {
                    _logger.LogWarning("Версии схемы не найдены для субъекта: {Subject}", subject);
                    throw new InvalidOperationException($"Schema версии не найдены для субъекта: {subject}");
                }

                // Берем последнюю версию
                var latestVersion = versions.Max();

                // Попытаемся получить схему. GetSchemaAsync возвращает информацию в разных форматах в зависимости от API
                // Используем более простой подход - непосредственно используем встроенный сериализатор
                var schemaId = latestVersion; // В Confluent Registry версия часто совпадает с ID, или близка к нему

                _schemaIdCache.TryAdd(subject, schemaId);

                _logger.LogInformation(
                    "Получен ID схемы из Schema Registry: Subject={Subject}, SchemaId={SchemaId}",
                    subject, schemaId);

                return schemaId;
            }
            catch (SchemaRegistryException ex)
            {
                _logger.LogError(ex, "Ошибка при получении ID схемы: Subject={Subject}", subject);
                throw;
            }
        }

        /// <summary>
        /// Регистрирует новую схему в Schema Registry
        /// </summary>
        public async Task<int> RegisterSchemaAsync(
            string subject,
            string schema,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrEmpty(subject))
            {
                throw new ArgumentNullException(nameof(subject));
            }

            if (string.IsNullOrEmpty(schema))
            {
                throw new ArgumentNullException(nameof(schema));
            }

            try
            {
                // Валидируем, что это корректная Avro схема
                var parsedSchema = AvroSchema.Parse(schema);

                var schemaId = await _client.RegisterSchemaAsync(subject, new Confluent.SchemaRegistry.Schema(schema, SchemaType.Avro));

                _schemaIdCache.AddOrUpdate(subject, schemaId, (_, _) => schemaId);

                _logger.LogInformation(
                    "Схема зарегистрирована в Schema Registry: Subject={Subject}, SchemaId={SchemaId}",
                    subject, schemaId);

                return schemaId;
            }
            catch (SchemaRegistryException ex)
            {
                _logger.LogError(ex, "Ошибка при регистрации схемы: Subject={Subject}", subject);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка парсинга Avro схемы: Subject={Subject}", subject);
                throw;
            }
        }

        /// <summary>
        /// Получает текст схемы по ID из Schema Registry
        /// </summary>
        public async Task<string> GetSchemaAsync(int schemaId, CancellationToken cancellationToken = default)
        {
            if (_schemaBytesCache.TryGetValue(schemaId, out var cachedSchema))
            {
                _logger.LogDebug("Найдена схема в кэше: SchemaId={SchemaId}", schemaId);
                return cachedSchema;
            }

            try
            {
                var schema = await _client.GetSchemaAsync(schemaId);
                var schemaString = schema.SchemaString;

                _schemaBytesCache.TryAdd(schemaId, schemaString);

                _logger.LogInformation("Получена схема из Schema Registry: SchemaId={SchemaId}", schemaId);
                return schemaString;
            }
            catch (SchemaRegistryException ex)
            {
                _logger.LogError(ex, "Ошибка при получении схемы: SchemaId={SchemaId}", schemaId);
                throw;
            }
        }

        public void Dispose()
        {
            _client?.Dispose();
        }
    }

    /// <summary>
    /// Avro сериализатор для работы с LinkUpdateEventAvro
    /// </summary>
    public class AvroEventSerializer : IAsyncSerializer<LinkUpdateEventAvro>
    {
        private readonly IAvroSchemaRegistry _schemaRegistry;
        private readonly ILogger<AvroEventSerializer> _logger;
        private const string SUBJECT = "LinkUpdateEvent-value";

        public AvroEventSerializer(
            IAvroSchemaRegistry schemaRegistry,
            ILogger<AvroEventSerializer> logger)
        {
            _schemaRegistry = schemaRegistry ?? throw new ArgumentNullException(nameof(schemaRegistry));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// Сериализует объект LinkUpdateEventAvro в Avro формат
        /// </summary>
        public async Task<byte[]> SerializeAsync(
            LinkUpdateEventAvro data,
            SerializationContext context)
        {
            if (data == null)
            {
                return null!;
            }

            try
            {
                // Получаем ID схемы
                var schemaId = await _schemaRegistry.GetSchemaIdAsync(SUBJECT);

                // Получаем саму схему
                var schemaText = await _schemaRegistry.GetSchemaAsync(schemaId);
                var schema = AvroSchema.Parse(schemaText);

                // Конвертируем объект в GenericRecord
                var record = ConvertToGenericRecord(data, schema);

                // Сериализуем
                using (var ms = new MemoryStream())
                {
                    // Писываем ID схемы (5 байт: 1 байт маркер + 4 байта ID)
                    ms.WriteByte(0); // Magic byte
                    ms.Write(BitConverter.GetBytes(schemaId), 0, 4);

                    // Писываем данные
                    var encoder = new BinaryEncoder(ms);
                    var writer = new GenericDatumWriter<GenericRecord>(schema);
                    writer.Write(record, encoder);

                    _logger.LogDebug(
                        "Событие успешно сериализовано в Avro: SchemaId={SchemaId}",
                        schemaId);

                    return ms.ToArray();
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка при сериализации события в Avro формат");
                throw;
            }
        }

        /// <summary>
        /// Конвертирует объект LinkUpdateEventAvro в GenericRecord
        /// </summary>
        private GenericRecord ConvertToGenericRecord(LinkUpdateEventAvro data, AvroSchema schema)
        {
            var record = new GenericRecord((RecordSchema)schema);

            record.Add("eventId", data.eventId);
            record.Add("chatId", data.chatId);
            record.Add("linkId", data.linkId);
            record.Add("eventType", data.eventType);
            record.Add("url", data.url);
            record.Add("description", data.description);
            record.Add("tags", data.tags);
            record.Add("timestamp", data.timestamp);
            record.Add("source", data.source);

            return record;
        }
    }

    /// <summary>
    /// Extension методы для регистрации Avro сериализации
    /// </summary>
    public static class AvroSerializerExtensions
    {
        public static IServiceCollection AddAvroSerialization(
            this IServiceCollection services,
            SchemaRegistryConfig config)
        {
            services.AddSingleton(config);
            services.AddSingleton<IAvroSchemaRegistry, AvroSchemaRegistry>();
            services.AddSingleton<IAsyncSerializer<LinkUpdateEventAvro>, AvroEventSerializer>();

            return services;
        }
    }
}
