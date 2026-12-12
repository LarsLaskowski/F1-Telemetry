using Microsoft.Extensions.Logging;

namespace F1Server.Db.Entity.Repositories.Base;

/// <summary>
/// Source-generated, high performance logger extension methods used by <see cref="RepositoryBase{TQueryable, TEntity}"/>
/// </summary>
internal static partial class RepositoryBaseLog
{
    #region Methods

    /// <summary>
    /// Logs an exception thrown while adding an entity object
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that was thrown</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "Error adding entity object!")]
    public static partial void AddEntityFailed(this ILogger logger, Exception exception);

    /// <summary>
    /// Logs an exception thrown while updating a range of entities
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that was thrown</param>
    [LoggerMessage(EventId = 2, Level = LogLevel.Error, Message = "Error updating range of entities!")]
    public static partial void UpdateRangeFailed(this ILogger logger, Exception exception);

    /// <summary>
    /// Logs an exception thrown while inserting a batch of entities
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that was thrown</param>
    [LoggerMessage(EventId = 3, Level = LogLevel.Error, Message = "Error inserting batch of entities!")]
    public static partial void InsertBatchFailed(this ILogger logger, Exception exception);

    /// <summary>
    /// Logs an exception thrown while adding or refreshing an entity object
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that was thrown</param>
    [LoggerMessage(EventId = 4, Level = LogLevel.Error, Message = "Error adding or refreshing entity object!")]
    public static partial void AddOrRefreshEntityFailed(this ILogger logger, Exception exception);

    /// <summary>
    /// Logs an exception thrown while refreshing an entity object
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that was thrown</param>
    [LoggerMessage(EventId = 5, Level = LogLevel.Error, Message = "Error refreshing entity object!")]
    public static partial void RefreshEntityFailed(this ILogger logger, Exception exception);

    /// <summary>
    /// Logs an exception thrown while refreshing a range of entity objects
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that was thrown</param>
    [LoggerMessage(EventId = 6, Level = LogLevel.Error, Message = "Error refreshing range of entity objects!")]
    public static partial void RefreshRangeFailed(this ILogger logger, Exception exception);

    /// <summary>
    /// Logs an exception thrown while removing an entity object
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that was thrown</param>
    [LoggerMessage(EventId = 7, Level = LogLevel.Error, Message = "Error removing an entity object!")]
    public static partial void RemoveEntityFailed(this ILogger logger, Exception exception);

    /// <summary>
    /// Logs an exception thrown while removing a range of entity objects
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that was thrown</param>
    [LoggerMessage(EventId = 8, Level = LogLevel.Error, Message = "Error removing a range of entity objects!")]
    public static partial void RemoveRangeFailed(this ILogger logger, Exception exception);

    /// <summary>
    /// Logs an exception thrown while removing entity objects with a set-based delete
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that was thrown</param>
    [LoggerMessage(EventId = 9, Level = LogLevel.Error, Message = "Error removing entity objects with a set-based delete!")]
    public static partial void SetBasedDeleteFailed(this ILogger logger, Exception exception);

    /// <summary>
    /// Logs an exception thrown while executing a raw SQL statement
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that was thrown</param>
    /// <param name="sqlStatement">Raw SQL statement that failed</param>
    [LoggerMessage(EventId = 10, Level = LogLevel.Error, Message = "Error executing raw SQL - statement: {SqlStatement}!")]
    public static partial void RawSqlFailed(this ILogger logger, Exception exception, string sqlStatement);

    #endregion // Methods
}