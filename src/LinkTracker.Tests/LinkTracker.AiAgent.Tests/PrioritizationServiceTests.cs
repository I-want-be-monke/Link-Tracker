namespace LinkTracker.AiAgent.Tests;

using LinkTracker.AiAgent.Services;
using LinkTracker.Messaging.Contracts.Configuration;
using LinkTracker.Messaging.Contracts.Models;
using Microsoft.Extensions.Options;
using Serilog;
using Xunit;

public class PrioritizationServiceTests
{
    private readonly PrioritizationService _service;
    private readonly PrioritizationSettings _settings;

    public PrioritizationServiceTests()
    {
        _settings = new PrioritizationSettings
        {
            Enabled = true,
            HighKeywords = new List<string> { "critical", "urgent", "breaking", "security", "bug fix" },
            LowKeywords = new List<string> { "minor", "typo", "chore", "docs", "documentation" }
        };

        var options = Options.Create(_settings);
        _service = new PrioritizationService(options, Log.Logger);
    }

    // TC-1.1: Обновление высокой значимости
    [Fact]
    public void CalculatePriority_WithHighKeyword_ReturnsHigh()
    {
        // Arrange
        var content = "This is a critical bug fix for security vulnerability";

        // Act
        var priority = _service.CalculatePriority(content);

        // Assert
        Assert.Equal(Priority.High, priority);
    }

    [Fact]
    public void CalculatePriority_WithMultipleHighKeywords_ReturnsHigh()
    {
        // Arrange
        var content = "urgent breaking changes in critical security module";

        // Act
        var priority = _service.CalculatePriority(content);

        // Assert
        Assert.Equal(Priority.High, priority);
    }

    [Fact]
    public void CalculatePriority_WithHighKeywordCaseInsensitive_ReturnsHigh()
    {
        // Arrange
        var content = "CRITICAL BUG FIX NEEDED IMMEDIATELY";

        // Act
        var priority = _service.CalculatePriority(content);

        // Assert
        Assert.Equal(Priority.High, priority);
    }

    // TC-1.2: Обновление обычной значимости
    [Fact]
    public void CalculatePriority_WithoutKeywords_ReturnsMedium()
    {
        // Arrange
        var content = "This is a regular update to the system without any special keywords";

        // Act
        var priority = _service.CalculatePriority(content);

        // Assert
        Assert.Equal(Priority.Medium, priority);
    }

    [Fact]
    public void CalculatePriority_WithEmptyContent_ReturnsMedium()
    {
        // Arrange
        var content = "";

        // Act
        var priority = _service.CalculatePriority(content);

        // Assert
        Assert.Equal(Priority.Medium, priority);
    }

    [Fact]
    public void CalculatePriority_WithNullContent_ReturnsMedium()
    {
        // Arrange
        string? content = null;

        // Act
        var priority = _service.CalculatePriority(content);

        // Assert
        Assert.Equal(Priority.Medium, priority);
    }

    // TC-1.3: Обновление низкой значимости
    [Fact]
    public void CalculatePriority_WithLowKeyword_ReturnsLow()
    {
        // Arrange
        var content = "Fixed a minor typo in the documentation";

        // Act
        var priority = _service.CalculatePriority(content);

        // Assert
        Assert.Equal(Priority.Low, priority);
    }

    [Fact]
    public void CalculatePriority_WithMultipleLowKeywords_ReturnsLow()
    {
        // Arrange
        var content = "chore: update docs with minor comment fixes";

        // Act
        var priority = _service.CalculatePriority(content);

        // Assert
        Assert.Equal(Priority.Low, priority);
    }

    [Fact]
    public void CalculatePriority_WithLowKeywordCaseInsensitive_ReturnsLow()
    {
        // Arrange
        var content = "TYPO FIX IN DOCS";

        // Act
        var priority = _service.CalculatePriority(content);

        // Assert
        Assert.Equal(Priority.Low, priority);
    }

    // High priority keywords should override low priority keywords
    [Fact]
    public void CalculatePriority_WithBothHighAndLowKeywords_ReturnsHigh()
    {
        // Arrange
        var content = "critical security update: fixed minor typo in documentation";

        // Act
        var priority = _service.CalculatePriority(content);

        // Assert
        Assert.Equal(Priority.High, priority);
    }

    [Fact]
    public void CalculatePriority_WhenDisabled_ReturnsMedium()
    {
        // Arrange
        var settings = new PrioritizationSettings
        {
            Enabled = false,
            HighKeywords = new List<string> { "critical" },
            LowKeywords = new List<string> { "minor" }
        };
        var options = Options.Create(settings);
        var service = new PrioritizationService(options, Log.Logger);
        var content = "This is a critical bug";

        // Act
        var priority = service.CalculatePriority(content);

        // Assert
        Assert.Equal(Priority.Medium, priority);
    }

    [Fact]
    public void CalculatePriority_WithWhitespaceContent_ReturnsMedium()
    {
        // Arrange
        var content = "   \t\n  ";

        // Act
        var priority = _service.CalculatePriority(content);

        // Assert
        Assert.Equal(Priority.Medium, priority);
    }

    [Fact]
    public void CalculatePriority_WithKeywordAsSubstring_ReturnsCorrectPriority()
    {
        // Arrange
        var highContent = "This is not critical information";
        var lowContent = "This documentation is minor";

        // Act
        var highPriority = _service.CalculatePriority(highContent);
        var lowPriority = _service.CalculatePriority(lowContent);

        // Assert - keywords should match even as substrings
        Assert.Equal(Priority.High, highPriority);
        Assert.Equal(Priority.Low, lowPriority);
    }
}
