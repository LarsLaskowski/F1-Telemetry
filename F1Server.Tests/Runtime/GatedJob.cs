using F1Server.Service.Runtime;

namespace F1Server.Tests.Runtime;

/// <summary>
/// Job holding the consumer task of the database writer until the test releases it, so a test can check the state
/// while the jobs behind it are still pending
/// </summary>
internal sealed class GatedJob : IDatabaseWriterJob
{
    #region Fields

    /// <summary>
    /// Completion source the job waits for
    /// </summary>
    private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

    #endregion // Fields

    #region Methods

    /// <summary>
    /// Lets the job finish, so the consumer task runs the jobs behind it; calling it again has no effect
    /// </summary>
    public void Release()
    {
        _gate.TrySetResult();
    }

    #endregion // Methods

    #region IDatabaseWriterJob

    /// <inheritdoc/>
    public Task ExecuteAsync()
    {
        return _gate.Task;
    }

    #endregion // IDatabaseWriterJob
}