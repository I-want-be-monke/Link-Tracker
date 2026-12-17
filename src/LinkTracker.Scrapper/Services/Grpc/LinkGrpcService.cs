using Google.Protobuf;
using Grpc.Core;
using LinkTracker.Scrapper.Protos;
using LinkTracker.Scrapper.Repositories;
using LinkTracker.Scrapper.Services.Caching;
using System.Diagnostics.CodeAnalysis;

namespace LinkTracker.Scrapper.Services.Grpc
{
    public class LinkGrpcService : LinkService.LinkServiceBase
    {
        private const string InternalErrorMessage = "Internal server error";
        private const string ChatNotFoundMessage = "Chat not found";
        private const string LinkAlreadyExistsMessage = "Link already being tracked";
        private const string LinkNotFoundMessage = "Link not found";
        private const int MaxTagsLength = 500;

        private readonly ILinkRepository _linkRepository;
        private readonly ITelegramChatRepository _chatRepository;
        private readonly ICacheService _cacheService;
        private readonly ILogger<LinkGrpcService> _logger;

        public LinkGrpcService(
            ILinkRepository linkRepository,
            ITelegramChatRepository chatRepository,
            ICacheService cacheService,
            ILogger<LinkGrpcService> logger)
        {
            _linkRepository = linkRepository;
            _chatRepository = chatRepository;
            _cacheService = cacheService;
            _logger = logger;
        }

        public override async Task<AddLinkResponse> AddLink(AddLinkRequest request, ServerCallContext context)
        {
            try
            {
                context.CancellationToken.ThrowIfCancellationRequested();

                // Validate input
                if (!ValidateChatId(request.ChatId))
                {
                    _logger.LogWarning("Invalid chat ID: {ChatId}", request.ChatId);
                    return new AddLinkResponse
                    {
                        Success = false,
                        Message = "Invalid chat ID"
                    };
                }

                if (!ValidateUrl(request.Url))
                {
                    _logger.LogWarning("Invalid URL: {Url}", request.Url);
                    return new AddLinkResponse
                    {
                        Success = false,
                        Message = "Invalid URL"
                    };
                }

                if (!ValidateTags(request.Tags))
                {
                    _logger.LogWarning("Invalid tags: {Tags}", request.Tags);
                    return new AddLinkResponse
                    {
                        Success = false,
                        Message = "Invalid tags"
                    };
                }

                if (!await _chatRepository.ExistsAsync(request.ChatId, context.CancellationToken).ConfigureAwait(false))
                {
                    _logger.LogWarning("Chat not found: {ChatId}", request.ChatId);
                    return new AddLinkResponse
                    {
                        Success = false,
                        Message = ChatNotFoundMessage
                    };
                }

                if (await _linkRepository.ExistsAsync(request.ChatId, request.Url, context.CancellationToken).ConfigureAwait(false))
                {
                    _logger.LogWarning("Link already exists: {Url} for chat {ChatId}", request.Url, request.ChatId);
                    return new AddLinkResponse
                    {
                        Success = false,
                        Message = LinkAlreadyExistsMessage
                    };
                }

                try
                {
                    await _linkRepository.AddAsync(request.ChatId, request.Url, request.Tags, context.CancellationToken).ConfigureAwait(false);

                    // Инвалидировать кэш для этого чата
                    await _cacheService.DeleteAsync(LinkCacheKey.ForChat(request.ChatId), context.CancellationToken).ConfigureAwait(false);

                    return new AddLinkResponse
                    {
                        Success = true,
                        Message = "Link successfully added"
                    };
                }
                catch (Exception ex) when (IsDuplicateKeyException(ex))
                {
                    _logger.LogWarning(ex, "Attempted to add duplicate link {Url} for chat {ChatId} via gRPC", request.Url, request.ChatId);
                    return new AddLinkResponse
                    {
                        Success = false,
                        Message = LinkAlreadyExistsMessage
                    };
                }
            }
            catch (OperationCanceledException ex)
            {
                _logger.LogInformation(ex, "AddLink operation cancelled for chat {ChatId}", request.ChatId);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error adding link {Url} for chat {ChatId} via gRPC. Exception Type: {ExceptionType}", request.Url, request.ChatId, ex.GetType().Name);
                return new AddLinkResponse
                {
                    Success = false,
                    Message = InternalErrorMessage
                };
            }
        }

        public override async Task<RemoveLinkResponse> RemoveLink(RemoveLinkRequest request, ServerCallContext context)
        {
            try
            {
                context.CancellationToken.ThrowIfCancellationRequested();

                // Validate input
                if (!ValidateChatId(request.ChatId))
                {
                    _logger.LogWarning("RemoveLink - Invalid chat ID: {ChatId}", request.ChatId);
                    return new RemoveLinkResponse
                    {
                        Success = false,
                        Message = "Invalid chat ID"
                    };
                }

                if (!ValidateUrl(request.Url))
                {
                    _logger.LogWarning("RemoveLink - Invalid URL: {Url}", request.Url);
                    return new RemoveLinkResponse
                    {
                        Success = false,
                        Message = "Invalid URL"
                    };
                }

                if (!await _chatRepository.ExistsAsync(request.ChatId, context.CancellationToken).ConfigureAwait(false))
                {
                    _logger.LogWarning("RemoveLink - Chat not found: {ChatId}", request.ChatId);
                    return new RemoveLinkResponse
                    {
                        Success = false,
                        Message = ChatNotFoundMessage
                    };
                }

                if (!await _linkRepository.ExistsAsync(request.ChatId, request.Url, context.CancellationToken).ConfigureAwait(false))
                {
                    _logger.LogWarning("RemoveLink - Link not found: {Url}", request.Url);
                    return new RemoveLinkResponse
                    {
                        Success = false,
                        Message = LinkNotFoundMessage
                    };
                }

                await _linkRepository.RemoveAsync(request.ChatId, request.Url, context.CancellationToken).ConfigureAwait(false);

                // Инвалидировать кэш для этого чата
                await _cacheService.DeleteAsync(LinkCacheKey.ForChat(request.ChatId), context.CancellationToken).ConfigureAwait(false);

                return new RemoveLinkResponse
                {
                    Success = true,
                    Message = "Link successfully removed"
                };
            }
            catch (OperationCanceledException ex)
            {
                _logger.LogInformation(ex, "RemoveLink operation cancelled for chat {ChatId}", request.ChatId);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error removing link {Url} for chat {ChatId} via gRPC. Exception Type: {ExceptionType}", request.Url, request.ChatId, ex.GetType().Name);
                return new RemoveLinkResponse
                {
                    Success = false,
                    Message = InternalErrorMessage
                };
            }
        }

        public override async Task<GetLinksByChatIdResponse> GetLinksByChatId(GetLinksByChatIdRequest request, ServerCallContext context)
        {
            try
            {
                context.CancellationToken.ThrowIfCancellationRequested();

                // Валидировать chatId
                if (!ValidateChatId(request.ChatId))
                {
                    _logger.LogWarning("GetLinksByChatId - Invalid chat ID: {ChatId}", request.ChatId);
                    throw new RpcException(new Status(StatusCode.InvalidArgument, "Invalid chat ID"));
                }

                var cacheKey = LinkCacheKey.ForChat(request.ChatId);

                // Попытка получить из кэша
                var cachedResponse = await _cacheService.GetAsync<byte[]>(cacheKey, context.CancellationToken).ConfigureAwait(false);
                if (cachedResponse is not null)
                {
                    return GetLinksByChatIdResponse.Parser.ParseFrom(cachedResponse);
                }

                // Получить из БД
                var links = await _linkRepository.GetByChatIdAsync(request.ChatId, context.CancellationToken).ConfigureAwait(false);

                var response = new GetLinksByChatIdResponse();

                foreach (var link in links)
                {
                    response.Links.Add(new LinkInfo
                    {
                        Id = link.Id,
                        ChatId = link.ChatId,
                        Url = link.Url,
                        Tags = link.Tags != null && link.Tags.Count > 0 ? string.Join(", ", link.Tags) : string.Empty,
                        AddedAt = link.AddedAt.ToString("O"),
                        LastUpdatedAt = link.LastUpdatedAt.ToString("O")
                    });
                }

                // Сохранить в кэш
                await _cacheService.SetAsync(cacheKey, response.ToByteArray(), cancellationToken: context.CancellationToken).ConfigureAwait(false);

                return response;
            }
            catch (OperationCanceledException ex)
            {
                _logger.LogInformation(ex, "GetLinksByChatId operation cancelled for chat {ChatId}", request.ChatId);
                throw;
            }
            catch (RpcException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving links for chat {ChatId} via gRPC. Exception Type: {ExceptionType}", request.ChatId, ex.GetType().Name);
                throw new RpcException(new Status(StatusCode.Internal, InternalErrorMessage));
            }
        }

        public override async Task<GetAllLinksResponse> GetAllLinks(GetAllLinksRequest request, ServerCallContext context)
        {
            try
            {
                context.CancellationToken.ThrowIfCancellationRequested();

                var links = await _linkRepository.GetAllAsync(context.CancellationToken).ConfigureAwait(false);

                var response = new GetAllLinksResponse();

                foreach (var link in links)
                {
                    response.Links.Add(new LinkInfo
                    {
                        Id = link.Id,
                        ChatId = link.ChatId,
                        Url = link.Url,
                        Tags = link.Tags != null && link.Tags.Count > 0 ? string.Join(", ", link.Tags) : string.Empty,
                        AddedAt = link.AddedAt.ToString("O"),
                        LastUpdatedAt = link.LastUpdatedAt.ToString("O")
                    });
                }

                return response;
            }
            catch (OperationCanceledException ex)
            {
                _logger.LogInformation(ex, "GetAllLinks operation cancelled");
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving links via gRPC. Exception Type: {ExceptionType}", ex.GetType().Name);
                throw new RpcException(new Status(StatusCode.Internal, InternalErrorMessage));
            }
        }

        [SuppressMessage("Usage", "CA1822:Mark members as static", Justification = "May need instance state in future")]
        private bool ValidateChatId(long chatId)
        {
            return chatId > 0;
        }

        [SuppressMessage("Usage", "CA1822:Mark members as static", Justification = "May need instance state in future")]
        private bool ValidateUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                return false;
            }

            if (url.Length > 2048)
            {
                return false;
            }

            try
            {
                _ = new Uri(url);
                return true;
            }
            catch (UriFormatException)
            {
                return false;
            }
        }

        [SuppressMessage("Usage", "CA1822:Mark members as static", Justification = "May need instance state in future")]
        private bool ValidateTags(string tags)
        {
            if (string.IsNullOrEmpty(tags))
            {
                return true;
            }

            if (tags.Length > MaxTagsLength)
            {
                return false;
            }

            return true;
        }

        [SuppressMessage("Usage", "CA1822:Mark members as static", Justification = "May need instance state in future")]
        private bool IsDuplicateKeyException(Exception ex)
        {
            return ex.InnerException?.GetType().Name.Contains("Duplicate", StringComparison.OrdinalIgnoreCase) ?? false
                || ex.Message.Contains("duplicate", StringComparison.OrdinalIgnoreCase)
                || ex.Message.Contains("unique", StringComparison.OrdinalIgnoreCase);
        }
    }
}
