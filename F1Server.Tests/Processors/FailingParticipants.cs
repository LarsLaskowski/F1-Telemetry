using F1Server.Core.Packets.Interfaces;

namespace F1Server.Tests.Processors;

/// <summary>
/// Participants whose entries cannot be read
/// </summary>
internal sealed class FailingParticipants : IParticipantsBase
{
    #region IParticipantsBase

    /// <inheritdoc/>
    public ushort ActiveCars { get; set; } = 1;

    /// <inheritdoc/>
    public IParticipantDataBase[] Participants => throw new InvalidOperationException("The participants cannot be read!");

    #endregion // IParticipantsBase
}