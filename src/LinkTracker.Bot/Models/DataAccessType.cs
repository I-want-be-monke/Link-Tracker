namespace LinkTracker.Bot.Models;

/// <summary>
/// Тип доступа к данным: SQL с прямыми запросами или ORM через Entity Framework.
/// </summary>
public enum DataAccessType
{
    /// <summary>
    /// Доступ через Entity Framework Core ORM.
    /// </summary>
    ORM = 0,

    /// <summary>
    /// Доступ через прямые SQL запросы.
    /// </summary>
    SQL = 1
}
