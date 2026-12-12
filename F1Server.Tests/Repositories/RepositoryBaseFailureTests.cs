using F1Server.Db.Entity;
using F1Server.Db.Entity.Repositories;
using F1Server.Db.Entity.Tables;

using Microsoft.EntityFrameworkCore;

namespace F1Server.Tests.Repositories;

/// <summary>
/// Class to test the failure paths of the repository base class: every write and read method reports a caught
/// exception through its return value and <c>LastError</c> instead of throwing
/// </summary>
[TestClass]
public class RepositoryBaseFailureTests
{
    #region Constants

    /// <summary>
    /// Message of the exception thrown by the failing actions
    /// </summary>
    private const string FailingActionMessage = "Failing test action!";

    #endregion // Constants

    #region Properties

    /// <summary>
    /// Gets or sets the test context that provides the cancellation token for the running test
    /// </summary>
    public TestContext TestContext { get; set; }

    #endregion // Properties

    #region Static methods

    /// <summary>
    /// Adds a nationality entity, so a predicate evaluated on every row has at least one row to fail on
    /// </summary>
    /// <param name="repository">Repository</param>
    /// <param name="nationalityGameId">Game id of the nationality</param>
    /// <param name="name">Name of the nationality</param>
    private static void AddTestEntity(NationalityRepository repository, ushort nationalityGameId, string name)
    {
        var isAdded = repository.Add(new NationalityEntity
                                     {
                                         NationalityGameId = nationalityGameId,
                                         Name = name
                                     });

        Assert.IsTrue(isAdded, "Adding the test entity should succeed!");
    }

    /// <summary>
    /// Creates two entities sharing the same key, so tracking the second one fails
    /// </summary>
    /// <param name="name">Name of the entities</param>
    /// <returns>Entities with a duplicate key</returns>
    private static NationalityEntity[] CreateDuplicateKeyEntities(string name)
    {
        return [
                   new NationalityEntity
                   {
                       Id = 990001,
                       NationalityGameId = 9101,
                       Name = name
                   },
                   new NationalityEntity
                   {
                       Id = 990001,
                       NationalityGameId = 9102,
                       Name = name
                   }
               ];
    }

    /// <summary>
    /// Creates an entity whose key is not stored, so updating it fails on saving
    /// </summary>
    /// <param name="name">Name of the entity</param>
    /// <returns>Entity unknown to the database</returns>
    private static NationalityEntity[] CreateUnknownEntities(string name)
    {
        return [
                   new NationalityEntity
                   {
                       Id = 990002,
                       NationalityGameId = 9103,
                       Name = name
                   }
               ];
    }

    /// <summary>
    /// Throws the exception of a failing action
    /// </summary>
    /// <param name="entity">Entity</param>
    private static void FailingAction(NationalityEntity entity)
    {
        throw new InvalidOperationException($"{FailingActionMessage} {entity.Name}");
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Verifies that AddRange reports entities with a duplicate key as false with the last error instead of throwing
    /// </summary>
    [TestMethod]
    public void RepositoryBaseAddRangeWithDuplicateKeyReturnsFalse()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            var isAdded = repository.AddRange(CreateDuplicateKeyEntities("AddRangeFailingTest"));

            Assert.IsFalse(isAdded, "AddRange should report a duplicate key as false instead of throwing!");
            Assert.Contains(nameof(InvalidOperationException), repository.LastError ?? string.Empty, "A duplicate key should be reported through the last error!");
        }
    }

    /// <summary>
    /// Verifies that InsertBatchAsync reports entities with a duplicate key as false with the last error instead of
    /// throwing
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task RepositoryBaseInsertBatchAsyncWithDuplicateKeyReturnsFalse()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            var isInserted = await repository.InsertBatchAsync(CreateDuplicateKeyEntities("InsertBatchFailingTest"))
                                             .ConfigureAwait(false);

            Assert.IsFalse(isInserted, "InsertBatchAsync should report a duplicate key as false instead of throwing!");
            Assert.Contains(nameof(InvalidOperationException), repository.LastError ?? string.Empty, "A duplicate key should be reported through the last error!");
        }
    }

    /// <summary>
    /// Verifies that AddOrRefresh reports a failing refresh action as false with the last error instead of throwing
    /// </summary>
    [TestMethod]
    public void RepositoryBaseAddOrRefreshWithFailingActionReturnsFalse()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            var isRefreshed = repository.AddOrRefresh(n => n.NationalityGameId == 9104, FailingAction);

            Assert.IsFalse(isRefreshed, "AddOrRefresh should report a failing action as false instead of throwing!");
            Assert.Contains(FailingActionMessage, repository.LastError ?? string.Empty, "A failing action should be reported through the last error!");
        }
    }

    /// <summary>
    /// Verifies that UpdateRange reports an entity unknown to the database as false with the last error instead of
    /// throwing
    /// </summary>
    [TestMethod]
    public void RepositoryBaseUpdateRangeWithUnknownEntityReturnsFalse()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            var isUpdated = repository.UpdateRange(CreateUnknownEntities("UpdateRangeFailingTest"));

            Assert.IsFalse(isUpdated, "UpdateRange should report an unknown entity as false instead of throwing!");
            Assert.Contains(nameof(DbUpdateConcurrencyException), repository.LastError ?? string.Empty, "An unknown entity should be reported through the last error!");
        }
    }

    /// <summary>
    /// Verifies that UpdateRangeAsync reports an entity unknown to the database as false with the last error instead
    /// of throwing
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task RepositoryBaseUpdateRangeAsyncWithUnknownEntityReturnsFalse()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            var isUpdated = await repository.UpdateRangeAsync(CreateUnknownEntities("UpdateRangeAsyncFailingTest"))
                                            .ConfigureAwait(false);

            Assert.IsFalse(isUpdated, "UpdateRangeAsync should report an unknown entity as false instead of throwing!");
            Assert.Contains(nameof(DbUpdateConcurrencyException), repository.LastError ?? string.Empty, "An unknown entity should be reported through the last error!");
        }
    }

    /// <summary>
    /// Verifies that Refresh reports a failing refresh action as false with the last error instead of throwing
    /// </summary>
    [TestMethod]
    public void RepositoryBaseRefreshWithFailingActionReturnsFalse()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            AddTestEntity(repository, 9105, "RefreshFailingTest");

            var isRefreshed = repository.Refresh(n => n.NationalityGameId == 9105, FailingAction);

            Assert.IsFalse(isRefreshed, "Refresh should report a failing action as false instead of throwing!");
            Assert.Contains(FailingActionMessage, repository.LastError ?? string.Empty, "A failing action should be reported through the last error!");
        }
    }

    /// <summary>
    /// Verifies that RefreshRange reports a failing query as false with the last error instead of throwing
    /// </summary>
    [TestMethod]
    public void RepositoryBaseRefreshRangeWithFailingQueryReturnsFalse()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            AddTestEntity(repository, 9106, "RefreshRangeFailingTest");

            // The in-memory provider evaluates the predicate on every row, so the division by zero fails the query
            var divisor = 0;

            var isRefreshed = repository.RefreshRange(n => n.NationalityGameId / divisor == 1, n => n.Name += "-Updated");

            Assert.IsFalse(isRefreshed, "RefreshRange should report a failing query as false instead of throwing!");
            Assert.Contains(nameof(DivideByZeroException), repository.LastError ?? string.Empty, "A failing query should be reported through the last error!");
        }
    }

    /// <summary>
    /// Verifies that RefreshRangeAsync reports a failing query as false with the last error instead of throwing
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task RepositoryBaseRefreshRangeAsyncWithFailingQueryReturnsFalse()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            AddTestEntity(repository, 9107, "RefreshRangeAsyncFailingTest");

            // The in-memory provider evaluates the predicate on every row, so the division by zero fails the query
            var divisor = 0;

            var isRefreshed = await repository.RefreshRangeAsync(n => n.NationalityGameId / divisor == 1, _ => Task.CompletedTask)
                                              .ConfigureAwait(false);

            Assert.IsFalse(isRefreshed, "RefreshRangeAsync should report a failing query as false instead of throwing!");
            Assert.Contains(nameof(DivideByZeroException), repository.LastError ?? string.Empty, "A failing query should be reported through the last error!");
        }
    }

    /// <summary>
    /// Verifies that Remove reports a failing query as false with the last error instead of throwing
    /// </summary>
    [TestMethod]
    public void RepositoryBaseRemoveWithFailingQueryReturnsFalse()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            AddTestEntity(repository, 9108, "RemoveFailingTest");

            // The in-memory provider evaluates the predicate on every row, so the division by zero fails the query
            var divisor = 0;

            var isRemoved = repository.Remove(n => n.NationalityGameId / divisor == 1);

            Assert.IsFalse(isRemoved, "Remove should report a failing query as false instead of throwing!");
            Assert.Contains(nameof(DivideByZeroException), repository.LastError ?? string.Empty, "A failing query should be reported through the last error!");
        }
    }

    /// <summary>
    /// Verifies that RemoveRange reports a failing query as false with the last error instead of throwing
    /// </summary>
    [TestMethod]
    public void RepositoryBaseRemoveRangeWithFailingQueryReturnsFalse()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            AddTestEntity(repository, 9109, "RemoveRangeFailingTest");

            // The in-memory provider evaluates the predicate on every row, so the division by zero fails the query
            var divisor = 0;

            var isRemoved = repository.RemoveRange(n => n.NationalityGameId / divisor == 1);

            Assert.IsFalse(isRemoved, "RemoveRange should report a failing query as false instead of throwing!");
            Assert.Contains(nameof(DivideByZeroException), repository.LastError ?? string.Empty, "A failing query should be reported through the last error!");
        }
    }

    /// <summary>
    /// Verifies that RemoveRangeAsync reports a failing query as false with the last error instead of throwing
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task RepositoryBaseRemoveRangeAsyncWithFailingQueryReturnsFalse()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            AddTestEntity(repository, 9110, "RemoveRangeAsyncFailingTest");

            // The in-memory provider evaluates the predicate on every row, so the division by zero fails the query
            var divisor = 0;

            var isRemoved = await repository.RemoveRangeAsync(n => n.NationalityGameId / divisor == 1)
                                            .ConfigureAwait(false);

            Assert.IsFalse(isRemoved, "RemoveRangeAsync should report a failing query as false instead of throwing!");
            Assert.Contains(nameof(DivideByZeroException), repository.LastError ?? string.Empty, "A failing query should be reported through the last error!");
        }
    }

    /// <summary>
    /// Verifies that RemoveWhere reports a failing query as -1 with the last error instead of throwing
    /// </summary>
    [TestMethod]
    public void RepositoryBaseRemoveWhereWithFailingQueryReturnsMinusOne()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            AddTestEntity(repository, 9111, "RemoveWhereFailingTest");

            // The in-memory provider evaluates the predicate on every row, so the division by zero fails the query
            var divisor = 0;

            var removedCount = repository.RemoveWhere(n => n.NationalityGameId / divisor == 1);

            Assert.AreEqual(-1, removedCount, "RemoveWhere should report a failing query as -1 instead of throwing!");
            Assert.Contains(nameof(DivideByZeroException), repository.LastError ?? string.Empty, "A failing query should be reported through the last error!");
        }
    }

    /// <summary>
    /// Verifies that ExecuteRawSql reports a provider without SQL support as false with the last error instead of
    /// throwing
    /// </summary>
    [TestMethod]
    public void RepositoryBaseExecuteRawSqlOnNonRelationalProviderReturnsFalse()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            var isExecuted = repository.ExecuteRawSql("DELETE FROM Nationality WHERE NationalityGameId = @p0", 9112);

            Assert.IsFalse(isExecuted, "ExecuteRawSql should report a failing statement as false instead of throwing!");
            Assert.Contains(nameof(InvalidOperationException), repository.LastError ?? string.Empty, "A failing statement should be reported through the last error!");
        }
    }

    #endregion // Methods
}