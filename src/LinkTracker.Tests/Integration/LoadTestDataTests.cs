using LinkTracker.Bot.Data;
using LinkTracker.Scrapper.Repositories;
using LinkTracker.Scrapper.Repositories.ORM;
using LinkTracker.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LinkTracker.Tests.Integration
{
    /// <summary>
    /// Тест для загрузки тестовых данных в БД
    ///
    /// Использование:
    /// dotnet test --filter "FullyQualifiedName=LinkTracker.Tests.Integration.LoadTestDataTests.LoadTestData"
    ///
    /// Или через Visual Studio Test Explorer: Run -> LoadTestData
    /// </summary>
    public class LoadTestDataTests : IAsyncLifetime
    {
        private readonly ServiceProvider _serviceProvider;
        private LinkTrackerDbContext? _dbContext;

        // Параметры тестовых данных
        private const int DefaultChatsCount = 1000;
        private const int DefaultLinksPerChat = 100;

        public LoadTestDataTests()
        {
            var connectionString = Environment.GetEnvironmentVariable("TEST_DB_CONNECTION")
                ?? "Host=localhost;Port=5432;Database=linktracker_test;Username=postgres;Password=postgres";

            var services = new ServiceCollection();
            services.AddLogging(x => x.AddConsole().SetMinimumLevel(LogLevel.Information));
            services.AddDbContext<LinkTrackerDbContext>(options =>
                options.UseNpgsql(connectionString));
            services.AddScoped<ILinkRepository, OrmLinkRepository>();
            services.AddScoped<ITelegramChatRepository, OrmTelegramChatRepository>();

            _serviceProvider = services.BuildServiceProvider();
        }

        public async Task InitializeAsync()
        {
            _dbContext = _serviceProvider.GetRequiredService<LinkTrackerDbContext>();

            // Применить миграции
            await _dbContext.Database.MigrateAsync();
        }

        public async Task DisposeAsync()
        {
            if (_dbContext is not null)
            {
                await _dbContext.DisposeAsync();
            }

            _serviceProvider?.Dispose();
        }

        [Fact(Skip = "Run only manually to load test data")]
        public async Task LoadTestData()
        {
            // Это тест, который нужно запустить вручную для загрузки тестовых данных
            // По умолчанию пропущен, чтобы не загружать данные при обычном запуске тестов

            var linkRepository = _serviceProvider.GetRequiredService<ILinkRepository>();
            var chatRepository = _serviceProvider.GetRequiredService<ITelegramChatRepository>();

            // Загрузить тестовые данные
            await LoadTestDataAsync(linkRepository, chatRepository, DefaultChatsCount, DefaultLinksPerChat);

            // Проверить, что данные были загружены
            var linksCount = await _dbContext!.Links.CountAsync();
            var chatsCount = await _dbContext.Chats.CountAsync();

            Assert.True(linksCount >= DefaultChatsCount * DefaultLinksPerChat * 0.95); // Допуск 5% на дубликаты
            Assert.True(chatsCount == DefaultChatsCount);
        }

        [Fact(Skip = "Run only manually to load test data - Small dataset")]
        public async Task LoadTestDataSmall()
        {
            // Меньший набор для быстрого тестирования
            // 100 чатов с 10 ссылками каждый = 1000 ссылок

            var linkRepository = _serviceProvider.GetRequiredService<ILinkRepository>();
            var chatRepository = _serviceProvider.GetRequiredService<ITelegramChatRepository>();

            await LoadTestDataAsync(linkRepository, chatRepository, 100, 10);

            var linksCount = await _dbContext!.Links.CountAsync();
            Assert.True(linksCount >= 900);
        }

        [DatabaseFact]
        public async Task VerifyTestDataExists()
        {
            // Проверить, что хотя бы какие-то данные в БД
            var linksCount = await _dbContext!.Links.CountAsync();
            var chatsCount = await _dbContext.Chats.CountAsync();

            // Хотя бы какие-то данные должны быть
            Assert.True(linksCount > 0, "No links found in database");
            Assert.True(chatsCount > 0, "No chats found in database");
        }

        [DatabaseFact]
        public async Task ClearTestData()
        {
            // ВНИМАНИЕ: Это удалит все данные из БД!
            // Используйте только для очистки перед повторной загрузкой данных

            if (Environment.GetEnvironmentVariable("ALLOW_CLEAR_DATA") != "true")
            {
                Assert.Fail("Set ALLOW_CLEAR_DATA=true environment variable to allow clearing data");
            }

            // Удалить все ссылки и чаты
            _dbContext!.Links.RemoveRange(_dbContext.Links);
            _dbContext.Chats.RemoveRange(_dbContext.Chats);
            await _dbContext.SaveChangesAsync();

            var linksCount = await _dbContext.Links.CountAsync();
            var chatsCount = await _dbContext.Chats.CountAsync();

            Assert.Equal(0, linksCount);
            Assert.Equal(0, chatsCount);
        }

        private async Task LoadTestDataAsync(
            ILinkRepository linkRepository,
            ITelegramChatRepository chatRepository,
            int chatsCount,
            int linksPerChat)
        {
            var logger = _serviceProvider.GetRequiredService<ILogger<LoadTestDataTests>>();
            logger.LogInformation("Starting test data loading...");
            logger.LogInformation("Target: {ChatsCount} chats with {LinksPerChat} links each = {TotalLinks} total links",
                chatsCount, linksPerChat, chatsCount * linksPerChat);

            var sw = System.Diagnostics.Stopwatch.StartNew();

            // Первая фаза: создание чатов
            logger.LogInformation("Phase 1: Creating {ChatsCount} chats...", chatsCount);
            for (int chatId = 1; chatId <= chatsCount; chatId++)
            {
                var chatExists = await chatRepository.ExistsAsync(chatId);
                if (!chatExists)
                {
                    await chatRepository.AddAsync(chatId);
                }

                if (chatId % 100 == 0)
                {
                    logger.LogInformation("Created {ChatId} chats...", chatId);
                }
            }

            sw.Stop();
            logger.LogInformation("Phase 1 completed in {ElapsedMs}ms", sw.ElapsedMilliseconds);

            // Вторая фаза: добавление ссылок
            sw.Restart();
            logger.LogInformation("Phase 2: Adding {TotalLinks} links...", chatsCount * linksPerChat);

            var sampleUrls = new[]
            {
                "https://github.com/example/repo1",
                "https://github.com/example/repo2",
                "https://github.com/example/repo3",
                "https://stackoverflow.com/questions/123456",
                "https://stackoverflow.com/questions/234567",
                "https://www.example.com/blog/post1",
                "https://www.example.com/blog/post2",
                "https://medium.com/article/abc",
                "https://dev.to/article/xyz",
                "https://www.linkedin.com/pulse/article"
            };

            var sampleTags = new[]
            {
                "javascript,nodejs",
                "python,django",
                ".net,csharp",
                "golang,backend",
                "rust,systems",
                "java,spring",
                "webdev,frontend",
                "devops,docker",
                "database,sql",
                "api,rest"
            };

            int totalLinksAdded = 0;

            for (int chatId = 1; chatId <= chatsCount; chatId++)
            {
                for (int i = 0; i < linksPerChat; i++)
                {
                    try
                    {
                        var urlIndex = (chatId * linksPerChat + i) % sampleUrls.Length;
                        var tagsIndex = (chatId + i) % sampleTags.Length;
                        var url = $"{sampleUrls[urlIndex]}?chat={chatId}&id={i}";
                        var tags = sampleTags[tagsIndex];

                        var linkExists = await linkRepository.ExistsAsync(chatId, url);
                        if (!linkExists)
                        {
                            await linkRepository.AddAsync(chatId, url, tags);
                            totalLinksAdded++;
                        }
                    }
                    catch (Exception ex) when (ex.Message.Contains("duplicate", StringComparison.OrdinalIgnoreCase))
                    {
                        // Пропускаем дубликаты
                    }
                }

                if (chatId % 100 == 0)
                {
                    var progress = (chatId * linksPerChat / (double)(chatsCount * linksPerChat)) * 100;
                    logger.LogInformation("Progress: {ChatId}/{ChatsCount} chats, {Progress:F1}%, {LinksAdded} links added",
                        chatId, chatsCount, progress, totalLinksAdded);
                }
            }

            sw.Stop();
            logger.LogInformation("Phase 2 completed in {ElapsedMs}ms. Total links added: {TotalLinks}",
                sw.ElapsedMilliseconds, totalLinksAdded);

            logger.LogInformation("Test data loading completed successfully!");
            logger.LogInformation("Total execution time: {TotalMs}ms", sw.ElapsedMilliseconds);
        }
    }
}
