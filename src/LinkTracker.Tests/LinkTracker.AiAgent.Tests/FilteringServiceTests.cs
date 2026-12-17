namespace LinkTracker.AiAgent.Tests;

using LinkTracker.AiAgent.Configuration;
using LinkTracker.AiAgent.Services;
using LinkTracker.Messaging.Contracts.Configuration;
using LinkTracker.Messaging.Contracts.Models;
using LinkTracker.Messaging.Contracts.Services;
using Microsoft.Extensions.Options;
using Moq;
using Serilog;
using Xunit;

public class FilteringServiceTests
{
    private readonly ILogger _logger;
    private readonly IFilteringService _filteringService;
    private readonly AiAgentConfiguration _configuration;

    public FilteringServiceTests()
    {
        _logger = Mock.Of<ILogger>();

        _configuration = new AiAgentConfiguration
        {
            Filtering = new FilteringSettings
            {
                Enabled = true,
                MinContentLength = 10,
                StopWords = new List<string> { "spam", "ads", "promo", "unwanted" },
                ExcludedAuthors = new List<string> { "bot-user", "spam-account", "admin-bot" }
            }
        };

        var options = Options.Create(_configuration);
        _filteringService = new FilteringService(options, _logger);
    }

    #region TC-2.1: Фильтрация по стоп-словам

    [Fact(DisplayName = "TC-2.1: Текст содержит стоп-слово - должен быть отфильтрован")]
    public void Filter_WhenContentContainsStopWord_ShouldReturnFalse()
    {
        // Arrange
        var message = new RawUpdateMessage
        {
            Id = "msg-001",
            Content = "This is important spam content",
            Author = "regular-user",
            ChatId = 123
        };

        // Act
        var result = _filteringService.Filter(message);

        // Assert
        Assert.False(result);
    }

    [Fact(DisplayName = "TC-2.1: Текст содержит несколько стоп-слов - должен быть отфильтрован")]
    public void Filter_WhenContentContainsMultipleStopWords_ShouldReturnFalse()
    {
        // Arrange
        var message = new RawUpdateMessage
        {
            Id = "msg-002",
            Content = "Check out our ads and promo offers",
            Author = "regular-user",
            ChatId = 123
        };

        // Act
        var result = _filteringService.Filter(message);

        // Assert
        Assert.False(result);
    }

    [Fact(DisplayName = "TC-2.1: Текст содержит стоп-слово в разном регистре - должен быть отфильтрован")]
    public void Filter_WhenContentContainsStopWordDifferentCase_ShouldReturnFalse()
    {
        // Arrange
        var message = new RawUpdateMessage
        {
            Id = "msg-003",
            Content = "This is SPAM content in uppercase",
            Author = "regular-user",
            ChatId = 123
        };

        // Act
        var result = _filteringService.Filter(message);

        // Assert
        Assert.False(result);
    }

    [Fact(DisplayName = "TC-2.1: Текст содержит стоп-слово как часть другого слова")]
    public void Filter_WhenStopWordIsPartOfWord_ShouldReturnFalse()
    {
        // Arrange - "spam" is contained in "spammy"
        var message = new RawUpdateMessage
        {
            Id = "msg-004",
            Content = "This is a spammy update",
            Author = "regular-user",
            ChatId = 123
        };

        // Act
        var result = _filteringService.Filter(message);

        // Assert
        Assert.False(result);
    }

    #endregion

    #region TC-2.2: Фильтрация по авторам

    [Fact(DisplayName = "TC-2.2: Автор в списке исключённых - должен быть отфильтрован")]
    public void Filter_WhenAuthorIsExcluded_ShouldReturnFalse()
    {
        // Arrange
        var message = new RawUpdateMessage
        {
            Id = "msg-005",
            Content = "Valid content that passes length and stop word checks",
            Author = "bot-user",
            ChatId = 123
        };

        // Act
        var result = _filteringService.Filter(message);

        // Assert
        Assert.False(result);
    }

    [Fact(DisplayName = "TC-2.2: Автор в списке исключённых с разным регистром - должен быть отфильтрован")]
    public void Filter_WhenAuthorIsExcludedDifferentCase_ShouldReturnFalse()
    {
        // Arrange
        var message = new RawUpdateMessage
        {
            Id = "msg-006",
            Content = "Valid content that passes length and stop word checks",
            Author = "BOT-USER",
            ChatId = 123
        };

        // Act
        var result = _filteringService.Filter(message);

        // Assert
        Assert.False(result);
    }

    [Fact(DisplayName = "TC-2.2: Несколько исключённых авторов - первый автор отфильтрован")]
    public void Filter_WhenMultipleExcludedAuthors_ShouldFilterAllOfThem()
    {
        // Arrange
        var authors = new[] { "bot-user", "spam-account", "admin-bot" };

        foreach (var author in authors)
        {
            var message = new RawUpdateMessage
            {
                Id = $"msg-{author}",
                Content = "Valid content that passes length and stop word checks",
                Author = author,
                ChatId = 123
            };

            // Act
            var result = _filteringService.Filter(message);

            // Assert
            Assert.False(result, $"Author {author} should be filtered");
        }
    }

    #endregion

    #region TC-2.3: Фильтрация по минимальной длине

    [Fact(DisplayName = "TC-2.3: Текст короче минимальной длины - должен быть отфильтрован")]
    public void Filter_WhenContentTooShort_ShouldReturnFalse()
    {
        // Arrange
        var message = new RawUpdateMessage
        {
            Id = "msg-007",
            Content = "short",
            Author = "regular-user",
            ChatId = 123
        };

        // Act
        var result = _filteringService.Filter(message);

        // Assert
        Assert.False(result);
    }

    [Fact(DisplayName = "TC-2.3: Пустое содержимое - должно быть отфильтровано")]
    public void Filter_WhenContentEmpty_ShouldReturnFalse()
    {
        // Arrange
        var message = new RawUpdateMessage
        {
            Id = "msg-008",
            Content = string.Empty,
            Author = "regular-user",
            ChatId = 123
        };

        // Act
        var result = _filteringService.Filter(message);

        // Assert
        Assert.False(result);
    }

    [Fact(DisplayName = "TC-2.3: Только пробелы - должно быть отфильтровано")]
    public void Filter_WhenContentIsOnlyWhitespace_ShouldReturnFalse()
    {
        // Arrange
        var message = new RawUpdateMessage
        {
            Id = "msg-009",
            Content = "   ",
            Author = "regular-user",
            ChatId = 123
        };

        // Act
        var result = _filteringService.Filter(message);

        // Assert
        Assert.False(result);
    }

    [Fact(DisplayName = "TC-2.3: Текст ровно равен минимальной длине - должен пройти")]
    public void Filter_WhenContentEqualMinLength_ShouldReturnTrue()
    {
        // Arrange
        var message = new RawUpdateMessage
        {
            Id = "msg-010",
            Content = "1234567890", // exactly 10 characters
            Author = "regular-user",
            ChatId = 123
        };

        // Act
        var result = _filteringService.Filter(message);

        // Assert
        Assert.True(result);
    }

    [Fact(DisplayName = "TC-2.3: Текст длиннее минимальной длины - должен пройти")]
    public void Filter_WhenContentLongerThanMinLength_ShouldReturnTrue()
    {
        // Arrange
        var message = new RawUpdateMessage
        {
            Id = "msg-011",
            Content = "This is a valid content that is long enough",
            Author = "regular-user",
            ChatId = 123
        };

        // Act
        var result = _filteringService.Filter(message);

        // Assert
        Assert.True(result);
    }

    #endregion

    #region TC-2.4: Валидное обновление проходит фильтрацию

    [Fact(DisplayName = "TC-2.4: Валидное обновление - все проверки пройдены")]
    public void Filter_WhenMessageIsValid_ShouldReturnTrue()
    {
        // Arrange
        var message = new RawUpdateMessage
        {
            Id = "msg-012",
            Content = "This is a valid content that passes all filters",
            Author = "regular-user",
            ChatId = 123,
            LinkUrl = "https://example.com",
            Title = "Test Article"
        };

        // Act
        var result = _filteringService.Filter(message);

        // Assert
        Assert.True(result);
    }

    [Fact(DisplayName = "TC-2.4: Валидное обновление с разными авторами")]
    public void Filter_WhenMessageHasValidAuthor_ShouldReturnTrue()
    {
        // Arrange
        var validAuthors = new[] { "alice", "bob", "charlie", "user123" };

        foreach (var author in validAuthors)
        {
            var message = new RawUpdateMessage
            {
                Id = $"msg-{author}",
                Content = "This is a valid content that passes all filters",
                Author = author,
                ChatId = 123
            };

            // Act
            var result = _filteringService.Filter(message);

            // Assert
            Assert.True(result, $"Author {author} should pass the filter");
        }
    }

    [Fact(DisplayName = "TC-2.4: Валидное обновление - граничный случай минимальной длины")]
    public void Filter_WhenMessageIsValidBoundary_ShouldReturnTrue()
    {
        // Arrange - exactly at minimum length with no stop words
        var message = new RawUpdateMessage
        {
            Id = "msg-013",
            Content = "This is ok",
            Author = "valid-user",
            ChatId = 123
        };

        // Act
        var result = _filteringService.Filter(message);

        // Assert
        Assert.True(result);
    }

    #endregion

    #region Фильтрация отключена

    [Fact(DisplayName = "Когда фильтрация отключена - все сообщения должны пройти")]
    public void Filter_WhenFilteringDisabled_ShouldReturnTrueForAnyContent()
    {
        // Arrange
        var config = new AiAgentConfiguration
        {
            Filtering = new FilteringSettings
            {
                Enabled = false,
                MinContentLength = 10,
                StopWords = new List<string> { "spam" },
                ExcludedAuthors = new List<string> { "bot-user" }
            }
        };

        var options = Options.Create(config);
        var service = new FilteringService(options, _logger);

        var message = new RawUpdateMessage
        {
            Id = "msg-014",
            Content = "spam",
            Author = "bot-user",
            ChatId = 123
        };

        // Act
        var result = service.Filter(message);

        // Assert
        Assert.True(result);
    }

    #endregion

    #region Комбинированные сценарии

    [Fact(DisplayName = "Комбинированный: стоп-слово + исключённый автор")]
    public void Filter_WhenContentHasStopWordAndExcludedAuthor_ShouldReturnFalse()
    {
        // Arrange
        var message = new RawUpdateMessage
        {
            Id = "msg-015",
            Content = "This is spam content",
            Author = "bot-user",
            ChatId = 123
        };

        // Act
        var result = _filteringService.Filter(message);

        // Assert
        Assert.False(result);
    }

    [Fact(DisplayName = "Комбинированный: короткий текст + стоп-слово")]
    public void Filter_WhenContentTooShortAndHasStopWord_ShouldReturnFalse()
    {
        // Arrange
        var message = new RawUpdateMessage
        {
            Id = "msg-016",
            Content = "spam",
            Author = "regular-user",
            ChatId = 123
        };

        // Act
        var result = _filteringService.Filter(message);

        // Assert
        Assert.False(result);
    }

    #endregion
}
