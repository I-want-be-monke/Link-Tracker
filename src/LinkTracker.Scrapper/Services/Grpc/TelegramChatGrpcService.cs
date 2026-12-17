using LinkTracker.Scrapper.Services.Caching;
using Grpc.Core;
using LinkTracker.Scrapper.Protos;
using LinkTracker.Scrapper.Repositories;

namespace LinkTracker.Scrapper.Services.Grpc
{
    public class TelegramChatGrpcService : TelegramChatService.TelegramChatServiceBase
    {
        private readonly ICacheService _cache;
        private readonly ITelegramChatRepository _chatRepository;
        private readonly ILogger<TelegramChatGrpcService> _logger;

        public TelegramChatGrpcService(ICacheService cache, ITelegramChatRepository chatRepository, ILogger<TelegramChatGrpcService> logger)
        {
            _cache = cache;
            _chatRepository = chatRepository;
            _logger = logger;
        }

        public override async Task<RegisterChatResponse> RegisterChat(RegisterChatRequest request, ServerCallContext context)
        {
            // Validate input
            if (request.ChatId <= 0)
            {
                throw new RpcException(new Status(StatusCode.InvalidArgument, "ChatId must be positive"));
            }

            try
            {
                // Check if chat already exists
                if (await _chatRepository.ExistsAsync(request.ChatId, context.CancellationToken).ConfigureAwait(false))
                {
                    throw new RpcException(new Status(StatusCode.AlreadyExists, "Chat already registered"));
                }

                await _chatRepository.AddAsync(request.ChatId, context.CancellationToken).ConfigureAwait(false);
                _logger.LogDebug("Chat {ChatId} registered via gRPC", request.ChatId);

                return new RegisterChatResponse
                {
                    Success = true,
                    Message = "Chat registered successfully"
                };
            }
            catch (RpcException)
            {
                throw;
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning("Chat registration cancelled for ChatId {ChatId}", request.ChatId);
                throw new RpcException(new Status(StatusCode.Cancelled, "Request cancelled"));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error registering chat {ChatId}", request.ChatId);
                throw new RpcException(new Status(StatusCode.Internal, "Internal server error"));
            }
        }

        public override async Task<RemoveChatResponse> RemoveChat(RemoveChatRequest request, ServerCallContext context)
        {
            // Validate input
            if (request.ChatId <= 0)
            {
                throw new RpcException(new Status(StatusCode.InvalidArgument, "ChatId must be positive"));
            }

            try
            {
                if (!await _chatRepository.ExistsAsync(request.ChatId, context.CancellationToken).ConfigureAwait(false))
                {
                    throw new RpcException(new Status(StatusCode.NotFound, "Chat not found"));
                }

                await _chatRepository.RemoveAsync(request.ChatId, context.CancellationToken).ConfigureAwait(false);
                await _cache.DeleteAsync(LinkCacheKey.ForChat(request.ChatId), context.CancellationToken);

                _logger.LogDebug("Chat {ChatId} removed via gRPC", request.ChatId);

                return new RemoveChatResponse
                {
                    Success = true,
                    Message = "Chat removed successfully"
                };
            }
            catch (RpcException)
            {
                throw;
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning("Chat removal cancelled for ChatId {ChatId}", request.ChatId);
                throw new RpcException(new Status(StatusCode.Cancelled, "Request cancelled"));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error removing chat {ChatId}", request.ChatId);
                throw new RpcException(new Status(StatusCode.Internal, "Internal server error"));
            }
        }
    }
}
