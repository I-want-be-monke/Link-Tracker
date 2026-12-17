namespace LinkTracker.AiAgent.Tests;

using LinkTracker.AiAgent.Configuration;
using LinkTracker.AiAgent.Services;
using LinkTracker.AiAgent.Services.Summarizers;
using LinkTracker.Messaging.Contracts.Configuration;
using Microsoft.Extensions.Options;
using Moq;
using Serilog;
using Xunit;

public class SummarizationServiceTests
{
    private readonly ILogger _logger;
    private readonly AiAgentConfiguration _configuration;

    public SummarizationServiceTests()
    {
        _logger = Mock.Of<ILogger>();

        _configuration = new AiAgentConfiguration
        {
            Summarization = new SummarizationSettings
            {
                Enabled = true,
                SummarizerType = "Truncate",
                TextThreshold = 500,
                MaxSummaryLength = 300,
                YandexGptApiKey = "",
                YandexGptModelUri = ""
            }
        };
    }

    #region TC-3.1: Суммаризация длинного текста

    [Fact(DisplayName = "TC-3.1: Текст длиннее порога - должна быть суммаризация")]
    public async Task SummarizeIfNeeded_WhenContentLongerThanThreshold_ShouldSummarize()
    {
        // Arrange
        var summarizer = new TruncateSummarizer(300);
        var config = new AiAgentConfiguration
        {
            Summarization = new SummarizationSettings
            {
                Enabled = true,
                SummarizerType = "Truncate",
                TextThreshold = 500,
                MaxSummaryLength = 300
            }
        };

        var options = Options.Create(config);
        var service = new SummarizationService(options, summarizer, _logger);

        var longContent = new string('a', 600);

        // Act
        var (result, wasSummarized, summarizerUsed) =
            await service.SummarizeIfNeeded(longContent, CancellationToken.None);

        // Assert
        Assert.True(wasSummarized);
        Assert.NotNull(result);
        Assert.True(result.Length <= 303); // 300 + "..."
        Assert.EndsWith("...", result);
    }

    [Fact(DisplayName = "TC-3.1: Очень длинный текст - суммаризируется до макс длины")]
    public async Task SummarizeIfNeeded_WhenContentIsVeryLong_ShouldTruncateToMaxLength()
    {
        // Arrange
        var summarizer = new TruncateSummarizer(300);
        var config = new AiAgentConfiguration
        {
            Summarization = new SummarizationSettings
            {
                Enabled = true,
                SummarizerType = "Truncate",
                TextThreshold = 500,
                MaxSummaryLength = 300
            }
        };

        var options = Options.Create(config);
        var service = new SummarizationService(options, summarizer, _logger);

        var veryLongContent = new string('b', 10000);

        // Act
        var (result, wasSummarized, summarizerUsed) =
            await service.SummarizeIfNeeded(veryLongContent, CancellationToken.None);

        // Assert
        Assert.True(wasSummarized);
        Assert.NotNull(result);
        Assert.True(result.Length <= 303); // 300 + "..."
        Assert.EndsWith("...", result);
    }

    #endregion

    #region TC-3.2: Короткий текст не меняется

    [Fact(DisplayName = "TC-3.2: Текст короче порога - суммаризация не выполняется")]
    public async Task SummarizeIfNeeded_WhenContentShorterThanThreshold_ShouldNotSummarize()
    {
        // Arrange
        var summarizer = new TruncateSummarizer(300);
        var config = new AiAgentConfiguration
        {
            Summarization = new SummarizationSettings
            {
                Enabled = true,
                SummarizerType = "Truncate",
                TextThreshold = 500,
                MaxSummaryLength = 300
            }
        };

        var options = Options.Create(config);
        var service = new SummarizationService(options, summarizer, _logger);

        var shortContent = "This is a short content";

        // Act
        var (result, wasSummarized, summarizerUsed) =
            await service.SummarizeIfNeeded(shortContent, CancellationToken.None);

        // Assert
        Assert.False(wasSummarized);
        Assert.Equal(shortContent, result);
        Assert.Equal("none", summarizerUsed);
    }

    [Fact(DisplayName = "TC-3.2: Текст ровно равен порогу - суммаризация не выполняется")]
    public async Task SummarizeIfNeeded_WhenContentEqualToThreshold_ShouldNotSummarize()
    {
        // Arrange
        var summarizer = new TruncateSummarizer(300);
        var config = new AiAgentConfiguration
        {
            Summarization = new SummarizationSettings
            {
                Enabled = true,
                SummarizerType = "Truncate",
                TextThreshold = 500,
                MaxSummaryLength = 300
            }
        };

        var options = Options.Create(config);
        var service = new SummarizationService(options, summarizer, _logger);

        var content = new string('d', 500);

        // Act
        var (result, wasSummarized, summarizerUsed) =
            await service.SummarizeIfNeeded(content, CancellationToken.None);

        // Assert
        Assert.False(wasSummarized);
        Assert.Equal(content, result);
    }

    #endregion

    #region TruncateSummarizer тесты

    [Fact(DisplayName = "TruncateSummarizer: Текст обрезается до maxLength")]
    public async Task TruncateSummarizer_WhenContentLonger_ShouldTruncateAndAddEllipsis()
    {
        // Arrange
        var summarizer = new TruncateSummarizer(100);
        var content = new string('x', 150);

        // Act
        var result = await summarizer.Summarize(content, CancellationToken.None);

        // Assert
        Assert.EndsWith("...", result);
        Assert.StartsWith("xxx", result);
        Assert.True(result.Length <= 103); // at most 100 + "..."
    }

    [Fact(DisplayName = "TruncateSummarizer: Текст короче maxLength - не меняется")]
    public async Task TruncateSummarizer_WhenContentShorter_ShouldReturnAsIs()
    {
        // Arrange
        var summarizer = new TruncateSummarizer(100);
        var content = "Short content";

        // Act
        var result = await summarizer.Summarize(content, CancellationToken.None);

        // Assert
        Assert.Equal(content, result);
        Assert.DoesNotContain("...", result);
    }

    #endregion
}
