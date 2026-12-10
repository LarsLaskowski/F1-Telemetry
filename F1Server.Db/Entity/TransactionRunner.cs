using Microsoft.EntityFrameworkCore;

namespace F1Server.Db.Entity;

/// <summary>
/// Runs an operation in a transaction inside the execution strategy of a context
/// </summary>
public static class TransactionRunner
{
    #region Static methods

    /// <summary>
    /// Runs the operation in one transaction inside the execution strategy of the context
    /// </summary>
    /// <param name="dbContext">Context the transaction belongs to</param>
    /// <param name="operation">Operation returning whether it succeeded; the transaction is committed only then</param>
    /// <returns><c>true</c> when the operation succeeded and the transaction was committed</returns>
    public static async Task<bool> ExecuteAsync(DbContext dbContext, Func<Task<bool>> operation)
    {
        var strategy = dbContext.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
                                           {
                                               // A retry starts from a clean state, tracked entities of a failed attempt must not stay
                                               dbContext.ChangeTracker.Clear();

                                               using (var transaction = await dbContext.Database.BeginTransactionAsync().ConfigureAwait(false))
                                               {
                                                   var isSucceeded = await operation().ConfigureAwait(false);

                                                   if (isSucceeded)
                                                   {
                                                       await transaction.CommitAsync().ConfigureAwait(false);
                                                   }

                                                   return isSucceeded;
                                               }
                                           })
                             .ConfigureAwait(false);
    }

    #endregion // Static methods
}