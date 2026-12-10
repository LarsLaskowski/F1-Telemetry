using F1Server.Db.Entity;
using F1Server.Db.Entity.Repositories;
using F1Server.Db.Entity.Tables;

using Microsoft.EntityFrameworkCore;

namespace F1Server.Tests.Repositories;

/// <summary>
/// Class to test the repository factory
/// </summary>
[TestClass]
public class RepositoryFactoryTests
{
    #region Properties

    /// <summary>
    /// Gets or sets the test context that provides the cancellation token for the running test
    /// </summary>
    public TestContext TestContext { get; set; }

    #endregion // Properties

    #region Methods

    /// <summary>
    /// Verifies that a failed operation sets the last error and that the error does not leak
    /// into the next factory instance leased from the context pool
    /// </summary>
    [TestMethod]
    public void RepositoryFactoryLastErrorDoesNotLeakBetweenLeases()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            var entity = new NationalityEntity
                         {
                             NationalityGameId = 9101,
                             Name = "LastErrorLeaseTest"
                         };

            var isAdded = repository.Add(entity);

            Assert.IsTrue(isAdded, "Adding the test entity should succeed!");

            var duplicate = new NationalityEntity
                            {
                                Id = entity.Id,
                                NationalityGameId = 9102,
                                Name = "LastErrorLeaseTestDuplicate"
                            };

            var isAddedTwice = repository.Add(duplicate);

            Assert.IsFalse(isAddedTwice, "Adding an entity with an already tracked key should fail!");
            Assert.IsFalse(string.IsNullOrEmpty(dbFactory.LastError), "A failed add should set the last error!");
        }

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            Assert.AreEqual(string.Empty, dbFactory.LastError, "A freshly leased context must not carry over the last error!");
        }
    }

    /// <summary>
    /// Verifies that two factories existing at the same time use independent contexts and
    /// do not share their last error state
    /// </summary>
    [TestMethod]
    public void RepositoryFactoryParallelFactoriesUseIndependentContexts()
    {
        using (var dbFactoryWithError = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactoryWithError.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            var entity = new NationalityEntity
                         {
                             NationalityGameId = 9103,
                             Name = "ParallelFactoriesTest"
                         };

            var isAdded = repository.Add(entity);

            Assert.IsTrue(isAdded, "Adding the test entity should succeed!");

            var duplicate = new NationalityEntity
                            {
                                Id = entity.Id,
                                NationalityGameId = 9104,
                                Name = "ParallelFactoriesTestDuplicate"
                            };

            var isAddedTwice = repository.Add(duplicate);

            Assert.IsFalse(isAddedTwice, "Adding an entity with an already tracked key should fail!");

            using (var dbFactoryClean = RepositoryFactory.CreateInstance())
            {
                Assert.AreEqual(string.Empty, dbFactoryClean.LastError, "A factory created in parallel must not see the error of another factory!");
            }

            Assert.IsFalse(string.IsNullOrEmpty(dbFactoryWithError.LastError), "The failing factory should keep its own last error!");
        }
    }

    /// <summary>
    /// Verifies that an operation run in a transaction of the factory runs, its result is returned and its changes are
    /// stored
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC5")]
    public async Task RepositoryFactoryExecuteInTransactionAsyncRunsOperation()
    {
        const string nationalityName = "ExecuteInTransactionTest";

        bool result;

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            var entity = new NationalityEntity
                         {
                             NationalityGameId = 9105,
                             Name = nationalityName
                         };

            result = await dbFactory.ExecuteInTransactionAsync(() => repository.AddAsync(entity)).ConfigureAwait(false);
        }

        Assert.IsTrue(result, "A successful operation should be reported as successful!");

        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var query = dbFactory.GetRepository<NationalityRepository>()?.GetQuery();

            Assert.IsNotNull(query, "Nationality query should be resolvable!");

            var isStored = await query.AnyAsync(n => n.Name == nationalityName, TestContext.CancellationToken).ConfigureAwait(false);

            Assert.IsTrue(isStored, "The change of the operation should be stored!");
        }
    }

    /// <summary>
    /// Verifies that a factory without a context (after its disposal) reports failure and does not run the operation
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC5")]
    public async Task RepositoryFactoryExecuteInTransactionAsyncWithoutContextReturnsFalse()
    {
        var isOperationRun = false;

        var dbFactory = RepositoryFactory.CreateInstance();

        dbFactory.Dispose();

        var result = await dbFactory.ExecuteInTransactionAsync(() =>
                                                               {
                                                                   isOperationRun = true;

                                                                   return Task.FromResult(true);
                                                               })
                                    .ConfigureAwait(false);

        Assert.IsFalse(result, "A factory without a context should report failure!");
        Assert.IsFalse(isOperationRun, "A factory without a context must not run the operation!");
    }

    #endregion // Methods
}