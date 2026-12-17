namespace LinkTracker.Bot.Services
{
    public class HelpTextProvider : IHelpTextProvider
    {
        public string GetHelpText()
        {
            return @"📚 Справка по командам бота:

/start - Начать работу с ботом
/track - Добавить новую ссылку для отслеживания
/list - Показать все отслеживаемые ссылки
/untrack - Прекратить отслеживание ссылки
/help - Показать эту справку
/cancel - Отменить текущую операцию";
        }
    }
}
