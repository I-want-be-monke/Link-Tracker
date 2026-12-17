using Grpc.Core;
using Grpc.Net.Client;
using LinkTracker.Scrapper.Protos;

namespace LinkTracker.Bot.Services.Grpc
{
    public interface IScrapperGrpcClient
    {
        Task<bool> RegisterChatAsync(long chatId, CancellationToken cancellationToken = default);
        Task<bool> RemoveChatAsync(long chatId, CancellationToken cancellationToken = default);
        Task<bool> AddLinkAsync(long chatId, string url, string tags, CancellationToken cancellationToken = default);
        Task<bool> RemoveLinkAsync(long chatId, string url, CancellationToken cancellationToken = default);
        Task<List<LinkInfo>> GetAllLinksAsync(CancellationToken cancellationToken = default);
    }

    public class ScrapperGrpcClient : IScrapperGrpcClient, IDisposable
    {
        private readonly GrpcChannel _channel;
        private readonly TelegramChatService.TelegramChatServiceClient _chatClient;
        private readonly LinkService.LinkServiceClient _linkClient;
        private readonly ILogger<ScrapperGrpcClient> _logger;
        private bool _disposed;

        public ScrapperGrpcClient(GrpcChannel channel, ILogger<ScrapperGrpcClient> logger)
        {
            _channel = channel ?? throw new ArgumentNullException(nameof(channel));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));

            _chatClient = new TelegramChatService.TelegramChatServiceClient(_channel);
            _linkClient = new LinkService.LinkServiceClient(_channel);

            _logger.LogInformation("ScrapperGrpcClient initialized");
        }

        public async Task<bool> RegisterChatAsync(long chatId, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(chatId, nameof(chatId));

            try
            {
                var response = await _chatClient.RegisterChatAsync(
                    new RegisterChatRequest { ChatId = chatId },
                    cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                if (!response.Success)
                {
                    _logger.LogWarning("Failed to register chat {ChatId}: {Message}", chatId, response.Message);
                }
                else
                {
                    _logger.LogInformation("Chat {ChatId} registered successfully via gRPC", chatId);
                }

                return response.Success;
            }
            catch (RpcException ex)
            {
                _logger.LogError(ex, "gRPC error registering chat {ChatId}: {Status}", chatId, ex.Status);
                return false;
            }
        }

        public async Task<bool> RemoveChatAsync(long chatId, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(chatId, nameof(chatId));

            try
            {
                var response = await _chatClient.RemoveChatAsync(
                    new RemoveChatRequest { ChatId = chatId },
                    cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                if (!response.Success)
                {
                    _logger.LogWarning("Failed to remove chat {ChatId}: {Message}", chatId, response.Message);
                }
                else
                {
                    _logger.LogInformation("Chat {ChatId} removed successfully via gRPC", chatId);
                }

                return response.Success;
            }
            catch (RpcException ex)
            {
                _logger.LogError(ex, "gRPC error removing chat {ChatId}: {Status}", chatId, ex.Status);
                return false;
            }
        }

        public async Task<bool> AddLinkAsync(long chatId, string url, string tags = "", CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(chatId, nameof(chatId));
            ArgumentException.ThrowIfNullOrWhiteSpace(url, nameof(url));

            try
            {
                var response = await _linkClient.AddLinkAsync(
                    new AddLinkRequest
                    {
                        ChatId = chatId,
                        Url = url,
                        Tags = tags ?? string.Empty
                    },
                    cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                if (!response.Success)
                {
                    _logger.LogWarning("Failed to add link {Url} for chat {ChatId}: {Message}", url, chatId, response.Message);
                }
                else
                {
                    _logger.LogInformation("Link {Url} added successfully for chat {ChatId} via gRPC", url, chatId);
                }

                return response.Success;
            }
            catch (RpcException ex)
            {
                _logger.LogError(ex, "gRPC error adding link {Url} for chat {ChatId}: {Status}", url, chatId, ex.Status);
                return false;
            }
        }

        public async Task<bool> RemoveLinkAsync(long chatId, string url, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(chatId, nameof(chatId));
            ArgumentException.ThrowIfNullOrWhiteSpace(url, nameof(url));

            try
            {
                var response = await _linkClient.RemoveLinkAsync(
                    new RemoveLinkRequest
                    {
                        ChatId = chatId,
                        Url = url
                    },
                    cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                if (!response.Success)
                {
                    _logger.LogWarning("Failed to remove link {Url} for chat {ChatId}: {Message}", url, chatId, response.Message);
                }
                else
                {
                    _logger.LogInformation("Link {Url} removed successfully for chat {ChatId} via gRPC", url, chatId);
                }

                return response.Success;
            }
            catch (RpcException ex)
            {
                _logger.LogError(ex, "gRPC error removing link {Url} for chat {ChatId}: {Status}", url, chatId, ex.Status);
                return false;
            }
        }

        public async Task<List<LinkInfo>> GetAllLinksAsync(CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            try
            {
                var response = await _linkClient.GetAllLinksAsync(
                    new GetAllLinksRequest(),
                    cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                _logger.LogInformation("Retrieved {LinkCount} links from gRPC service", response.Links.Count);
                return response.Links.ToList();
            }
            catch (RpcException ex)
            {
                _logger.LogError(ex, "gRPC error retrieving all links: {Status}", ex.Status);
                throw;
            }
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                if (disposing)
                {
                    _channel?.Dispose();
                }

                _disposed = true;
            }
        }

        ~ScrapperGrpcClient()
        {
            Dispose(false);
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(GetType().Name);
            }
        }
    }
}
