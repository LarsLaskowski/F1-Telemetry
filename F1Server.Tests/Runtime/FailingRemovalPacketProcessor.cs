using F1Server.Data;
using F1Server.Db.Entity;
using F1Server.Service.Runtime;

namespace F1Server.Tests.Runtime;

/// <summary>
/// Packet processor whose first removals of an invalid session fail, to test the handling of a failed removal
/// </summary>
internal sealed class FailingRemovalPacketProcessor : PacketProcessor
{
    #region Fields

    /// <summary>
    /// Number of removal attempts that fail
    /// </summary>
    private readonly int _failureCount;

    /// <summary>
    /// Does a failing attempt throw instead of reporting the failure?
    /// </summary>
    private readonly bool _isThrowing;

    #endregion // Fields

    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="appData">Application data shared with the packet processor</param>
    /// <param name="failureCount">Number of removal attempts that fail</param>
    /// <param name="isThrowing">Does a failing attempt throw instead of reporting the failure?</param>
    public FailingRemovalPacketProcessor(F1ServerApplicationData appData, int failureCount, bool isThrowing = false)
        : base(PacketProcessorTestPackets.CreateServiceProvider(appData), true)
    {
        _failureCount = failureCount;
        _isThrowing = isThrowing;
    }

    #endregion // Constructors

    #region Properties

    /// <summary>
    /// Number of started removal attempts
    /// </summary>
    public int RemovalAttemptCount { get; private set; }

    #endregion // Properties

    #region PacketProcessor

    /// <inheritdoc/>
    internal override bool RemoveSessionWithDependants(RepositoryFactory dbFactory, long sessionDbId)
    {
        RemovalAttemptCount++;

        if (RemovalAttemptCount > _failureCount)
        {
            return base.RemoveSessionWithDependants(dbFactory, sessionDbId);
        }

        return _isThrowing
                   ? throw new InvalidOperationException("Removal of the invalid session failed")
                   : false;
    }

    #endregion // PacketProcessor
}