using Telegram.Bot.Types.ReplyMarkups;

namespace LinkTracker.Bot.Services
{
    public interface IKeyboardProvider
    {
        ReplyKeyboardMarkup GetMainKeyboard();
        ReplyKeyboardMarkup GetCancelKeyboard();
        ReplyKeyboardRemove GetRemoveKeyboard();
    }
}
