using LinkTracker.Bot.Models;
using LinkTracker.Bot.Repositories;
using LinkTracker.Bot.Services.Grpc;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace LinkTracker.Bot.Services
{
    public interface IMessageHandler
    {
        Task HandleMessageAsync(Message message, CancellationToken cancellationToken);
    }

    public class DialogMessageHandler : IMessageHandler
    {
        private readonly ITelegramBotClient _botClient;
        private readonly IUserStateRepository _userStateRepository;
        private readonly ILinkRepository _linkRepository;
        private readonly IScrapperGrpcClient _scrapperGrpcClient;
        private readonly IKeyboardProvider _keyboardProvider;
        private readonly ILogger<DialogMessageHandler> _logger;

        private const int MaxTagsCount = 10;
        private const int MaxTagsLength = 100;

        public DialogMessageHandler(
            ITelegramBotClient botClient,
            IUserStateRepository userStateRepository,
            ILinkRepository linkRepository,
            IScrapperGrpcClient scrapperGrpcClient,
            IKeyboardProvider keyboardProvider,
            ILogger<DialogMessageHandler> logger)
        {
            _botClient = botClient;
            _userStateRepository = userStateRepository;
            _linkRepository = linkRepository;
            _scrapperGrpcClient = scrapperGrpcClient;
            _keyboardProvider = keyboardProvider;
            _logger = logger;
        }

        public async Task HandleMessageAsync(Message message, CancellationToken cancellationToken)
        {
            try
            {
                var chatId = message.Chat.Id;
                var state = await _userStateRepository.GetOrCreateAsync(chatId, cancellationToken).ConfigureAwait(false);
                var text = message.Text?.Trim() ?? string.Empty;

                using (_logger.BeginScope(new Dictionary<string, object>
                {
                    ["ChatId"] = chatId,
                    ["State"] = state.State
                }))
                {
                    _logger.LogInformation("◆ Handling dialog message. Current state: {State}", state.State);

                    // Handle /cancel command in any state
                    if (text == "/cancel")
                    {
                        _logger.LogInformation("⚠ Dialog cancelled by user");
                        await _userStateRepository.ResetAsync(chatId, cancellationToken).ConfigureAwait(false);
                        await _botClient.SendMessage(
                            chatId: chatId,
                            text: "Operation cancelled. Select command:",
                            replyMarkup: _keyboardProvider.GetMainKeyboard(),
                            cancellationToken: cancellationToken).ConfigureAwait(false);
                        return;
                    }

                    // Handle based on current state
                    switch (state.State)
                    {
                        case UserStateType.AwaitingLink:
                            await HandleAwaitingLinkAsync(message, state, cancellationToken).ConfigureAwait(false);
                            break;
                        case UserStateType.AwaitingTags:
                            await HandleAwaitingTagsAsync(message, state, cancellationToken).ConfigureAwait(false);
                            break;
                        default:
                            _logger.LogWarning("⚠ Unknown dialog state: {State}", state.State);
                            break;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "✗ Unexpected error while handling dialog message");
            }
        }

        private async Task HandleAwaitingLinkAsync(Message message, UserState state, CancellationToken cancellationToken)
        {
            try
            {
                var chatId = message.Chat.Id;
                var url = message.Text?.Trim() ?? string.Empty;

                _logger.LogInformation("→ Processing URL: '{Url}'", url);

                // URL validation
                if (!IsValidUrl(url))
                {
                    _logger.LogWarning("⚠ Invalid URL: '{Url}'", url);

                    await _botClient.SendMessage(
                        chatId: chatId,
                        text: "❌ Invalid link. Please specify a correct URL",
                        replyMarkup: _keyboardProvider.GetCancelKeyboard(),
                        cancellationToken: cancellationToken).ConfigureAwait(false);
                    return;
                }

                // Check if the link is already being tracked
                _logger.LogInformation("→ Checking if link exists in repository");
                var linkExists = await _linkRepository.ExistsAsync(chatId, url, cancellationToken).ConfigureAwait(false);
                _logger.LogInformation("✓ Check result: {Exists}", linkExists ? "already tracked" : "new link");

                if (linkExists)
                {
                    _logger.LogWarning("⚠ Link already tracked: '{Url}'", url);

                    await _botClient.SendMessage(
                        chatId: chatId,
                        text: "⚠ Link already tracked",
                        replyMarkup: _keyboardProvider.GetMainKeyboard(),
                        cancellationToken: cancellationToken).ConfigureAwait(false);

                    await _userStateRepository.ResetAsync(chatId, cancellationToken).ConfigureAwait(false);
                    return;
                }

                // Save link and transition to waiting for tags
                _logger.LogInformation("→ Saving link and transitioning to waiting for tags");
                state.PendingLink = url;
                state.State = UserStateType.AwaitingTags;
                await _userStateRepository.UpdateAsync(state, cancellationToken).ConfigureAwait(false);

                _logger.LogInformation("✓ Link saved. Waiting for tags");

                await _botClient.SendMessage(
                    chatId: chatId,
                    text: "✓ Link accepted!\n\nSpecify tags for the link separated by commas (or press /cancel to skip):",
                    replyMarkup: _keyboardProvider.GetCancelKeyboard(),
                    cancellationToken: cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "✗ Error processing link");

                try
                {
                    await _botClient.SendMessage(
                        chatId: message.Chat.Id,
                        text: "❌ Error processing link. Please try again.",
                        replyMarkup: _keyboardProvider.GetCancelKeyboard(),
                        cancellationToken: cancellationToken).ConfigureAwait(false);
                }
                catch (Exception sendEx)
                {
                    _logger.LogError(sendEx, "✗ Error sending error message");
                }

                await _userStateRepository.ResetAsync(message.Chat.Id, cancellationToken).ConfigureAwait(false);
            }
        }

        private async Task HandleAwaitingTagsAsync(Message message, UserState state, CancellationToken cancellationToken)
        {
            var chatId = message.Chat.Id;
            var tagsInput = message.Text?.Trim() ?? string.Empty;
            var url = state.PendingLink;

            try
            {
                // Validate PendingLink
                if (string.IsNullOrWhiteSpace(url))
                {
                    _logger.LogError("✗ PendingLink is null or empty for chat {ChatId}", chatId);
                    await _userStateRepository.ResetAsync(chatId, cancellationToken).ConfigureAwait(false);
                    await _botClient.SendMessage(
                        chatId: chatId,
                        text: "❌ Error: link not found. Start over.",
                        replyMarkup: _keyboardProvider.GetMainKeyboard(),
                        cancellationToken: cancellationToken).ConfigureAwait(false);
                    return;
                }

                _logger.LogInformation("→ Processing tags for URL {Url}, chatId {ChatId}", url, chatId);

                // Parse tags from input string
                var tags = string.IsNullOrWhiteSpace(tagsInput)
                    ? new List<string>()
                    : tagsInput.Split(',', StringSplitOptions.RemoveEmptyEntries)
                        .Select(t => t.Trim())
                        .Where(t => !string.IsNullOrWhiteSpace(t))
                        .ToList();

                // Validate tags: check count and total length
                if (tags.Count > MaxTagsCount)
                {
                    _logger.LogWarning("⚠ Too many tags provided: {TagCount} (max: {MaxTags})", tags.Count, MaxTagsCount);
                    await _botClient.SendMessage(
                        chatId: chatId,
                        text: $"❌ Too many tags. Maximum {MaxTagsCount} tags allowed.",
                        replyMarkup: _keyboardProvider.GetCancelKeyboard(),
                        cancellationToken: cancellationToken).ConfigureAwait(false);
                    return;
                }

                var totalTagsLength = string.Join(",", tags).Length;
                if (totalTagsLength > MaxTagsLength)
                {
                    _logger.LogWarning("⚠ Tags string too long: {Length} chars (max: {MaxLength})", totalTagsLength, MaxTagsLength);
                    await _botClient.SendMessage(
                        chatId: chatId,
                        text: $"❌ Tags string is too long. Maximum {MaxTagsLength} characters allowed.",
                        replyMarkup: _keyboardProvider.GetCancelKeyboard(),
                        cancellationToken: cancellationToken).ConfigureAwait(false);
                    return;
                }

                // Unify tags format: create a single string representation for both gRPC and local repository
                var tagsString = string.Join(",", tags);

                _logger.LogInformation("→ Tags validated: {TagCount} tags, {TotalLength} chars", tags.Count, totalTagsLength);

                // Reset state BEFORE calling external services to prevent race conditions
                // If external services fail, user will start over (which is acceptable)
                _logger.LogInformation("→ Resetting user state before external operations");
                await _userStateRepository.ResetAsync(chatId, cancellationToken).ConfigureAwait(false);

                _logger.LogInformation("Syncing link to Scrapper: chatId={ChatId}, URL={Url}, TagCount={TagCount}", chatId, url, tags.Count);

                // Create a cancellation token with 30 second timeout for gRPC call to Scrapper
                // This prevents the polling loop from being blocked indefinitely
                try
                {
                    using (var grpcTimeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                    {
                        grpcTimeoutCts.CancelAfter(TimeSpan.FromSeconds(30));

                        // Sync to Scrapper using unified tags string
                        var addedToScrapper = await _scrapperGrpcClient.AddLinkAsync(chatId, url, tagsString, grpcTimeoutCts.Token).ConfigureAwait(false);

                        if (!addedToScrapper)
                        {
                            _logger.LogWarning("✗ Failed to sync link to Scrapper: chatId {ChatId}, URL {Url}", chatId, url);
                            await _botClient.SendMessage(
                                chatId: chatId,
                                text: "❌ Error syncing link with server. The service might be temporarily unavailable. Please try again later.",
                                replyMarkup: _keyboardProvider.GetMainKeyboard(),
                                cancellationToken: cancellationToken).ConfigureAwait(false);
                            return;
                        }
                    }
                }
                catch (OperationCanceledException ocEx)
                {
                    _logger.LogError(ocEx, "✗ gRPC timeout while syncing to Scrapper: chatId {ChatId}, URL {Url}", chatId, url);

                    // Only send error message if the cancellation is not from external shutdown
                    if (!cancellationToken.IsCancellationRequested)
                    {
                        await _botClient.SendMessage(
                            chatId: chatId,
                            text: "❌ Timeout connecting to server. The service might be overloaded or unavailable. Please try again later.",
                            replyMarkup: _keyboardProvider.GetMainKeyboard(),
                            cancellationToken: cancellationToken).ConfigureAwait(false);
                    }
                    return;
                }

                _logger.LogInformation("✓ Link synced to Scrapper successfully");

                // Add to local repository after successful Scrapper sync
                _logger.LogInformation("Adding link to local repository: chatId={ChatId}, URL={Url}, TagCount={TagCount}", chatId, url, tags.Count);

                try
                {
                    await _linkRepository.AddAsync(chatId, url, tags, cancellationToken).ConfigureAwait(false);
                    _logger.LogInformation("✓ Link added to local repository successfully");
                }
                catch (OperationCanceledException dbOcEx)
                {
                    _logger.LogError(dbOcEx, "✗ Database timeout while adding link: chatId {ChatId}, URL {Url}", chatId, url);

                    // Only send error message if the cancellation is not from external shutdown
                    if (!cancellationToken.IsCancellationRequested)
                    {
                        await _botClient.SendMessage(
                            chatId: chatId,
                            text: "❌ Timeout saving link to database. Please try again.",
                            replyMarkup: _keyboardProvider.GetMainKeyboard(),
                            cancellationToken: cancellationToken).ConfigureAwait(false);
                    }
                    return;
                }

                // Format success message with proper tag display
                var tagsStr = tags.Any() ? string.Join(", ", tags) : "no tags";
                var successMessage = $"✓ Link added with tags: {tagsStr}";

                await _botClient.SendMessage(
                    chatId: chatId,
                    text: successMessage,
                    replyMarkup: _keyboardProvider.GetMainKeyboard(),
                    cancellationToken: cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "✗ Unexpected error adding link for chat {ChatId}, URL {Url}", chatId, url);

                try
                {
                    await _botClient.SendMessage(
                        chatId: chatId,
                        text: "❌ Error adding link. Please try again later.",
                        replyMarkup: _keyboardProvider.GetMainKeyboard(),
                        cancellationToken: cancellationToken).ConfigureAwait(false);
                }
                catch (Exception sendEx)
                {
                    _logger.LogError(sendEx, "✗ Error sending error message to chat {ChatId}", chatId);
                }

                // Always reset state to prevent user being stuck in intermediate state
                try
                {
                    await _userStateRepository.ResetAsync(chatId, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception resetEx)
                {
                    _logger.LogError(resetEx, "✗ Error resetting user state for chat {ChatId}", chatId);
                }
            }
        }

        private bool IsValidUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                return false;
            }

            try
            {
                var uri = new Uri(url, UriKind.Absolute);
                return uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Invalid URL format: {Url}", url);
                return false;
            }
        }
    }
}
