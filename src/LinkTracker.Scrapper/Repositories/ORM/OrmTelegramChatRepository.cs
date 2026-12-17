using LinkTracker.Bot.Data;
using LinkTracker.Bot.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace LinkTracker.Scrapper.Repositories.ORM
{
    /// <summary>
    /// ORM-реализация репозитория для управления Telegram чатами
    /// </summary>
    public class OrmTelegramChatRepository : ITelegramChatRepository
    {
        private const long MinValidChatId = 1;

        private readonly LinkTrackerDbContext _context;
        private readonly ILogger<OrmTelegramChatRepository> _logger;

        /// <summary>
        /// Инициализирует новый экземпляр <see cref="OrmTelegramChatRepository"/>
        /// </summary>
        /// <param name="context">DbContext для доступа к данным</param>
        /// <param name="logger">Логгер для записи информации и ошибок</param>
        public OrmTelegramChatRepository(LinkTrackerDbContext context, ILogger<OrmTelegramChatRepository> logger)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// Добавляет чат в систему отслеживания асинхронно, либо обновляет LastSeen если чат уже существует
        /// </summary>
        public async Task AddAsync(long chatId, CancellationToken cancellationToken = default)
        {
            if (chatId < MinValidChatId)
            {
                _logger.LogWarning("Попытка добавить чат с некорректным ID: {ChatId}", chatId);
                throw new ArgumentException($"Chat ID должен быть больше или равен {MinValidChatId}", nameof(chatId));
            }

            try
            {
                var existingChat = await _context.Chats.FirstOrDefaultAsync(c => c.Id == chatId, cancellationToken);
                if (existingChat == null)
                {
                    var chat = new Chat
                    {
                        Id = chatId,
                        FirstSeen = DateTime.UtcNow,
                        LastSeen = DateTime.UtcNow
                    };
                    _context.Chats.Add(chat);
                    await _context.SaveChangesAsync(cancellationToken);
                    _logger.LogInformation("Чат {ChatId} успешно добавлен", chatId);
                }
                else
                {
                    existingChat.LastSeen = DateTime.UtcNow;
                    await _context.SaveChangesAsync(cancellationToken);
                    _logger.LogDebug("Чат {ChatId} уже существует, обновлен LastSeen", chatId);
                }
            }
            catch (DbUpdateException dbEx)
            {
                _logger.LogError(dbEx, "Ошибка при работе с БД при добавлении чата {ChatId}", chatId);
                var exists = await ExistsAsync(chatId, cancellationToken);
                if (!exists)
                {
                    throw;
                }
                _logger.LogInformation("Чат {ChatId} был добавлен конкурентно", chatId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка при добавлении чата {ChatId}", chatId);
                throw;
            }
        }

        /// <summary>
        /// Удаляет чат из системы отслеживания асинхронно, вместе со связанными записями LinkChat
        /// </summary>
        public async Task RemoveAsync(long chatId, CancellationToken cancellationToken = default)
        {
            if (chatId < MinValidChatId)
            {
                _logger.LogWarning("Попытка удалить чат с некорректным ID: {ChatId}", chatId);
                throw new ArgumentException($"Chat ID должен быть больше или равен {MinValidChatId}", nameof(chatId));
            }

            try
            {
                var deletedCount = await _context.Chats
                    .Where(c => c.Id == chatId)
                    .ExecuteDeleteAsync(cancellationToken);

                if (deletedCount > 0)
                {
                    _logger.LogInformation("Чат {ChatId} успешно удален", chatId);
                }
                else
                {
                    _logger.LogWarning("Чат {ChatId} не найден при попытке удаления", chatId);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка при удалении чата {ChatId}", chatId);
                throw;
            }
        }

        /// <summary>
        /// Проверяет существование чата асинхронно
        /// </summary>
        /// <remarks>
        /// Возвращает false для невалидного chatId (меньше MinValidChatId)
        /// </remarks>
        public async Task<bool> ExistsAsync(long chatId, CancellationToken cancellationToken = default)
        {
            if (chatId < MinValidChatId)
            {
                return false;
            }

            _logger.LogDebug("Проверка существования чата {ChatId}", chatId);
            return await _context.Chats.AnyAsync(c => c.Id == chatId, cancellationToken);
        }

        /// <summary>
        /// Получает все зарегистрированные чаты асинхронно
        /// </summary>
        /// <remarks>
        /// Текущая реализация загружает все ID в памяти.
        /// </remarks>
        public async Task<List<long>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            return await _context.Chats
                .Select(c => c.Id)
                .ToListAsync(cancellationToken);
        }
    }
}
