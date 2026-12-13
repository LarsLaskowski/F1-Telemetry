using F1Server.Db.Entity;
using F1Server.Db.Entity.Repositories;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace F1Server.Tests.Data;

/// <summary>
/// Reads the seed data of the production model through the context a repository of the <see cref="RepositoryFactory"/>
/// holds, so a test reaches the database only through the factory. The in-memory test database does not apply the seed
/// data of the model
/// </summary>
public sealed class SeedDataRepository : DriverRepository
{
    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="dbContext">DbContext</param>
    public SeedDataRepository(F1ServerDbContext dbContext)
        : base(dbContext)
    {
    }

    #endregion // Constructors

    #region Methods

    /// <summary>
    /// Returns the seed data of an entity type of the model
    /// </summary>
    /// <param name="entityType">Entity type</param>
    /// <returns>Seed data rows as property name and value</returns>
    public List<IDictionary<string, object?>> GetSeedData(Type entityType)
    {
        var model = GetDbContext().GetService<IDesignTimeModel>().Model;
        var entity = model.FindEntityType(entityType) ?? throw new InvalidOperationException($"The model has no entity type {entityType.Name}!");

        return [.. entity.GetSeedData()];
    }

    #endregion // Methods
}