using LinkTracker.Bot.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;

namespace LinkTracker.Bot.Tests.Services;

public class TelegramBotHostedServiceTests
{
    [Fact]
    public async Task StartAsync_RegistersCommandsAndStartsOnlyOneReceiver()
    {
        var client = new Mock<ITelegramBotClientWrapper>();
        var commands = new List<BotCommand>();
        CancellationToken polling = default;
        client.Setup(x => x.SetMyCommandsAsync(It.IsAny<IEnumerable<BotCommand>>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<BotCommand>, CancellationToken>((items, _) => commands.AddRange(items))
            .Returns(Task.CompletedTask);
        client.Setup(x => x.StartReceiving(It.IsAny<IUpdateHandler>(), It.IsAny<ReceiverOptions>(), It.IsAny<CancellationToken>()))
            .Callback<IUpdateHandler, ReceiverOptions, CancellationToken>((_, _, token) => polling = token);

        using var service = new TelegramBotHostedService(
            client.Object, Mock.Of<IServiceScopeFactory>(), NullLoggerFactory.Instance,
            Mock.Of<IHostApplicationLifetime>(), NullLogger<TelegramBotHostedService>.Instance);

        await service.StartAsync(CancellationToken.None);
        await service.StartAsync(CancellationToken.None);

        Assert.Contains(commands, c => c.Command == "start" && c.Description == "Начало работы");
        Assert.Contains(commands, c => c.Command == "help" && c.Description == "Список команд");
        Assert.Equal(6, commands.Select(c => c.Command).Distinct().Count());
        client.Verify(x => x.StartReceiving(It.IsAny<IUpdateHandler>(), It.IsAny<ReceiverOptions>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.False(polling.IsCancellationRequested);
        await service.StopAsync(CancellationToken.None);
        Assert.True(polling.IsCancellationRequested);
    }
}
