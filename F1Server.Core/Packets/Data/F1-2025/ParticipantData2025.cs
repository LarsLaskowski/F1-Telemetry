using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Implementation of participant data interface 2025. Extends the F1 2024 participant data by the livery colors
/// </summary>
public class ParticipantData2025 : ParticipantData2024, IParticipantData2025
{
    #region Constructor

    /// <summary>
    /// Initializes a new instance of the <see cref="ParticipantData2025"/> class
    /// </summary>
    public ParticipantData2025()
    {
        LiveryColors = new ILiveryColor[4];
    }

    #endregion // Constructor

    #region IParticipantData2025

    /// <inheritdoc/>
    public ushort NumColors { get; set; }

    /// <inheritdoc/>
    public ILiveryColor[] LiveryColors { get; set; }

    #endregion // IParticipantData2025
}