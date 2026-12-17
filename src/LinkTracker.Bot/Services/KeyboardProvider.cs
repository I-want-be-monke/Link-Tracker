using Telegram.Bot.Types.ReplyMarkups;

namespace LinkTracker.Bot.Services
{
    public class KeyboardProvider : IKeyboardProvider
    {
        private const string Track = "/track";
        private const string List = "/list";
        private const string Untrack = "/untrack";
        private const string Help = "/help";
        private const string Cancel = "/cancel";

        public ReplyKeyboardMarkup GetMainKeyboard()
        {
            var keyboard = new[]
            {
                new[]
                {
                    new KeyboardButton(Track),
                    new KeyboardButton(List)
                },
                new[]
                {
                    new KeyboardButton(Untrack),
                    new KeyboardButton(Help)
                }
            };

            return new ReplyKeyboardMarkup(keyboard)
            {
                ResizeKeyboard = true,
                OneTimeKeyboard = false,
                IsPersistent = true
            };
        }


        public ReplyKeyboardMarkup GetCancelKeyboard()
        {
            var keyboard = new[]
            {
                new[]
                {
                    new KeyboardButton(Cancel)
                }
            };

            return new ReplyKeyboardMarkup(keyboard)
            {
                ResizeKeyboard = true,
                OneTimeKeyboard = true
            };
        }


        public ReplyKeyboardRemove GetRemoveKeyboard()
        {
            return new ReplyKeyboardRemove();
        }
    }
}
