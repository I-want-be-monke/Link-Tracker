namespace LinkTracker.Scrapper.Configuration
{
    /// <summary>
    /// Тип транспорта для отправки уведомлений
    /// </summary>
    public enum NotificationTransportType
    {
        /// <summary>
        /// HTTP REST API транспорт
        /// </summary>
        Http,

        /// <summary>
        /// gRPC транспорт
        /// </summary>
        Grpc,

        /// <summary>
        /// Асинхронный транспорт Apache Kafka
        /// </summary>
        Kafka
    }
}
