using System.Collections.Concurrent;
using System.Linq.Expressions;

using F1Server.Core.Exceptions;
using F1Server.Db.Entity.Repositories.Base;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace F1Server.Db.Entity;

/// <summary>
/// Factory for creating repositories
/// </summary>
public sealed class RepositoryFactory : IDisposable
{
    #region Fields

    /// <summary>
    /// Lazily created pool providing <see cref="F1ServerDbContext"/> instances to all factory instances
    /// </summary>
    private static readonly Lazy<PooledDbContextFactory<F1ServerDbContext>> _contextPool = new(CreateContextPool);

    /// <summary>
    /// Compiled constructor delegates per repository type, built once per type instead of resolving the
    /// constructor via reflection on every <see cref="GetRepository{TRepository}"/> call
    /// </summary>
    private static readonly ConcurrentDictionary<Type, Func<F1ServerDbContext, RepositoryBase>> _repositoryActivators = new();

    /// <summary>
    /// Number of factory instances created since application start
    /// </summary>
    private static long _instancesCreated;

    /// <summary>
    /// Repositories
    /// </summary>
    private readonly Dictionary<Type, RepositoryBase> _repositories;

    /// <summary>
    /// DbContext
    /// </summary>
    private F1ServerDbContext? _dbContext;

    #endregion // Fields

    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    public RepositoryFactory()
    {
        _dbContext = _contextPool.Value.CreateDbContext();
        _dbContext.LastError = null;
        _repositories = [];
    }

    #endregion // Constructors

    #region Properties

    /// <summary>
    /// Is initialized?
    /// </summary>
    public static bool IsInitialized { get; private set; }

    /// <summary>
    /// Gets the application's service provider, which is used to resolve dependencies and access registered services
    /// </summary>
    public static IServiceProvider? ServiceProvider { get; private set; }

    /// <summary>
    /// Number of factory instances created since application start
    /// </summary>
    public static long InstancesCreated => Interlocked.Read(ref _instancesCreated);

    /// <summary>
    /// Last error
    /// </summary>
    public string LastError => _dbContext?.LastError ?? string.Empty;

    #endregion // Properties

    #region Static methods

    /// <summary>
    /// Creates a new instance
    /// </summary>
    /// <returns>Repository factory</returns>
    public static RepositoryFactory CreateInstance()
    {
        Interlocked.Increment(ref _instancesCreated);

        return new RepositoryFactory();
    }

    /// <summary>
    /// Creates a new instance
    /// </summary>
    /// <param name="serviceProvider">Service provider</param>
    /// <returns>Repository factory</returns>
    public static RepositoryFactory InitDatabase(IServiceProvider serviceProvider)
    {
        ServiceProvider ??= serviceProvider;

        return CreateInstance();
    }

    /// <summary>
    /// Creates the shared context pool. The context options are built once and reused for every
    /// pooled context instance
    /// </summary>
    /// <returns>Pooled context factory</returns>
    private static PooledDbContextFactory<F1ServerDbContext> CreateContextPool()
    {
        return new PooledDbContextFactory<F1ServerDbContext>(F1ServerDbContext.BuildOptions(ServiceProvider));
    }

    /// <summary>
    /// Builds a compiled factory delegate for the given repository type
    /// </summary>
    /// <param name="repositoryType">Type of the repository</param>
    /// <returns>Delegate creating a repository from a <see cref="F1ServerDbContext"/></returns>
    /// <exception cref="InvalidOperationException">Thrown when the repository type has no public constructor accepting a <see cref="F1ServerDbContext"/></exception>
    private static Func<F1ServerDbContext, RepositoryBase> CreateRepositoryActivator(Type repositoryType)
    {
        var constructor = repositoryType.GetConstructor([typeof(F1ServerDbContext)])
                              ?? throw new InvalidOperationException($"{repositoryType} has no public constructor accepting {nameof(F1ServerDbContext)}.");

        var parameter = Expression.Parameter(typeof(F1ServerDbContext), "dbContext");

        return Expression.Lambda<Func<F1ServerDbContext, RepositoryBase>>(Expression.New(constructor, parameter), parameter)
                         .Compile();
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Creates a new repository object or returns the already existing object
    /// </summary>
    /// <typeparam name="TRepository">Type of the repository to be created</typeparam>
    /// <returns>Repository</returns>
    /// <exception cref="InvalidOperationException">Thrown when the repository type has no public constructor accepting a <see cref="F1ServerDbContext"/></exception>
    public TRepository? GetRepository<TRepository>()
        where TRepository : RepositoryBase
    {
        if (_repositories.TryGetValue(typeof(TRepository), out var repository) == false && _dbContext != null)
        {
            var activator = _repositoryActivators.GetOrAdd(typeof(TRepository), CreateRepositoryActivator);

            repository = _repositories[typeof(TRepository)] = activator(_dbContext);
        }

        return (TRepository?)repository;
    }

    /// <summary>
    /// Initialize the database. Wraps and rethrows any exception raised while applying migrations,
    /// so a failed schema update never leaves the application running against an
    /// uninitialized or partially migrated database.
    /// </summary>
    /// <exception cref="DbException">Thrown when applying pending migrations fails</exception>
    public void InitDatabase()
    {
        if (_dbContext != null && IsInitialized == false)
        {
            int? cmdTimeout = null;

            try
            {
                if (_dbContext.Database.IsRelational())
                {
                    cmdTimeout = _dbContext.Database.GetCommandTimeout();

                    _dbContext.Database.SetCommandTimeout(TimeSpan.FromMinutes(5));

                    // Execute migration
                    _dbContext.Database.Migrate();
                }

                IsInitialized = true;
            }
            catch (Exception ex)
            {
                _dbContext.LastError = ex.ToString();

                throw new DbException("Database migration failed during InitDatabase()", ex);
            }
            finally
            {
                if (cmdTimeout != null)
                {
                    _dbContext.Database.SetCommandTimeout(cmdTimeout);
                }
            }
        }
    }

    /// <summary>
    /// Begins a new transaction. This transaction is valid for all created repositories
    /// </summary>
    /// <returns>Transaction object</returns>
    public IDbContextTransaction? BeginTransaction()
    {
        return _dbContext?.Database.BeginTransaction();
    }

    /// <summary>
    /// Runs the operation in one transaction inside the execution strategy of the provider
    /// </summary>
    /// <param name="operation">Operation returning whether it succeeded; the transaction is committed only then</param>
    /// <returns><c>true</c> when the operation succeeded and the transaction was committed; <c>false</c> without a context</returns>
    public Task<bool> ExecuteInTransactionAsync(Func<Task<bool>> operation)
    {
        // Skeleton: removed with the implementation
#pragma warning disable RH2003
        throw new NotImplementedException();
#pragma warning restore RH2003
    }

    #endregion // Methods

    #region IDisposable

    /// <inheritdoc/>
    public void Dispose()
    {
        _dbContext?.Dispose();

        _dbContext = null;
    }

    #endregion // IDisposable
}