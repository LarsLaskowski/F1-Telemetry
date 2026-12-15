using F1Server.Core.Packets.Interfaces;

namespace F1Server.Tests.Processors;

/// <summary>
/// Motion data that cannot be read
/// </summary>
internal sealed class FailingMotion : IMotionBase
{
    #region IMotionBase

    /// <inheritdoc/>
    public ICarMotionDataBase[] CarMotionData => throw new InvalidOperationException("The motion data cannot be read!");

    #endregion // IMotionBase
}