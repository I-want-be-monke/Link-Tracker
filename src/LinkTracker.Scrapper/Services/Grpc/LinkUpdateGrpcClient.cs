using Grpc.Core;
using Grpc.Net.Client;
using LinkTracker.Bot.Protos;

namespace LinkTracker.Scrapper.Services.Grpc
{
    public interface ILinkUpdateGrpcClient
    {
        Task<bool> NotifyLinkUpdateAsync(long chatId, string url, string description = "Link update detected", CancellationToken cancellationToken = default);
    }

    public class LinkUpdateGrpcClient : ILinkUpdateGrpcClient, IDisposable
    {
        private readonly GrpcChannel _channel;
        private readonly LinkUpdateService.LinkUpdateServiceClient _client;
        private readonly ILogger<LinkUpdateGrpcClient> _logger;
        private bool _disposed;

        public LinkUpdateGrpcClient(GrpcChannel channel, ILogger<LinkUpdateGrpcClient> logger)
        {
            _channel = channel ?? throw new ArgumentNullException(nameof(channel));
            _client = new LinkUpdateService.LinkUpdateServiceClient(_channel);
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task<bool> NotifyLinkUpdateAsync(long chatId, string url, string description = "Link update detected", CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(_disposed, nameof(LinkUpdateGrpcClient));

            if (chatId <= 0)
            {
                throw new ArgumentException("ChatId must be greater than zero.", nameof(chatId));
            }

            if (string.IsNullOrWhiteSpace(url))
            {
                throw new ArgumentException("Url cannot be null or empty.", nameof(url));
            }

            try
            {
                var response = await _client.NotifyLinkUpdateAsync(
                    new LinkUpdateNotification
                    {
                        ChatId = chatId,
                        Url = url,
                        Description = description
                    },
                    cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                if (response.Success)
                {
                    _logger.LogInformation("Link update notification sent for chat {ChatId}, url {Url}", chatId, url);
                }
                else
                {
                    _logger.LogWarning("Failed to send link update for chat {ChatId}, url {Url}: {Message}", chatId, url, response.Message);
                }

                return response.Success;
            }
            catch (RpcException ex) when (ex.StatusCode == StatusCode.Unavailable || ex.StatusCode == StatusCode.DeadlineExceeded)
            {
                _logger.LogError(ex, "gRPC service unavailable for chat {ChatId}", chatId);
                return false;
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning("Link update notification cancelled for chat {ChatId}", chatId);
                return false;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error notifying link update for chat {ChatId}", chatId);
                throw;
            }
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                _channel?.Dispose();
                _disposed = true;
            }

            GC.SuppressFinalize(this);
        }
    }
}
