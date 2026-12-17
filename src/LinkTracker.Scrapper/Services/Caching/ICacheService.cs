namespace LinkTracker.Scrapper.Services.Caching
{
    /// <summary>
    /// Интерфейс для работы с распределённым кэшем
    /// </summary>
    public interface ICacheService
    {
        /// <summary>
        /// Получить значение из кэша по ключу
        /// </summary>
        /// <typeparam name="T">Тип значения</typeparam>
        /// <param name="key">Ключ кэша</param>
        /// <param name="cancellationToken">Токен отмены</param>
        /// <returns>Значение из кэша или null если ключ не найден</returns>
        Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default);

        /// <summary>
        /// Сохранить значение в кэш с автоматическим истечением
        /// </summary>
        /// <typeparam name="T">Тип значения</typeparam>
        /// <param name="key">Ключ кэша</param>
        /// <param name="value">Значение для сохранения</param>
        /// <param name="ttl">Время жизни (TimeSpan). Если null, используется значение из конфигурации</param>
        /// <param name="cancellationToken">Токен отмены</param>
        Task SetAsync<T>(string key, T value, TimeSpan? ttl = null, CancellationToken cancellationToken = default);

        /// <summary>
        /// Удалить значение из кэша по ключу
        /// </summary>
        /// <param name="key">Ключ кэша</param>
        /// <param name="cancellationToken">Токен отмены</param>
        /// <returns>True если ключ был удалён, false если его не было</returns>
        Task<bool> DeleteAsync(string key, CancellationToken cancellationToken = default);

        /// <summary>
        /// Удалить все значения по префиксу ключа
        /// </summary>
        /// <param name="keyPrefix">Префикс ключей для удаления (например: "links:*")</param>
        /// <param name="cancellationToken">Токен отмены</param>
        /// <returns>Количество удалённых ключей</returns>
        Task<long> DeleteByPrefixAsync(string keyPrefix, CancellationToken cancellationToken = default);

        /// <summary>
        /// Проверить существование ключа в кэше
        /// </summary>
        /// <param name="key">Ключ кэша</param>
        /// <param name="cancellationToken">Токен отмены</param>
        /// <returns>True если ключ существует</returns>
        Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default);

        /// <summary>
        /// Получить статус кэша (доступность, информация о подключении)
        /// </summary>
        /// <param name="cancellationToken">Токен отмены</param>
        /// <returns>True если кэш доступен</returns>
        Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default);
    }
}
