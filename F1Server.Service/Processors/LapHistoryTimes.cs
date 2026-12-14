using F1Server.Core.Packets.Interfaces;

namespace F1Server.Service.Processors;

/// <summary>
/// Lap and sector times of one lap history entry in milliseconds, the whole-minute parts included
/// </summary>
internal sealed class LapHistoryTimes
{
    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="lapData">Lap history data of the game</param>
    public LapHistoryTimes(ILapHistoryDataBase lapData)
    {
        LapTime = lapData.LapTime;
        IsLapTimeCompleteValid = lapData.IsLapTimeCompleteValid;

        if (lapData is ILapHistoryData2023 lapData2023)
        {
            Sector1Time = SectorTimeConverter.ToMilliseconds(lapData.Sector1Time, lapData2023.Sector1TimeMinutes);
            Sector2Time = SectorTimeConverter.ToMilliseconds(lapData.Sector2Time, lapData2023.Sector2TimeMinutes);
            Sector3Time = SectorTimeConverter.ToMilliseconds(lapData.Sector3Time, lapData2023.Sector3TimeMinutes);
        }
        else
        {
            Sector1Time = lapData.Sector1Time;
            Sector2Time = lapData.Sector2Time;
            Sector3Time = lapData.Sector3Time;
        }
    }

    #endregion // Constructors

    #region Properties

    /// <summary>
    /// Lap time in milliseconds
    /// </summary>
    public uint LapTime { get; }

    /// <summary>
    /// Sector 1 time in milliseconds
    /// </summary>
    public uint Sector1Time { get; }

    /// <summary>
    /// Sector 2 time in milliseconds
    /// </summary>
    public uint Sector2Time { get; }

    /// <summary>
    /// Sector 3 time in milliseconds
    /// </summary>
    public uint Sector3Time { get; }

    /// <summary>
    /// Are the lap time and all sectors complete and valid?
    /// </summary>
    public bool IsLapTimeCompleteValid { get; }

    #endregion // Properties
}