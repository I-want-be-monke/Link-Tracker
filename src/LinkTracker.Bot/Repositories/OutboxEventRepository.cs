using LinkTracker.Bot.Data;
using LinkTracker.Bot.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace LinkTracker.Bot.Repositories
{
    /// <summary>
    /// Интерфейс репозитория для работы с Outbox событиями
    /// </summary>
    public interface IOutboxEventRepository
    {
        /// <summary>
        /// Добавляет новое событие в Outbox
        /// </summary>
        Task<OutboxEvent> AddAsync(OutboxEvent @event, CancellationToken cancellationToken = default);

        /// <summary>
        /// Получает события, готовые к отправке (статус Pending и время пришло)
        /// </summary>
        Task<List<OutboxEvent>> GetPendingEventsAsync(int maxCount = 100, CancellationToken cancellationToken = default);

        /// <summary>
        /// Обновляет статус события после отправки в Kafka
        /// </summary>
        Task UpdateStatusAsync(long eventId, OutboxEventStatus status, string? kafkaMessageId = null, CancellationToken cancellationToken = default);

        /// <summary>
        /// Обновляет информацию о ошибке и следующей попытке
        /// </summary>
        Task UpdateRetryInfoAsync(long eventId, string errorMessage, int retryCount, DateTime? nextRetryAt, CancellationToken cancellationToken = default);

        /// <summary>
        /// Получает событие по ID
        /// </summary>
        Task<OutboxEvent?> GetByIdAsync(long eventId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Удаляет старые успешно отправленные события (старше указанного времени)
        /// </summary>
        Task<int> DeleteOldSentEventsAsync(TimeSpan olderThan, CancellationToken cancellationToken = default);

        /// <summary>
        /// Получает события для конкретного чата
        /// </summary>
        Task<List<OutboxEvent>> GetByChatIdAsync(long chatId, OutboxEventStatus? status = null, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Реализация репозитория для работы с Outbox событиями в ORM
    /// </summary>
    public class OutboxEventRepository : IOutboxEventRepository
    {
        private readonly LinkTrackerDbContext _context;
        private readonly ILogger<OutboxEventRepository> _logger;

        public OutboxEventRepository(
            LinkTrackerDbContext context,
            ILogger<OutboxEventRepository> logger)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task<OutboxEvent> AddAsync(OutboxEvent @event, CancellationToken cancellationToken = default)
        {
            if (@event == null)
            {
                throw new ArgumentNullException(nameof(@event));
            }

            @event.CreatedAt = DateTime.UtcNow;
            @event.UpdatedAt = DateTime.UtcNow;
            @event.Status = OutboxEventStatus.Pending;
            @event.NextRetryAt = DateTime.UtcNow;

            _context.OutboxEvents.Add(@event);
            await _context.SaveChangesAsync(cancellationToken);

            _logger.LogInformation(
                "Outbox событие добавлено: EventId={EventId}, ChatId={ChatId}, EventType={EventType}",
                @event.Id, @event.ChatId, @event.EventType);

            return @event;
        }

        public async Task<List<OutboxEvent>> GetPendingEventsAsync(int maxCount = 100, CancellationToken cancellationToken = default)
        {
            var now = DateTime.UtcNow;

            var events = await _context.OutboxEvents
                .Where(e => e.Status == OutboxEventStatus.Pending &&
                           (e.NextRetryAt == null || e.NextRetryAt <= now) &&
                           e.RetryCount < e.MaxRetries)
                .OrderBy(e => e.CreatedAt)
                .Take(maxCount)
                .ToListAsync(cancellationToken);

            _logger.LogInformation(
                "Получено {Count} событий для обработки из Outbox",
                events.Count);

            return events;
        }

        public async Task UpdateStatusAsync(
            long eventId,
            OutboxEventStatus status,
            string? kafkaMessageId = null,
            CancellationToken cancellationToken = default)
        {
            var @event = await _context.OutboxEvents.FindAsync(new object[] { eventId }, cancellationToken: cancellationToken);
            if (@event == null)
            {
                _logger.LogWarning("Outbox событие не найдено: EventId={EventId}", eventId);
                throw new InvalidOperationException($"Outbox событие с ID {eventId} не найдено");
            }

            @event.Status = status;
            @event.UpdatedAt = DateTime.UtcNow;
            if (kafkaMessageId != null)
            {
                @event.KafkaMessageId = kafkaMessageId;
            }

            if (status == OutboxEventStatus.Sent)
            {
                @event.SentAt = DateTime.UtcNow;
            }

            await _context.SaveChangesAsync(cancellationToken);

            _logger.LogInformation(
                "Статус Outbox события обновлен: EventId={EventId}, NewStatus={Status}, KafkaMessageId={KafkaMessageId}",
                eventId, status, kafkaMessageId);
        }

        public async Task UpdateRetryInfoAsync(
            long eventId,
            string errorMessage,
            int retryCount,
            DateTime? nextRetryAt,
            CancellationToken cancellationToken = default)
        {
            var @event = await _context.OutboxEvents.FindAsync(new object[] { eventId }, cancellationToken: cancellationToken);
            if (@event == null)
            {
                _logger.LogWarning("Outbox событие не найдено: EventId={EventId}", eventId);
                throw new InvalidOperationException($"Outbox событие с ID {eventId} не найдено");
            }

            @event.ErrorMessage = errorMessage;
            @event.RetryCount = retryCount;
            @event.NextRetryAt = nextRetryAt;
            @event.Status = OutboxEventStatus.Failed;
            @event.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync(cancellationToken);

            _logger.LogWarning(
                "Информация о retry обновлена: EventId={EventId}, RetryCount={RetryCount}, Error={Error}",
                eventId, retryCount, errorMessage);
        }

        public async Task<OutboxEvent?> GetByIdAsync(long eventId, CancellationToken cancellationToken = default)
        {
            return await _context.OutboxEvents.FindAsync(new object[] { eventId }, cancellationToken: cancellationToken);
        }

        public async Task<int> DeleteOldSentEventsAsync(TimeSpan olderThan, CancellationToken cancellationToken = default)
        {
            var cutoffDate = DateTime.UtcNow.Subtract(olderThan);

            var deletedCount = await _context.OutboxEvents
                .Where(e => e.Status == OutboxEventStatus.Sent &&
                           e.SentAt.HasValue &&
                           e.SentAt.Value < cutoffDate)
                .ExecuteDeleteAsync(cancellationToken);

            _logger.LogInformation(
                "Удалено старых Outbox событий: Count={Count}, OlderThan={OlderThan}",
                deletedCount, olderThan);

            return deletedCount;
        }

        public async Task<List<OutboxEvent>> GetByChatIdAsync(
            long chatId,
            OutboxEventStatus? status = null,
            CancellationToken cancellationToken = default)
        {
            var query = _context.OutboxEvents.Where(e => e.ChatId == chatId);

            if (status.HasValue)
            {
                query = query.Where(e => e.Status == status.Value);
            }

            return await query
                .OrderByDescending(e => e.CreatedAt)
                .ToListAsync(cancellationToken);
        }
    }
}
