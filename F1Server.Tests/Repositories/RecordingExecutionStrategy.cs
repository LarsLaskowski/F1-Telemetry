using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace F1Server.Tests.Repositories;

/// <summary>
/// Retrying execution strategy that runs every operation once and records whether an operation is running inside it
/// </summary>
public sealed class RecordingExecutionStrategy : IExecutionStrategy
{
    #region Fields

    /// <summary>
    /// Context the operations run on
    /// </summary>
    private readonly DbContext _dbContext;

    #endregion // Fields

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="RecordingExecutionStrategy"/> class
    /// </summary>
    /// <param name="dbContext">Context the operations run on</param>
    public RecordingExecutionStrategy(DbContext dbContext)
    {
        _dbContext = dbContext;
    }

    #endregion // Constructors

    #region Properties

    /// <summary>
    /// Is an operation running inside this strategy right now?
    /// </summary>
    public bool IsExecuting { get; private set; }

    /// <summary>
    /// Number of operations started through this strategy
    /// </summary>
    public int ExecutionCount { get; private set; }

    #endregion // Properties

    #region IExecutionStrategy

    /// <inheritdoc/>
    public bool RetriesOnFailure => true;

    /// <inheritdoc/>
    public TResult Execute<TState, TResult>(TState state, Func<DbContext, TState, TResult> operation, Func<DbContext, TState, ExecutionResult<TResult>>? verifySucceeded)
    {
        ExecutionCount++;
        IsExecuting = true;

        try
        {
            return operation(_dbContext, state);
        }
        finally
        {
            IsExecuting = false;
        }
    }

    /// <inheritdoc/>
    public async Task<TResult> ExecuteAsync<TState, TResult>(TState state,
                                                             Func<DbContext, TState, CancellationToken, Task<TResult>> operation,
                                                             Func<DbContext, TState, CancellationToken, Task<ExecutionResult<TResult>>>? verifySucceeded,
                                                             CancellationToken cancellationToken = default)
    {
        ExecutionCount++;
        IsExecuting = true;

        try
        {
            return await operation(_dbContext, state, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            IsExecuting = false;
        }
    }

    #endregion // IExecutionStrategy
}