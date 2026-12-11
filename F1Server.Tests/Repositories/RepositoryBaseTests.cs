using F1Server.Db.Entity;
using F1Server.Db.Entity.Repositories;
using F1Server.Db.Entity.Tables;

using Microsoft.EntityFrameworkCore;

namespace F1Server.Tests.Repositories;

/// <summary>
/// Class to test the repository base class
/// </summary>
[TestClass]
public class RepositoryBaseTests
{
    #region Properties

    /// <summary>
    /// Gets or sets the test context that provides the cancellation token for the running test
    /// </summary>
    public TestContext TestContext { get; set; }

    #endregion // Properties

    #region Methods

    /// <summary>
    /// Verifies that UpdateRange returns true after a successful save
    /// </summary>
    [TestMethod]
    public void RepositoryBaseUpdateRangeReturnsTrue()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            var entities = new[]
                           {
                               new NationalityEntity
                               {
                                   NationalityGameId = 9001,
                                   Name = "UpdateRangeTestA"
                               },
                               new NationalityEntity
                               {
                                   NationalityGameId = 9002,
                                   Name = "UpdateRangeTestB"
                               }
                           };

            var isAdded = repository.AddRange(entities);

            Assert.IsTrue(isAdded, "Adding the test entities should succeed!");

            foreach (var entity in entities)
            {
                entity.Name += "-Updated";
            }

            var isUpdated = repository.UpdateRange(entities);

            Assert.IsTrue(isUpdated, "UpdateRange should return true after a successful SaveChanges!");

            var query = repository.GetQuery();

            Assert.IsNotNull(query, "Query should be resolvable!");

            var updatedNames = query.Where(n => n.NationalityGameId == 9001 || n.NationalityGameId == 9002)
                                    .Select(n => n.Name)
                                    .ToList();

            Assert.Contains("UpdateRangeTestA-Updated", updatedNames, "Updated name for entity A should be persisted!");
            Assert.Contains("UpdateRangeTestB-Updated", updatedNames, "Updated name for entity B should be persisted!");
        }
    }

    /// <summary>
    /// Verifies that UpdateRangeAsync returns true after a successful save
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task RepositoryBaseUpdateRangeAsyncReturnsTrue()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            var entities = new[]
                           {
                               new NationalityEntity
                               {
                                   NationalityGameId = 9003,
                                   Name = "UpdateRangeAsyncTestA"
                               },
                               new NationalityEntity
                               {
                                   NationalityGameId = 9004,
                                   Name = "UpdateRangeAsyncTestB"
                               }
                           };

            var isAdded = repository.AddRange(entities);

            Assert.IsTrue(isAdded, "Adding the test entities should succeed!");

            foreach (var entity in entities)
            {
                entity.Name += "-Updated";
            }

            var isUpdated = await repository.UpdateRangeAsync(entities).ConfigureAwait(false);

            Assert.IsTrue(isUpdated, "UpdateRangeAsync should return true after a successful SaveChangesAsync!");

            var query = repository.GetQuery();

            Assert.IsNotNull(query, "Query should be resolvable!");

            var updatedNames = await query.Where(n => n.NationalityGameId == 9003 || n.NationalityGameId == 9004)
                                          .Select(n => n.Name)
                                          .ToListAsync(TestContext.CancellationToken)
                                          .ConfigureAwait(false);

            Assert.Contains("UpdateRangeAsyncTestA-Updated", updatedNames, "Updated name for entity A should be persisted!");
            Assert.Contains("UpdateRangeAsyncTestB-Updated", updatedNames, "Updated name for entity B should be persisted!");
        }
    }

    /// <summary>
    /// Verifies that InsertBatchAsync persists all entities of the batch
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task RepositoryBaseInsertBatchAsyncPersistsAllEntities()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            var entities = new[]
                           {
                               new NationalityEntity
                               {
                                   NationalityGameId = 9005,
                                   Name = "InsertBatchAsyncTestA"
                               },
                               new NationalityEntity
                               {
                                   NationalityGameId = 9006,
                                   Name = "InsertBatchAsyncTestB"
                               }
                           };

            var isInserted = await repository.InsertBatchAsync(entities).ConfigureAwait(false);

            Assert.IsTrue(isInserted, "InsertBatchAsync should return true after a successful SaveChangesAsync!");

            var query = repository.GetQuery();

            Assert.IsNotNull(query, "Query should be resolvable!");

            var insertedNames = await query.Where(n => n.NationalityGameId == 9005 || n.NationalityGameId == 9006)
                                           .Select(n => n.Name)
                                           .ToListAsync(TestContext.CancellationToken)
                                           .ConfigureAwait(false);

            Assert.Contains("InsertBatchAsyncTestA", insertedNames, "Inserted name for entity A should be persisted!");
            Assert.Contains("InsertBatchAsyncTestB", insertedNames, "Inserted name for entity B should be persisted!");
        }
    }

    /// <summary>
    /// Verifies that RemoveWhere removes all matching entities and returns the removed count
    /// </summary>
    [TestMethod]
    public void RepositoryBaseRemoveWhereRemovesMatchingEntities()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            var entities = new[]
                           {
                               new NationalityEntity
                               {
                                   NationalityGameId = 9007,
                                   Name = "RemoveWhereTestA"
                               },
                               new NationalityEntity
                               {
                                   NationalityGameId = 9008,
                                   Name = "RemoveWhereTestB"
                               }
                           };

            var isAdded = repository.AddRange(entities);

            Assert.IsTrue(isAdded, "Adding the test entities should succeed!");

            var removedCount = repository.RemoveWhere(n => n.NationalityGameId == 9007);

            Assert.AreEqual(1, removedCount, "RemoveWhere should remove exactly the matching entity!");

            var query = repository.GetQuery();

            Assert.IsNotNull(query, "Query should be resolvable!");

            var remainingNames = query.Where(n => n.NationalityGameId == 9007 || n.NationalityGameId == 9008)
                                      .Select(n => n.Name)
                                      .ToList();

            Assert.DoesNotContain("RemoveWhereTestA", remainingNames, "The matching entity should be removed!");
            Assert.Contains("RemoveWhereTestB", remainingNames, "The non-matching entity should still be present!");
        }
    }

    /// <summary>
    /// Verifies that RemoveWhereAsync removes all matching entities, returns the removed count and leaves non-matching
    /// entities untouched
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC6")]
    public async Task RepositoryBaseRemoveWhereAsyncRemovesMatchingEntities()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            var entities = new[]
                           {
                               new NationalityEntity
                               {
                                   NationalityGameId = 9018,
                                   Name = "RemoveWhereAsyncTestA"
                               },
                               new NationalityEntity
                               {
                                   NationalityGameId = 9019,
                                   Name = "RemoveWhereAsyncTestB"
                               }
                           };

            var isAdded = repository.AddRange(entities);

            Assert.IsTrue(isAdded, "Adding the test entities should succeed!");

            var removedCount = await repository.RemoveWhereAsync(n => n.NationalityGameId == 9018)
                                               .ConfigureAwait(false);

            Assert.AreEqual(1, removedCount, "RemoveWhereAsync should remove exactly the matching entity!");

            var query = repository.GetQuery();

            Assert.IsNotNull(query, "Query should be resolvable!");

            var remainingNames = await query.Where(n => n.NationalityGameId == 9018 || n.NationalityGameId == 9019)
                                            .Select(n => n.Name)
                                            .ToListAsync(TestContext.CancellationToken)
                                            .ConfigureAwait(false);

            Assert.DoesNotContain("RemoveWhereAsyncTestA", remainingNames, "The matching entity should be removed!");
            Assert.Contains("RemoveWhereAsyncTestB", remainingNames, "The non-matching entity should still be present!");
        }
    }

    /// <summary>
    /// Verifies that a failing set-based delete is reported by RemoveWhereAsync as -1 with the last error instead of
    /// throwing, and keeps the entity
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    [TestCategory("AC6")]
    public async Task RepositoryBaseRemoveWhereAsyncFailingQueryReturnsMinusOne()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            var isAdded = await repository.AddAsync(new NationalityEntity
                                                    {
                                                        NationalityGameId = 9020,
                                                        Name = "RemoveWhereAsyncFailingTest"
                                                    })
                                          .ConfigureAwait(false);

            Assert.IsTrue(isAdded, "Adding the test entity should succeed!");

            // The in-memory provider evaluates the predicate on every row, so the division by zero fails the query
            var divisor = 0;

            var removedCount = await repository.RemoveWhereAsync(n => n.NationalityGameId / divisor == 1)
                                               .ConfigureAwait(false);

            Assert.AreEqual(-1, removedCount, "RemoveWhereAsync should report a failing delete as -1 instead of throwing!");
            Assert.Contains(nameof(DivideByZeroException), repository.LastError ?? string.Empty, "A failing delete should be reported through the last error!");

            var query = repository.GetQuery();

            Assert.IsNotNull(query, "Query should be resolvable!");

            var isPresent = await query.AnyAsync(n => n.NationalityGameId == 9020, TestContext.CancellationToken).ConfigureAwait(false);

            Assert.IsTrue(isPresent, "A failed delete must keep the entity!");
        }
    }

    /// <summary>
    /// Verifies that RemoveRange removes all matching entities and leaves non-matching entities untouched
    /// </summary>
    [TestMethod]
    public void RepositoryBaseRemoveRangeRemovesMatchingEntities()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            var entities = new[]
                           {
                               new NationalityEntity
                               {
                                   NationalityGameId = 9009,
                                   Name = "RemoveRangeTestA"
                               },
                               new NationalityEntity
                               {
                                   NationalityGameId = 9010,
                                   Name = "RemoveRangeTestB"
                               }
                           };

            var isAdded = repository.AddRange(entities);

            Assert.IsTrue(isAdded, "Adding the test entities should succeed!");

            var isRemoved = repository.RemoveRange(n => n.NationalityGameId == 9009);

            Assert.IsTrue(isRemoved, "RemoveRange should report success!");

            var query = repository.GetQuery();

            Assert.IsNotNull(query, "Query should be resolvable!");

            var remainingNames = query.Where(n => n.NationalityGameId == 9009 || n.NationalityGameId == 9010)
                                      .Select(n => n.Name)
                                      .ToList();

            Assert.DoesNotContain("RemoveRangeTestA", remainingNames, "The matching entity should be removed!");
            Assert.Contains("RemoveRangeTestB", remainingNames, "The non-matching entity should still be present!");
        }
    }

    /// <summary>
    /// Verifies that a query ignoring auto-included navigations still returns the stored entities
    /// </summary>
    [TestMethod]
    public void RepositoryBaseGetQueryIgnoreAutoIncludesReturnsEntities()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var lapRepository = dbFactory.GetRepository<LapRepository>();

            Assert.IsNotNull(lapRepository, "Repository should be resolvable!");

            var lapEntity = new LapEntity
                            {
                                LapNumber = 90,
                                ParticipantId = 910001,
                                SessionId = 910001
                            };

            Assert.IsTrue(lapRepository.Add(lapEntity), "Adding the test lap should succeed!");

            var storedLap = lapRepository.GetQuery(ignoreAutoIncludes: true)
                                         ?.FirstOrDefault(l => l.ParticipantId == 910001 && l.LapNumber == 90);

            Assert.IsNotNull(storedLap, "The lap should be found by a query ignoring auto-included navigations!");
            Assert.AreEqual(lapEntity.Id, storedLap.Id, "The queried lap should be the previously added lap!");
        }
    }

    /// <summary>
    /// Verifies that AddAsync persists the entity
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task RepositoryBaseAddAsyncPersistsEntity()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            var isAdded = await repository.AddAsync(new NationalityEntity
                                                    {
                                                        NationalityGameId = 9009,
                                                        Name = "AddAsyncTest"
                                                    })
                                          .ConfigureAwait(false);

            Assert.IsTrue(isAdded, "AddAsync should return true after a successful SaveChangesAsync!");

            var query = repository.GetQuery();

            Assert.IsNotNull(query, "Query should be resolvable!");

            var storedEntity = await query.FirstOrDefaultAsync(n => n.NationalityGameId == 9009, TestContext.CancellationToken)
                                          .ConfigureAwait(false);

            Assert.IsNotNull(storedEntity, "The added entity should be found!");
            Assert.AreEqual("AddAsyncTest", storedEntity.Name, "The name of the added entity should be persisted!");
        }
    }

    /// <summary>
    /// Verifies that RefreshAsync applies the refresh action to the matching entity
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task RepositoryBaseRefreshAsyncUpdatesEntity()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            var isAdded = await repository.AddAsync(new NationalityEntity
                                                    {
                                                        NationalityGameId = 9010,
                                                        Name = "RefreshAsyncTest"
                                                    })
                                          .ConfigureAwait(false);

            Assert.IsTrue(isAdded, "Adding the test entity should succeed!");

            var isRefreshed = await repository.RefreshAsync(n => n.NationalityGameId == 9010,
                                                            entity => entity.Name = "RefreshAsyncTest-Updated")
                                              .ConfigureAwait(false);

            Assert.IsTrue(isRefreshed, "RefreshAsync should return true after a successful SaveChangesAsync!");

            var query = repository.GetQuery();

            Assert.IsNotNull(query, "Query should be resolvable!");

            var refreshedEntity = await query.FirstOrDefaultAsync(n => n.NationalityGameId == 9010, TestContext.CancellationToken)
                                             .ConfigureAwait(false);

            Assert.IsNotNull(refreshedEntity, "The refreshed entity should be found!");
            Assert.AreEqual("RefreshAsyncTest-Updated", refreshedEntity.Name, "The refreshed name should be persisted!");
        }
    }

    /// <summary>
    /// Verifies that RemoveAsync removes only the matching entity
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task RepositoryBaseRemoveAsyncRemovesMatchingEntity()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            var entities = new[]
                           {
                               new NationalityEntity
                               {
                                   NationalityGameId = 9011,
                                   Name = "RemoveAsyncTestA"
                               },
                               new NationalityEntity
                               {
                                   NationalityGameId = 9012,
                                   Name = "RemoveAsyncTestB"
                               }
                           };

            var isAdded = repository.AddRange(entities);

            Assert.IsTrue(isAdded, "Adding the test entities should succeed!");

            var isRemoved = await repository.RemoveAsync(n => n.NationalityGameId == 9011)
                                            .ConfigureAwait(false);

            Assert.IsTrue(isRemoved, "RemoveAsync should return true after a successful SaveChangesAsync!");

            var query = repository.GetQuery();

            Assert.IsNotNull(query, "Query should be resolvable!");

            var remainingNames = await query.Where(n => n.NationalityGameId == 9011 || n.NationalityGameId == 9012)
                                            .Select(n => n.Name)
                                            .ToListAsync(TestContext.CancellationToken)
                                            .ConfigureAwait(false);

            Assert.DoesNotContain("RemoveAsyncTestA", remainingNames, "The matching entity should be removed!");
            Assert.Contains("RemoveAsyncTestB", remainingNames, "The non-matching entity should still be present!");
        }
    }

    /// <summary>
    /// Verifies that the asynchronous query operators can be used on the queryable returned by GetQuery, so the
    /// controllers can read data without blocking a thread on database I/O
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task RepositoryBaseGetQuerySupportsAsyncQueryOperators()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            var isAdded = await repository.AddAsync(new NationalityEntity
                                                    {
                                                        NationalityGameId = 9013,
                                                        Name = "AsyncQueryOperatorsTest"
                                                    })
                                          .ConfigureAwait(false);

            Assert.IsTrue(isAdded, "Adding the test entity should succeed!");

            var query = repository.GetQuery();

            Assert.IsNotNull(query, "Query should be resolvable!");

            var hasEntity = await query.AnyAsync(n => n.NationalityGameId == 9013, TestContext.CancellationToken)
                                       .ConfigureAwait(false);

            Assert.IsTrue(hasEntity, "AnyAsync should find the added entity!");

            var entityCount = await query.CountAsync(n => n.NationalityGameId == 9013, TestContext.CancellationToken)
                                         .ConfigureAwait(false);

            Assert.AreEqual(1, entityCount, "CountAsync should count exactly the added entity!");

            var names = await query.Where(n => n.NationalityGameId == 9013)
                                   .Select(n => n.Name)
                                   .ToListAsync(TestContext.CancellationToken)
                                   .ConfigureAwait(false);

            Assert.Contains("AsyncQueryOperatorsTest", names, "ToListAsync should return the added entity!");
        }
    }

    /// <summary>
    /// Verifies that a failing save is reported as failure by AddAsync instead of throwing
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task RepositoryBaseAddAsyncWithDuplicateKeyReturnsFalse()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            var entity = new NationalityEntity
                         {
                             NationalityGameId = 9014,
                             Name = "AddAsyncDuplicateTest"
                         };

            Assert.IsTrue(await repository.AddAsync(entity).ConfigureAwait(false), "Adding the test entity should succeed!");

            // Reusing the already stored key makes the save fail
            var isAdded = await repository.AddAsync(new NationalityEntity
                                                    {
                                                        Id = entity.Id,
                                                        NationalityGameId = 9015,
                                                        Name = "AddAsyncDuplicateTestSecond"
                                                    })
                                          .ConfigureAwait(false);

            Assert.IsFalse(isAdded, "AddAsync should report a failing save instead of throwing!");
            Assert.IsNotEmpty(repository.LastError ?? string.Empty, "A failing save should be reported through the last error!");
        }
    }

    /// <summary>
    /// Verifies that a throwing refresh action is reported as failure by RefreshAsync instead of throwing
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task RepositoryBaseRefreshAsyncWithFailingActionReturnsFalse()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            var isAdded = await repository.AddAsync(new NationalityEntity
                                                    {
                                                        NationalityGameId = 9016,
                                                        Name = "RefreshAsyncFailingActionTest"
                                                    })
                                          .ConfigureAwait(false);

            Assert.IsTrue(isAdded, "Adding the test entity should succeed!");

            var isRefreshed = await repository.RefreshAsync(n => n.NationalityGameId == 9016,
                                                            _ => throw new InvalidOperationException("Refresh action failed!"))
                                              .ConfigureAwait(false);

            Assert.IsFalse(isRefreshed, "RefreshAsync should report a failing refresh action instead of throwing!");
            Assert.IsNotEmpty(repository.LastError ?? string.Empty, "A failing refresh action should be reported through the last error!");
        }
    }

    /// <summary>
    /// Verifies that a throwing action before removing is reported as failure by RemoveAsync instead of throwing
    /// </summary>
    /// <returns>Task</returns>
    [TestMethod]
    public async Task RepositoryBaseRemoveAsyncWithFailingActionReturnsFalse()
    {
        using (var dbFactory = RepositoryFactory.CreateInstance())
        {
            var repository = dbFactory.GetRepository<NationalityRepository>();

            Assert.IsNotNull(repository, "Repository should be resolvable!");

            var isAdded = await repository.AddAsync(new NationalityEntity
                                                    {
                                                        NationalityGameId = 9017,
                                                        Name = "RemoveAsyncFailingActionTest"
                                                    })
                                          .ConfigureAwait(false);

            Assert.IsTrue(isAdded, "Adding the test entity should succeed!");

            var isRemoved = await repository.RemoveAsync(n => n.NationalityGameId == 9017,
                                                         _ => throw new InvalidOperationException("Action before removing failed!"))
                                            .ConfigureAwait(false);

            Assert.IsFalse(isRemoved, "RemoveAsync should report a failing action instead of throwing!");
            Assert.IsNotEmpty(repository.LastError ?? string.Empty, "A failing action should be reported through the last error!");

            var query = repository.GetQuery();

            Assert.IsNotNull(query, "Query should be resolvable!");

            var isPresent = await query.AnyAsync(n => n.NationalityGameId == 9017, TestContext.CancellationToken).ConfigureAwait(false);

            Assert.IsTrue(isPresent, "An aborted removal must keep the entity!");
        }
    }

    #endregion // Methods
}