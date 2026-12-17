using LinkTracker.Bot.Data;
using LinkTracker.Scrapper.Repositories.ORM;
using LinkTracker.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Testcontainers.PostgreSql;

namespace LinkTracker.Tests.Integration;

public class SubscriptionTests
{
    [DockerFact]
    public async Task Subscriptions_KeepChatIdsAndTags_UntilLastSubscriberLeaves()
    {
        await using var postgres = new PostgreSqlBuilder().WithImage("postgres:16-alpine").Build();
        await postgres.StartAsync();
        var options = new DbContextOptionsBuilder<LinkTrackerDbContext>()
            .UseNpgsql(postgres.GetConnectionString()).Options;
        await using var db = new LinkTrackerDbContext(options);
        await db.Database.MigrateAsync();
        var chats = new OrmTelegramChatRepository(db, NullLogger<OrmTelegramChatRepository>.Instance);
        var links = new OrmLinkRepository(db, NullLogger<OrmLinkRepository>.Instance);
        const string url = "https://github.com/dotnet/runtime";

        await chats.AddAsync(11);
        await chats.AddAsync(22);
        await links.AddAsync(11, url, "runtime, dotnet, dotnet");
        await links.AddAsync(22, url, null);
        db.ChangeTracker.Clear();

        Assert.Equal(new long[] { 11, 22 }, (await links.GetAllAsync()).Select(x => x.ChatId).Order());
        var first = Assert.Single(await links.GetByChatIdAsync(11));
        Assert.Equal(11, first.ChatId);
        Assert.Equal(new[] { "dotnet", "runtime" }, first.Tags);
        await Assert.ThrowsAsync<InvalidOperationException>(() => links.AddAsync(11, url, null));

        await chats.RemoveAsync(11);
        Assert.False(await links.ExistsAsync(11, url));
        Assert.True(await links.ExistsAsync(22, url));
        await links.RemoveAsync(22, url);
        Assert.Empty(await links.GetAllAsync());
        Assert.False(await db.Links.AnyAsync());
        Assert.False(await db.LinkTags.AnyAsync());
    }
}
