using Grpc.Core;
using LinkTracker.Bot.Models;
using LinkTracker.Bot.Protos;

namespace LinkTracker.Bot.Services.Grpc
{
    using LinkTracker.Bot.Metrics;
    public class LinkUpdateGrpcService : LinkUpdateService.LinkUpdateServiceBase
    {
        private readonly IUpdateNotificationService _notificationService;
        private readonly ILogger<LinkUpdateGrpcService> _logger;

        public LinkUpdateGrpcService(
            IUpdateNotificationService notificationService,
            ILogger<LinkUpdateGrpcService> logger)
        {
            _notificationService = notificationService ?? throw new ArgumentNullException(nameof(notificationService));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public override async Task<NotifyLinkUpdateResponse> NotifyLinkUpdate(
            LinkUpdateNotification request,
            ServerCallContext context)
        {
            // Валидация входных данных
            if (request is null)
            {
                throw new RpcException(new Status(StatusCode.InvalidArgument, "Request cannot be null"));
            }

            if (request.ChatId <= 0)
            {
                throw new RpcException(new Status(StatusCode.InvalidArgument, "ChatId must be greater than 0"));
            }

            if (string.IsNullOrWhiteSpace(request.Url))
            {
                throw new RpcException(new Status(StatusCode.InvalidArgument, "Url is required and cannot be empty"));
            }

            // Проверка отмены операции перед началом обработки
            context.CancellationToken.ThrowIfCancellationRequested();

            try
            {
                var updateDto = new LinkUpdateDto
                {
                    ChatId = request.ChatId,
                    Url = request.Url,
                    Description = request.Description
                };

                _logger.LogInformation(
                    "Получено уведомление об обновлении ссылки через gRPC для чата {ChatId}, ссылка {Url}",
                    request.ChatId,
                    request.Url);

                // Передача токена отмены в асинхронный вызов
                await _notificationService.NotifyUserAsync(updateDto, context.CancellationToken);

                _logger.LogDebug(
                    "Уведомление об обновлении успешно обработано для чата {ChatId}",
                    request.ChatId);

                // Регистрируем успешную отправку нотификации
                BotMetrics.Instance.SentNotificationTotal.Inc();

                return new NotifyLinkUpdateResponse
                {
                    Success = true,
                    Message = "Notification processed successfully"
                };
            }
            catch (OperationCanceledException ex)
            {
                _logger.LogWarning(ex, "Операция отмена для чата {ChatId}", request.ChatId);
                throw new RpcException(new Status(StatusCode.Cancelled, "Operation was cancelled"));
            }
            catch (ArgumentException ex)
            {
                _logger.LogWarning(ex, "Неверные аргументы в запросе для чата {ChatId}", request.ChatId);
                throw new RpcException(new Status(StatusCode.InvalidArgument, "Invalid request parameters"));
            }
            catch (InvalidOperationException ex)
            {
                _logger.LogWarning(ex, "Недопустимая операция для чата {ChatId}", request.ChatId);
                throw new RpcException(new Status(StatusCode.FailedPrecondition, "Operation cannot be completed in the current state"));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Внутренняя ошибка при обработке уведомления для чата {ChatId}", request.ChatId);
                throw new RpcException(new Status(StatusCode.Internal, "Internal server error"));
            }
        }
    }
}
