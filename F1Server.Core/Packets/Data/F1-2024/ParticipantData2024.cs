using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Implementation of participant data interface 2024. Extends the F1 2023 participant data by the tech level
/// </summary>
public class ParticipantData2024 : ParticipantData2023, IParticipantData2024
{
    #region IParticipantData2024

    /// <inheritdoc/>
    public ushort TechLevel { get; set; }

    #endregion // IParticipantData2024
}