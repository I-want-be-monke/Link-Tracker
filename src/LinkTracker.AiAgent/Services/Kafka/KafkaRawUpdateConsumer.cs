namespace LinkTracker.AiAgent.Services.Kafka;

using Confluent.Kafka;
using LinkTracker.Messaging.Contracts.Configuration;
using LinkTracker.Messaging.Contracts.Models;
using LinkTracker.Messaging.Contracts.Services;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Serilog;

public class KafkaRawUpdateConsumer : BackgroundService
{
    private readonly IConsumer<string, RawUpdateMessage> _consumer;
    private readonly IProducer<string, ProcessedUpdateMessage> _processedProducer;
    private readonly IProducer<string, string> _dlqProducer;
    private readonly IFilteringService _filteringService;
    private readonly ISummarizationService _summarizationService;
    private readonly IPrioritizationService _prioritizationService;
    private readonly IGroupingService _groupingService;
    private readonly AiAgentKafkaSettings _kafkaSettings;
    private readonly DeadLetterQueueSettings _dlqSettings;
    private readonly ILogger _logger;
    private Timer? _groupFlushTimer;

    public KafkaRawUpdateConsumer(
        KafkaFactory kafkaFactory,
        IFilteringService filteringService,
        ISummarizationService summarizationService,
        IPrioritizationService prioritizationService,
        IGroupingService groupingService,
        IOptions<AiAgentKafkaSettings> kafkaOptions,
        IOptions<DeadLetterQueueSettings> dlqOptions,
        ILogger logger)
    {
        _consumer = kafkaFactory.CreateRawUpdateConsumer();
        _processedProducer = kafkaFactory.CreateProcessedUpdateProducer();
        _dlqProducer = kafkaFactory.CreateDlqProducer();
        _filteringService = filteringService;
        _summarizationService = summarizationService;
        _prioritizationService = prioritizationService;
        _groupingService = groupingService;
        _kafkaSettings = kafkaOptions.Value;
        _dlqSettings = dlqOptions.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Consume blocks until a record arrives. Let the host start the health endpoint first.
        await Task.Yield();
        _consumer.Subscribe(_kafkaSettings.RawUpdatesTopic);
        _logger.Information("Subscribed to topic: {Topic}", _kafkaSettings.RawUpdatesTopic);

        // Start a timer to periodically flush grouped messages
        _groupFlushTimer = new Timer(
            _ => FlushGroupedMessages(stoppingToken), null,
            TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var cr = _consumer.Consume(stoppingToken);

                    if (cr == null)
                    {
                        continue;
                    }

                    _logger.Debug("Received message from topic {Topic}: {MessageId}",
                        _kafkaSettings.RawUpdatesTopic, cr.Message.Value.Id);

                    await ProcessMessage(cr.Message.Value, stoppingToken);

                    try
                    {
                        _consumer.Commit(cr);
                    }
                    catch (KafkaException ex)
                    {
                        _logger.Error(ex, "Error committing message offset");
                    }
                }
                catch (ConsumeException ex)
                {
                    _logger.Error(ex, "Error consuming message from Kafka");
                    if (_dlqSettings.Enabled)
                    {
                        await SendToDlq(ex.Message ?? "Unknown error", ex, stoppingToken);
                    }
                }
            }
        }
        finally
        {
            _groupFlushTimer?.Dispose();
            await _groupingService.FlushPendingMessages(stoppingToken);
            _consumer.Close();
            _processedProducer.Dispose();
            _dlqProducer.Dispose();
            _logger.Information("Kafka consumer service stopped");
        }
    }

    private async Task ProcessMessage(RawUpdateMessage rawMessage, CancellationToken cancellationToken)
    {
        try
        {
            // Step 1: Filter message
            if (!_filteringService.Filter(rawMessage))
            {
                _logger.Information("Message {MessageId} was filtered out", rawMessage.Id);

                // Filtered messages are not published to processed-updates topic
                // They are just dropped (no further processing)
                return;
            }

            // Step 2: Summarize content if needed
            var (summarizedContent, wasSummarized, summarizerUsed) =
                await _summarizationService.SummarizeIfNeeded(rawMessage.Content, cancellationToken);

            var contentForPrioritization = wasSummarized ? summarizedContent : rawMessage.Content;

            // Step 3: Calculate priority based on content
            var priority = _prioritizationService.CalculatePriority(contentForPrioritization);

            // Step 4: Create processed message
            var processedMessage = new ProcessedUpdateMessage
            {
                Id = Guid.NewGuid().ToString(),
                LinkUrl = rawMessage.LinkUrl,
                Title = rawMessage.Title,
                OriginalContent = rawMessage.Content,
                SummarizedContent = wasSummarized ? summarizedContent : null,
                Author = rawMessage.Author,
                ChatId = rawMessage.ChatId,
                UserId = rawMessage.UserId,
                UpdatedAt = rawMessage.UpdatedAt,
                Source = rawMessage.Source,
                Priority = priority,
                WasFiltered = false,
                WasSummarized = wasSummarized,
                WasGrouped = false,
                Metadata = rawMessage.Metadata,
                ProcessingMetadata = new ProcessingMetadata
                {
                    RawMessageId = rawMessage.Id,
                    ProcessedAt = DateTime.UtcNow,
                    ContentLengthBefore = rawMessage.Content.Length,
                    ContentLengthAfter = (wasSummarized ? summarizedContent : rawMessage.Content).Length,
                    SummarizerUsed = wasSummarized ? summarizerUsed : null
                }
            };

            // Step 5: Add to grouping buffer
            await _groupingService.AddMessageToGroup(processedMessage, cancellationToken);

            // Try to get a grouped message ready to send
            var groupedMessage = await _groupingService.TryGetGroupedMessage(rawMessage.ChatId, cancellationToken);
            if (groupedMessage != null)
            {
                await ProduceProcessedMessage(groupedMessage, cancellationToken);
            }

            _logger.Information("Message {MessageId} processed successfully. Priority: {Priority}, Summarized: {Summarized}",
                rawMessage.Id, priority, wasSummarized);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Error processing message {MessageId}", rawMessage.Id);

            if (_dlqSettings.Enabled)
            {
                await SendToDlq(rawMessage.Id, ex, cancellationToken);
            }
        }
    }

    private async Task ProduceProcessedMessage(ProcessedUpdateMessage message, CancellationToken cancellationToken)
    {
        try
        {
            var dr = await _processedProducer.ProduceAsync(
                _kafkaSettings.ProcessedUpdatesTopic,
                new Message<string, ProcessedUpdateMessage> { Key = message.Id, Value = message },
                cancellationToken);

            _logger.Debug("Produced processed message to topic {Topic}: {MessageId}",
                _kafkaSettings.ProcessedUpdatesTopic, message.Id);
        }
        catch (ProduceException<string, ProcessedUpdateMessage> ex)
        {
            _logger.Error(ex, "Error producing processed message {MessageId}", message.Id);
            throw;
        }
    }

    private async Task SendToDlq(string messageId, Exception ex, CancellationToken cancellationToken)
    {
        try
        {
            var dlqMessage = new { messageId, error = ex.Message, timestamp = DateTime.UtcNow };
            var dlqMessageJson = System.Text.Json.JsonSerializer.Serialize(dlqMessage);

            await _dlqProducer.ProduceAsync(
                _dlqSettings.TopicName,
                new Message<string, string> { Key = messageId, Value = dlqMessageJson },
                cancellationToken);

            _logger.Information("Message {MessageId} sent to DLQ", messageId);
        }
        catch (Exception dlqEx)
        {
            _logger.Error(dlqEx, "Error sending message {MessageId} to DLQ", messageId);
        }
    }

    private async void FlushGroupedMessages(CancellationToken cancellationToken)
    {
        try
        {
            await _groupingService.FlushPendingMessages(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Error flushing grouped messages");
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.Information("Stopping Kafka raw update consumer");
        await _groupingService.FlushPendingMessages(cancellationToken);
        await base.StopAsync(cancellationToken);
    }
}
