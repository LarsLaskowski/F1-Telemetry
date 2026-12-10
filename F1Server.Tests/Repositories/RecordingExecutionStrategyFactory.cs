using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace F1Server.Tests.Repositories;

/// <summary>
/// Execution strategy factory of a context that hands out one <see cref="RecordingExecutionStrategy"/> per context,
/// so a test reads the strategy the context runs its operations in
/// </summary>
public sealed class RecordingExecutionStrategyFactory : IExecutionStrategyFactory
{
    #region Fields

    /// <summary>
    /// Strategy handed out for the context
    /// </summary>
    private readonly RecordingExecutionStrategy _strategy;

    #endregion // Fields

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="RecordingExecutionStrategyFactory"/> class
    /// </summary>
    /// <param name="currentContext">Context the strategy belongs to</param>
    public RecordingExecutionStrategyFactory(ICurrentDbContext currentContext)
    {
        _strategy = new RecordingExecutionStrategy(currentContext.Context);
    }

    #endregion // Constructors

    #region IExecutionStrategyFactory

    /// <inheritdoc/>
    public IExecutionStrategy Create()
    {
        return _strategy;
    }

    #endregion // IExecutionStrategyFactory
}