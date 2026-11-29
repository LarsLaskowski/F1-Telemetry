using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using F1Server.Core.Data;
using F1Server.Core.Enumerations;
using F1Server.Core.PacketData;
using F1Server.Core.Packets.Data;
using F1Server.Core.Packets.Interfaces;
using F1Server.Core.Utils;

namespace F1Server.Core.Packets.PacketToObject;

/// <summary>
/// Class to extract a lap data object from received packet
/// </summary>
internal class PacketToLapData : PacketToXBase
{
    #region Methods

    /// <summary>
    /// Extract lap data depending on actual game version of packet
    /// </summary>
    /// <param name="packetHeader">Header of packet</param>
    /// <param name="dataPacket">Received packet data</param>
    /// <returns>Lap information</returns>
    public object? ExtractLapData(PacketHeader packetHeader, ReadOnlySpan<byte> dataPacket)
    {
        object? lapDataObject = null;

        Reset(packetHeader);

        if (dataPacket.Length > 0)
        {
            ref var memRef = ref MemoryMarshal.GetReference(dataPacket);

            PacketDataBase<ILapDataComplete>? packetDataBase = GameVersion switch
                                                               {
                                                                   2019 => new LapData(PacketHeader, new LapDataComplete2019()),
                                                                   2020 => new LapData(PacketHeader, new LapDataComplete2020()),
                                                                   2021 => new LapData(PacketHeader, new LapDataComplete2021()),
                                                                   2022 => new LapData(PacketHeader, new LapDataComplete2022()),
                                                                   2023 => new LapData(PacketHeader, new LapDataComplete2023()),
                                                                   2024 => new LapData(PacketHeader, new LapDataComplete2024()),
                                                                   2025 => new LapData(PacketHeader, new LapDataComplete2025()),
                                                                   2026 => new LapData(PacketHeader, new LapDataComplete2026()),
                                                                   _ => null
                                                               };

            if (packetDataBase is not null
                && ExtractCompleteLapData(ref memRef, HeaderSize, dataPacket.Length, packetDataBase.PacketData))
            {
                lapDataObject = packetDataBase;
            }
        }

        return lapDataObject;
    }

    #endregion // Methods

    #region Private methods

    /// <summary>
    /// Extract all lap data from received data packet
    /// </summary>
    /// <param name="dataPacket">Received data packet</param>
    /// <param name="offsetToStart">Offset to start</param>
    /// <param name="packetLength">Size of received packet</param>
    /// <param name="lapDataComplete">Data object to store into</param>
    /// <returns>Status</returns>
    private bool ExtractCompleteLapData(ref byte dataPacket, int offsetToStart, int packetLength, ILapDataComplete? lapDataComplete)
    {
        var retValue = false;

        if (offsetToStart > 0 && lapDataComplete?.LapData is not null)
        {
            try
            {
                int actOffset = offsetToStart;

                for (int carIndex = 0; carIndex < lapDataComplete.LapData.Length; carIndex++)
                {
                    ExtractLapDataByGameVersion(ref dataPacket, packetLength, lapDataComplete, ref actOffset, carIndex);
                }

                ExtractAdditionalData(ref dataPacket, packetLength, lapDataComplete, actOffset);

                retValue = true;
            }
            catch (Exception ex)
            {
                LastError = ex.ToString();
            }
        }

        return retValue;
    }

    /// <summary>
    /// Additional data extraction
    /// </summary>
    /// <param name="dataPacket">Received data</param>
    /// <param name="packetLength">Size of received packet</param>
    /// <param name="lapDataComplete">Complete lap data interface</param>
    /// <param name="actOffset">Current offset</param>
    private void ExtractAdditionalData(ref byte dataPacket, int packetLength, ILapDataComplete? lapDataComplete, int actOffset)
    {
        // The trailing time trial car indexes (2 x uint8) must fit into the received packet
        if (packetLength < actOffset + (2 * ConstData.TypeUInt8))
        {
            return;
        }

        if (GameVersion == 2022 && lapDataComplete is ILapDataComplete2022 lapData2022)
        {
            lapData2022.TimeTrialPersonalBestCarIndex = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeUInt8;

            lapData2022.TimeTrialRivalCarIndex = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));
        }

        if (GameVersion >= 2023 && lapDataComplete is ILapDataComplete2023 lapData)
        {
            lapData.TimeTrialPersonalBestCarIndex = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeUInt8;

            lapData.TimeTrialRivalCarIndex = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));
        }
    }

    /// <summary>
    /// Extracts lap data for a specific car based on the game version and updates the provided offset
    /// </summary>
    /// <param name="dataPacket">A reference to the raw data packet containing lap data</param>
    /// <param name="packetLength">The total length of the data packet</param>
    /// <param name="lapDataComplete">An object that stores the extracted lap data for all cars</param>
    /// <param name="actOffset">A reference to the current offset within the data packet. This will be updated after extracting the lap data</param>
    /// <param name="carIndex">The index of the car for which lap data is being extracted</param>
    private void ExtractLapDataByGameVersion(ref byte dataPacket, int packetLength, ILapDataComplete lapDataComplete, ref int actOffset, int carIndex)
    {
        if (GameVersion == 2019)
        {
            lapDataComplete.LapData[carIndex] = ExtractSingleCarLapData2019(ref dataPacket, actOffset, packetLength);

            actOffset += ConstData.F12019LapSize;
        }
        else if (GameVersion == 2020)
        {
            lapDataComplete.LapData[carIndex] = ExtractSingleCarLapData2020(ref dataPacket, actOffset, packetLength);

            actOffset += ConstData.F12020LapSize;
        }
        else if (GameVersion == 2021)
        {
            lapDataComplete.LapData[carIndex] = ExtractSingleCarLapDataSince2021(ref dataPacket, actOffset, packetLength, new LapData2021(), ConstData.F12021LapSize);

            actOffset += ConstData.F12021LapSize;
        }
        else if (GameVersion == 2022)
        {
            lapDataComplete.LapData[carIndex] = ExtractSingleCarLapDataSince2021(ref dataPacket, actOffset, packetLength, new LapData2022(), ConstData.F12022LapSize);

            actOffset += ConstData.F12022LapSize;
        }
        else if (GameVersion == 2023)
        {
            lapDataComplete.LapData[carIndex] = ExtractSingleCarLapDataSince2021(ref dataPacket, actOffset, packetLength, new LapData2023(), ConstData.F12023LapSize);

            actOffset += ConstData.F12023LapSize;
        }
        else if (GameVersion == 2024)
        {
            lapDataComplete.LapData[carIndex] = ExtractSingleCarLapDataSince2021(ref dataPacket, actOffset, packetLength, new LapData2024(), ConstData.F12024LapSize);

            actOffset += ConstData.F12024LapSize;
        }
        else if (GameVersion == 2025)
        {
            lapDataComplete.LapData[carIndex] = ExtractSingleCarLapDataSince2021(ref dataPacket, actOffset, packetLength, new LapData2025(), ConstData.F12025LapSize);

            actOffset += ConstData.F12025LapSize;
        }
        else if (GameVersion == 2026)
        {
            lapDataComplete.LapData[carIndex] = ExtractSingleCarLapDataSince2021(ref dataPacket, actOffset, packetLength, new LapData2026(), ConstData.F12026LapSize);

            actOffset += ConstData.F12026LapSize;
        }
        else
        {
            ThrowInvalidGameVersion();
        }
    }

    /// <summary>
    /// Extraction of one lap data for one car (F1 2019)
    /// </summary>
    /// <param name="dataPacket">Received data</param>
    /// <param name="offsetToStart">Offset to start</param>
    /// <param name="packetLength">Size of received packet</param>
    /// <returns>Lap data</returns>
    private LapData2019 ExtractSingleCarLapData2019(ref byte dataPacket, int offsetToStart, int packetLength)
    {
        var lapData = new LapData2019();

        if (packetLength >= offsetToStart + ConstData.F12019LapSize)
        {
            var actOffset = offsetToStart;

            lapData.LastLapTime = Unsafe.ReadUnaligned<float>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeFloat;

            lapData.CurrentLapTime = Unsafe.ReadUnaligned<float>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeFloat;

            lapData.BestLapTime = Unsafe.ReadUnaligned<float>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeFloat;

            lapData.Sector1Time = Unsafe.ReadUnaligned<float>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeFloat;

            lapData.Sector2Time = Unsafe.ReadUnaligned<float>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeFloat;

            actOffset = ExtractLapProgress(ref dataPacket, actOffset, lapData);

            actOffset = ExtractLapState2019(ref dataPacket, actOffset, lapData);

            var resultStatus = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

            lapData.CurrentResultStatus = ResultStatusMapper.MapResultStatus2019(resultStatus);
        }

        return lapData;
    }

    /// <summary>
    /// Extraction of one lap data for one car (F1 2020)
    /// </summary>
    /// <param name="dataPacket">Received data</param>
    /// <param name="offsetToStart">Offset to start</param>
    /// <param name="packetLength">Size of received packet</param>
    /// <returns>Lap data</returns>
    private LapData2020 ExtractSingleCarLapData2020(ref byte dataPacket, int offsetToStart, int packetLength)
    {
        var lapData = new LapData2020();

        if (packetLength >= offsetToStart + ConstData.F12020LapSize)
        {
            var actOffset = offsetToStart;

            lapData.LastLapTime = Unsafe.ReadUnaligned<float>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeFloat;

            lapData.CurrentLapTime = Unsafe.ReadUnaligned<float>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeFloat;

            lapData.Sector1Time = Unsafe.ReadUnaligned<ushort>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeUInt16;

            lapData.Sector2Time = Unsafe.ReadUnaligned<ushort>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeUInt16;

            lapData.BestLapTime = Unsafe.ReadUnaligned<float>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeFloat;

            lapData.BestLapNumber = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeUInt8;

            lapData.BestLapSector1Time = Unsafe.ReadUnaligned<ushort>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeUInt16;

            lapData.BestLapSector2Time = Unsafe.ReadUnaligned<ushort>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeUInt16;

            lapData.BestLapSector3Time = Unsafe.ReadUnaligned<ushort>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeUInt16;

            lapData.BestOverallSector1Time = Unsafe.ReadUnaligned<ushort>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeUInt16;

            lapData.BestOverallSector1LapNumber = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeUInt8;

            lapData.BestOverallSector2Time = Unsafe.ReadUnaligned<ushort>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeUInt16;

            lapData.BestOverallSector2LapNumber = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeUInt8;

            lapData.BestOverallSector3Time = Unsafe.ReadUnaligned<ushort>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeUInt16;

            lapData.BestOverallSector3LapNumber = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeUInt8;

            actOffset = ExtractLapProgress(ref dataPacket, actOffset, lapData);

            actOffset = ExtractLapState2019(ref dataPacket, actOffset, lapData);

            var resultStatus = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

            lapData.CurrentResultStatus = ResultStatusMapper.MapResultStatus2020(resultStatus);
        }

        return lapData;
    }

    /// <summary>
    /// Extraction of one lap data for one car from F1 2021 on. Every later game year only adds fields to the F1 2021
    /// layout, so the lap data object of the current game version is passed in and filled here
    /// </summary>
    /// <param name="dataPacket">Received data</param>
    /// <param name="offsetToStart">Offset to start</param>
    /// <param name="packetLength">Size of received packet</param>
    /// <param name="lapData">Lap data object of the current game version</param>
    /// <param name="lapSize">Size of the lap data of one car in the current game version</param>
    /// <returns>Lap data</returns>
    private LapData2021 ExtractSingleCarLapDataSince2021(ref byte dataPacket, int offsetToStart, int packetLength, LapData2021 lapData, int lapSize)
    {
        if (packetLength >= offsetToStart + lapSize)
        {
            var actOffset = GameVersion >= 2023 && lapData is LapData2023 lapData2023
                                ? ExtractLapTimes2023(ref dataPacket, offsetToStart, lapData2023)
                                : ExtractLapTimes2021(ref dataPacket, offsetToStart, lapData);

            actOffset = ExtractLapProgress(ref dataPacket, actOffset, lapData);

            actOffset = ExtractLapStateSince2021(ref dataPacket, actOffset, lapData);

            if (GameVersion >= 2024 && lapData is LapData2024 lapData2024)
            {
                lapData2024.SpeedTrapFastestSpeed = Unsafe.ReadUnaligned<float>(ref Unsafe.Add(ref dataPacket, actOffset));

                actOffset += ConstData.TypeFloat;

                lapData2024.SpeedTrapFastestLap = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));
            }
        }

        return lapData;
    }

    /// <summary>
    /// Extract the lap and sector times of F1 2021 and F1 2022
    /// </summary>
    /// <param name="dataPacket">Received data</param>
    /// <param name="actOffset">Current offset</param>
    /// <param name="lapData">Lap data</param>
    /// <returns>New offset</returns>
    private int ExtractLapTimes2021(ref byte dataPacket, int actOffset, LapData2021 lapData)
    {
        lapData.LastLapTime = Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt32;

        lapData.CurrentLapTime = Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt32;

        lapData.Sector1Time = Unsafe.ReadUnaligned<ushort>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt16;

        lapData.Sector2Time = Unsafe.ReadUnaligned<ushort>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt16;

        return actOffset;
    }

    /// <summary>
    /// Extract the lap and sector times and the deltas of F1 2023 and newer, F1 2024 added the minute parts of the
    /// deltas
    /// </summary>
    /// <param name="dataPacket">Received data</param>
    /// <param name="actOffset">Current offset</param>
    /// <param name="lapData">Lap data</param>
    /// <returns>New offset</returns>
    private int ExtractLapTimes2023(ref byte dataPacket, int actOffset, LapData2023 lapData)
    {
        var lapData2024 = GameVersion >= 2024 ? lapData as LapData2024 : null;

        lapData.LastLapTime = Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt32;

        lapData.CurrentLapTime = Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt32;

        lapData.Sector1Time = Unsafe.ReadUnaligned<ushort>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt16;

        lapData.Sector1TimeMinutes = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt8;

        lapData.Sector2Time = Unsafe.ReadUnaligned<ushort>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt16;

        lapData.Sector2TimeMinutes = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt8;

        lapData.DeltaToCarInFront = Unsafe.ReadUnaligned<ushort>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt16;

        if (lapData2024 is not null)
        {
            lapData2024.DeltaToCarInFrontMinutes = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeUInt8;
        }

        lapData.DeltaToRaceLeader = Unsafe.ReadUnaligned<ushort>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt16;

        if (lapData2024 is not null)
        {
            lapData2024.DeltaToRaceLeaderMinutes = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeUInt8;
        }

        return actOffset;
    }

    /// <summary>
    /// Extract the distances, position, lap number and pit status, which follow the times in every game version
    /// </summary>
    /// <param name="dataPacket">Received data</param>
    /// <param name="actOffset">Current offset</param>
    /// <param name="lapData">Lap data</param>
    /// <returns>New offset</returns>
    private int ExtractLapProgress(ref byte dataPacket, int actOffset, LapDataBase lapData)
    {
        lapData.LapDistance = Unsafe.ReadUnaligned<float>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeFloat;

        lapData.TotalDistance = Unsafe.ReadUnaligned<float>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeFloat;

        lapData.SafetyCarDelta = Unsafe.ReadUnaligned<float>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeFloat;

        lapData.CarPosition = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt8;

        lapData.CurrentLapNumber = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt8;

        var pitStatus = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        lapData.CurrentPitStatus = (PitStatus)pitStatus + 1;

        actOffset += ConstData.TypeUInt8;

        return actOffset;
    }

    /// <summary>
    /// Extract the sector, validity, penalties, grid position and driver status of F1 2019 and F1 2020
    /// </summary>
    /// <param name="dataPacket">Received data</param>
    /// <param name="actOffset">Current offset</param>
    /// <param name="lapData">Lap data</param>
    /// <returns>Offset of the result status</returns>
    private int ExtractLapState2019(ref byte dataPacket, int actOffset, LapDataBase lapData)
    {
        var actSector = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        lapData.CurrentSector = (Sector)actSector + 1;

        actOffset += ConstData.TypeUInt8;

        lapData.IsCurrentLapInvalid = Unsafe.ReadUnaligned<bool>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt8;

        lapData.TimePenalties = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt8;

        lapData.GridPosition = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt8;

        var driverStatus = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        lapData.CurrentDriverStatus = (DriverStatus)driverStatus + 1;

        actOffset += ConstData.TypeUInt8;

        return actOffset;
    }

    /// <summary>
    /// Extract the pit stops, sector, validity, penalties, warnings, grid position, driver and result status and the
    /// pit lane timers of F1 2021 and newer, F1 2023 added the corner cutting warnings
    /// </summary>
    /// <param name="dataPacket">Received data</param>
    /// <param name="actOffset">Current offset</param>
    /// <param name="lapData">Lap data</param>
    /// <returns>New offset</returns>
    private int ExtractLapStateSince2021(ref byte dataPacket, int actOffset, LapData2021 lapData)
    {
        lapData.NumberPitStops = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt8;

        var actSector = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        lapData.CurrentSector = (Sector)actSector + 1;

        actOffset += ConstData.TypeUInt8;

        lapData.IsCurrentLapInvalid = Unsafe.ReadUnaligned<bool>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt8;

        lapData.TimePenalties = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt8;

        lapData.Warnings = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt8;

        if (GameVersion >= 2023 && lapData is LapData2023 lapData2023)
        {
            lapData2023.CornerCuttingWarnings = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeUInt8;
        }

        lapData.NumberUnservedDriveThroughPens = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt8;

        lapData.NumberUnservedStopAndGoPenalties = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt8;

        lapData.GridPosition = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt8;

        var driverStatus = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        lapData.CurrentDriverStatus = (DriverStatus)driverStatus + 1;

        actOffset += ConstData.TypeUInt8;

        var resultStatus = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        lapData.CurrentResultStatus = GameVersion switch
                                      {
                                          2021 => ResultStatusMapper.MapResultStatus2021(resultStatus),
                                          2022 => ResultStatusMapper.MapResultStatus2022(resultStatus),
                                          _ => ResultStatusMapper.MapResultStatus2023(resultStatus)
                                      };

        actOffset += ConstData.TypeUInt8;

        lapData.IsPitLaneTimerActive = Unsafe.ReadUnaligned<bool>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt8;

        lapData.PitLaneTimeInLane = Unsafe.ReadUnaligned<ushort>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt16;

        lapData.PitStopTimer = Unsafe.ReadUnaligned<ushort>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt16;

        lapData.PitStopShouldServePenalty = Unsafe.ReadUnaligned<bool>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt8;

        return actOffset;
    }

    #endregion // Private methods
}