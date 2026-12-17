namespace LinkTracker.Bot.Services.Kafka
{
    /// <summary>
    /// Типы ошибок при обработке сообщений из Kafka
    /// </summary>
    public enum MessageProcessingErrorType
    {
        /// <summary>
        /// Ошибка десериализации - сообщение не может быть распарсено
        /// </summary>
        DeserializationError,

        /// <summary>
        /// Ошибка валидации - сообщение не прошло валидацию данных
        /// </summary>
        ValidationError,

        /// <summary>
        /// Ошибка обработки - ошибка при выполнении бизнес-логики
        /// </summary>
        ProcessingError
    }

    /// <summary>
    /// Исключение при обработке сообщения Kafka
    /// </summary>
    public class MessageProcessingException : Exception
    {
        public MessageProcessingErrorType ErrorType { get; }
        public string? MessageContent { get; }

        public MessageProcessingException(
            MessageProcessingErrorType errorType,
            string message,
            string? messageContent = null,
            Exception? innerException = null)
            : base(message, innerException)
        {
            ErrorType = errorType;
            MessageContent = messageContent;
        }
    }
}
