using F1Server.Db.Entity.Queryable;
using F1Server.Db.Entity.Repositories.Base;
using F1Server.Db.Entity.Tables;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace F1Server.Db.Entity.Repositories;

/// <summary>
/// Repository for accessing <see cref="Tables.CarTelemetryEntity"/>
/// </summary>
public class CarTelemetryRepository : RepositoryBase<CarTelemetryQueryable, CarTelemetryEntity>
{
    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="dbContext">DbContext</param>
    public CarTelemetryRepository(F1ServerDbContext dbContext)
        : base(dbContext)
    {
    }

    #endregion // Constructors

    #region Static methods

    /// <summary>
    /// Creates the relational statement that removes all car telemetry rows belonging to laps of a session
    /// </summary>
    /// <param name="sqlGenerationHelper">SQL generation helper of the provider, delimits the identifiers</param>
    /// <param name="invalidLapTimesOnly">Restrict the delete to laps with an invalid lap time?</param>
    /// <returns>SQL statement with the session id as parameter <c>@p0</c></returns>
    internal static string CreateRemoveBySessionIdStatement(ISqlGenerationHelper sqlGenerationHelper, bool invalidLapTimesOnly)
    {
        var telemetries = sqlGenerationHelper.DelimitIdentifier("CarTelemetries");
        var lapNumberId = sqlGenerationHelper.DelimitIdentifier("LapNumberId");
        var laps = sqlGenerationHelper.DelimitIdentifier("Laps");
        var id = sqlGenerationHelper.DelimitIdentifier("Id");
        var sessionIdColumn = sqlGenerationHelper.DelimitIdentifier("SessionId");
        var statement = $"DELETE FROM {telemetries} WHERE {lapNumberId} IN (SELECT {id} FROM {laps} WHERE {sessionIdColumn} = @p0";

        if (invalidLapTimesOnly)
        {
            statement += $" AND {sqlGenerationHelper.DelimitIdentifier("IsInvalidLapTime")} = 1";
        }

        return statement + ")";
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Removes all car telemetry rows belonging to laps of a session with a single set-based statement
    /// </summary>
    /// <param name="sessionId">Database id of the session</param>
    /// <param name="invalidLapTimesOnly">Restrict the delete to laps with an invalid lap time?</param>
    /// <returns>Status</returns>
    public bool RemoveBySessionId(long sessionId, bool invalidLapTimesOnly = false)
    {
        if (GetDbContext().Database.IsRelational())
        {
            var sqlStatement = CreateRemoveBySessionIdStatement(GetDbContext().GetService<ISqlGenerationHelper>(), invalidLapTimesOnly);

            return ExecuteRawSql(sqlStatement, sessionId);
        }

        // Non-relational providers (e.g. InMemory) do not support raw SQL, so delete through the guarded set-based helper
        var removedCount = invalidLapTimesOnly
                               ? RemoveWhere(t => t.Lap.SessionId == sessionId && t.Lap.DbIsInvalidLapTime == 1)
                               : RemoveWhere(t => t.Lap.SessionId == sessionId);

        return removedCount >= 0;
    }

    #endregion // Methods
}