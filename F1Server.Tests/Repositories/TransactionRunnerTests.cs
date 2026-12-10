using F1Server.Db.Entity;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;

namespace F1Server.Tests.Repositories;

/// <summary>
/// Contains unit tests verifying that the <see cref="TransactionRunner"/> runs an operation inside the execution
/// strategy of the context and returns the result of the operation
/// </summary>
[TestClass]
public class TransactionRunnerTests
{
    #region Constants

    /// <summary>
    /// Name of the in-memory database of the tests in this class, apart from the database of the other tests
    /// </summary>
    private const string DatabaseName = "F1TelemetryTransactionRunnerTest";

    #endregion // Constants

    #region Static methods

    /// <summary>
    /// Creates an in-memory context that ignores transactions, as the context of the other tests does
    /// </summary>
    /// <returns>Options builder of the context</returns>
    private static DbContextOptionsBuilder<F1ServerDbContext> CreateInMemoryOptions()
    {
        var optionsBuilder = new DbContextOptionsBuilder<F1ServerDbContext>();

        optionsBuilder.UseInMemoryDatabase(DatabaseName)
                      .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning));

        return optionsBuilder;
    }

    /// <summary>
    /// Creates an in-memory context whose execution strategy is a <see cref="RecordingExecutionStrategy"/>
    /// </summary>
    /// <returns>Context</returns>
    private static F1ServerDbContext CreateRecordingContext()
    {
        var optionsBuilder = CreateInMemoryOptions();

        optionsBuilder.ReplaceService<IExecutionStrategyFactory, RecordingExecutionStrategyFactory>();

        return new F1ServerDbContext(optionsBuilder.Options);
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Verifies that the operation runs once, inside the execution strategy of the context
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC5")]
    public async Task TransactionRunnerExecuteAsyncRunsOperationInsideExecutionStrategy()
    {
        using (var dbContext = CreateRecordingContext())
        {
            var strategy = dbContext.Database.CreateExecutionStrategy() as RecordingExecutionStrategy;

            Assert.IsNotNull(strategy, "The context should run its operations in the recording execution strategy!");

            var operationCount = 0;
            var isOperationInsideStrategy = false;

            var result = await TransactionRunner.ExecuteAsync(dbContext,
                                                              () =>
                                                              {
                                                                  operationCount++;
                                                                  isOperationInsideStrategy = strategy.IsExecuting;

                                                                  return Task.FromResult(true);
                                                              })
                                                .ConfigureAwait(false);

            Assert.IsTrue(result, "A successful operation should be reported as successful!");
            Assert.AreEqual(1, operationCount, "The operation should run once!");
            Assert.IsTrue(isOperationInsideStrategy, "The operation must run inside the execution strategy of the context!");
            Assert.AreEqual(1, strategy.ExecutionCount, "The operation should be passed to the execution strategy once!");
        }
    }

    /// <summary>
    /// Verifies that the result of the operation is returned on the in-memory provider
    /// </summary>
    /// <param name="operationResult">Result of the operation</param>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC5")]
    [DataRow(true)]
    [DataRow(false)]
    public async Task TransactionRunnerExecuteAsyncReturnsOperationResult(bool operationResult)
    {
        using (var dbContext = new F1ServerDbContext(CreateInMemoryOptions().Options))
        {
            var result = await TransactionRunner.ExecuteAsync(dbContext, () => Task.FromResult(operationResult)).ConfigureAwait(false);

            Assert.AreEqual(operationResult, result, "The result of the operation should be returned!");
        }
    }

    #endregion // Methods
}