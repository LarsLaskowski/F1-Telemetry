using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.Data;

/// <summary>
/// Final classification data - F1 2022. Extends the F1 2021 data by the end laps of the tyre stints
/// </summary>
public class FinalClassificationCarData2022 : FinalClassificationCarData2021, IFinalClassification2022
{
    #region Constructor

    /// <summary>
    /// Constructor
    /// </summary>
    public FinalClassificationCarData2022()
    {
        TyreStintsEndLaps = new ushort[8];
    }

    #endregion // Constructor

    #region IFinalClassification2022

    /// <inheritdoc/>
    public ushort[] TyreStintsEndLaps { get; set; }

    #endregion // IFinalClassification2022
}