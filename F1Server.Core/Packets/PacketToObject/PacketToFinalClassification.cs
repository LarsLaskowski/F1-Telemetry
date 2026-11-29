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
/// Class to extract a final classification object from received packet
/// </summary>
internal class PacketToFinalClassification : PacketToXBase
{
    #region Methods

    /// <summary>
    /// Extract final classification data  on actual game version of packet
    /// </summary>
    /// <param name="packetHeader">Header of packet</param>
    /// <param name="dataPacket">Received packet</param>
    /// <returns>Final classification</returns>
    public object? ExtractFinalClassificationData(PacketHeader packetHeader, ReadOnlySpan<byte> dataPacket)
    {
        object? finalClassObject = null;

        Reset(packetHeader);

        if (dataPacket.Length > 0)
        {
            ref var memRef = ref MemoryMarshal.GetReference(dataPacket);

            PacketDataBase<IFinalClassificationData>? packetDataBase = GameVersion switch
                                                                       {
                                                                           2020 => new FinalClassificationData(PacketHeader, new FinalClassificationData2020()),
                                                                           2021 => new FinalClassificationData(PacketHeader, new FinalClassificationData2021()),
                                                                           2022 => new FinalClassificationData(PacketHeader, new FinalClassificationData2022()),
                                                                           2023 => new FinalClassificationData(PacketHeader, new FinalClassificationData2023()),
                                                                           2024 => new FinalClassificationData(PacketHeader, new FinalClassificationData2024()),
                                                                           2025 => new FinalClassificationData(PacketHeader, new FinalClassificationData2025()),
                                                                           2026 => new FinalClassificationData(PacketHeader, new FinalClassificationData2026()),
                                                                           _ => null
                                                                       };

            if (packetDataBase is not null
                && HasValidPacketLength(dataPacket.Length, GetExpectedPayloadSize())
                && ExtractFinalClassificationData(ref memRef, dataPacket.Length, HeaderSize, packetDataBase.PacketData))
            {
                finalClassObject = packetDataBase;
            }
        }

        return finalClassObject;
    }

    #endregion // Methods

    #region Private methods

    /// <summary>
    /// Returns the expected final classification payload size for the current game version
    /// </summary>
    /// <returns>Expected payload size in bytes without the packet header</returns>
    private int GetExpectedPayloadSize()
    {
        return GameVersion switch
               {
                   2020 => ConstData.F12020FinalClassificationSize,
                   2021 => ConstData.F12021FinalClassificationSize,
                   2022 => ConstData.F12022FinalClassificationSize,
                   2023 => ConstData.F12023FinalClassificationSize,
                   2024 => ConstData.F12024FinalClassificationSize,
                   2025 => ConstData.F12025FinalClassificationSize,
                   2026 => ConstData.F12026FinalClassificationSize,
                   _ => 0
               };
    }

    /// <summary>
    /// Extract all final classification data from received data packet
    /// </summary>
    /// <param name="dataPacket">Received data packet</param>
    /// <param name="packetLength">Size of received packet</param>
    /// <param name="offsetToStart">Offset to start</param>
    /// <param name="finalClassificationData">Data object to store into</param>
    /// <returns>Status</returns>
    private bool ExtractFinalClassificationData(ref byte dataPacket, int packetLength, int offsetToStart, IFinalClassificationData? finalClassificationData)
    {
        var retValue = false;

        if (offsetToStart > 0 && packetLength >= offsetToStart + ConstData.TypeUInt8 && finalClassificationData?.FinalClassifications is not null)
        {
            try
            {
                var actOffset = offsetToStart;

                // Number of cars - uint8
                finalClassificationData.NumberOfCars = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

                actOffset += ConstData.TypeUInt8;

                var carDataSize = GetCarDataSize();

                for (var finalClassification = 0; finalClassification < finalClassificationData.FinalClassifications.Length; finalClassification++)
                {
                    finalClassificationData.FinalClassifications[finalClassification] = ExtractSingleCarData(ref dataPacket, actOffset, packetLength);

                    actOffset += carDataSize;
                }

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
    /// Returns the car data stride for the current game version
    /// </summary>
    /// <returns>Size of a single car's final classification data in bytes</returns>
    private int GetCarDataSize()
    {
        return GameVersion switch
               {
                   2020 => ConstData.F12020FinalClassificationCarSize,
                   2021 => ConstData.F12021FinalClassificationCarSize,
                   2022 => ConstData.F12022FinalClassificationCarSize,
                   2023 => ConstData.F12023FinalClassificationCarSize,
                   2024 => ConstData.F12024FinalClassificationCarSize,
                   2025 => ConstData.F12025FinalClassificationCarSize,
                   2026 => ConstData.F12026FinalClassificationCarSize,
                   _ => throw new InvalidOperationException("Invalid game version!")
               };
    }

    /// <summary>
    /// Extracts a single car's final classification data for the current game version
    /// </summary>
    /// <param name="dataPacket">Received data packet</param>
    /// <param name="offsetToStart">Offset to start</param>
    /// <param name="packetLength">Size of received packet</param>
    /// <returns>Single final classification car data</returns>
    private FinalClassificationCarData2020 ExtractSingleCarData(ref byte dataPacket, int offsetToStart, int packetLength)
    {
        return GameVersion switch
               {
                   2020 => ExtractFinalClassificationSingleCarData(ref dataPacket, offsetToStart, packetLength, new FinalClassificationCarData2020()),
                   2021 => ExtractFinalClassificationSingleCarData(ref dataPacket, offsetToStart, packetLength, new FinalClassificationCarData2021()),
                   2022 => ExtractFinalClassificationSingleCarData(ref dataPacket, offsetToStart, packetLength, new FinalClassificationCarData2022()),
                   2023 => ExtractFinalClassificationSingleCarData(ref dataPacket, offsetToStart, packetLength, new FinalClassificationCarData2023()),
                   2024 => ExtractFinalClassificationSingleCarData(ref dataPacket, offsetToStart, packetLength, new FinalClassificationCarData2024()),
                   2025 => ExtractFinalClassificationSingleCarData(ref dataPacket, offsetToStart, packetLength, new FinalClassificationCarData2025()),
                   2026 => ExtractFinalClassificationSingleCarData(ref dataPacket, offsetToStart, packetLength, new FinalClassificationCarData2026()),
                   _ => throw new InvalidOperationException("Invalid game version!")
               };
    }

    /// <summary>
    /// Extract all data for a single car from final classification data packet. Every game year only adds fields to
    /// the F1 2020 layout, so the data object of the current game version is passed in and filled here
    /// </summary>
    /// <param name="dataPacket">Received data packet</param>
    /// <param name="offsetToStart">Offset to start</param>
    /// <param name="packetLength">Size of received packet</param>
    /// <param name="finalClassData">Final classification data object of the current game version</param>
    /// <returns>Single final classification data</returns>
    private FinalClassificationCarData2020 ExtractFinalClassificationSingleCarData(ref byte dataPacket, int offsetToStart, int packetLength, FinalClassificationCarData2020 finalClassData)
    {
        if (packetLength >= offsetToStart + GetCarDataSize())
        {
            var actOffset = offsetToStart;

            finalClassData.Position = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeUInt8;

            finalClassData.LapsCompleted = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeUInt8;

            finalClassData.GridPosition = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeUInt8;

            finalClassData.Points = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeUInt8;

            finalClassData.PitStops = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeUInt8;

            var resultStatus = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

            finalClassData.ResultStatus = MapResultStatus(resultStatus);

            actOffset += ConstData.TypeUInt8;

            // F1 2025 added the result reason after the result status
            if (GameVersion >= 2025 && finalClassData is FinalClassificationCarData2025 finalClassData2025)
            {
                var resultReason = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

                finalClassData2025.ResultReason = (ResultReason)resultReason + 1;

                actOffset += ConstData.TypeUInt8;
            }

            // F1 2020 sends the best lap time as float seconds, every later year as uint32 milliseconds
            if (GameVersion == 2020)
            {
                var bestLapTime = Unsafe.ReadUnaligned<float>(ref Unsafe.Add(ref dataPacket, actOffset));

                finalClassData.BestLapTimeInMs = (uint)(bestLapTime * 1000);

                actOffset += ConstData.TypeFloat;
            }
            else
            {
                finalClassData.BestLapTimeInMs = Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref dataPacket, actOffset));

                actOffset += ConstData.TypeUInt32;
            }

            finalClassData.TotalRaceTime = Unsafe.ReadUnaligned<double>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeDouble;

            finalClassData.PenaltiesTime = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeUInt8;

            finalClassData.NumPenalties = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeUInt8;

            finalClassData.NumTyreStints = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeUInt8;

            actOffset = ExtractTyreStints(ref dataPacket, actOffset, finalClassData.TyreStintsActual);

            actOffset = ExtractTyreStints(ref dataPacket, actOffset, finalClassData.TyreStintsVisual);

            // F1 2022 added the end laps of the tyre stints
            if (GameVersion >= 2022 && finalClassData is FinalClassificationCarData2022 finalClassData2022)
            {
                ExtractTyreStints(ref dataPacket, actOffset, finalClassData2022.TyreStintsEndLaps);
            }
        }

        return finalClassData;
    }

    /// <summary>
    /// Maps the result status of the current game version
    /// </summary>
    /// <param name="resultStatus">Result status of the game</param>
    /// <returns>Mapped result status</returns>
    private ResultStatus MapResultStatus(byte resultStatus)
    {
        return GameVersion switch
               {
                   2020 or 2021 => ResultStatusMapper.MapResultStatus2021(resultStatus),
                   2022 => ResultStatusMapper.MapResultStatus2022(resultStatus),
                   2023 => ResultStatusMapper.MapResultStatus2023(resultStatus),
                   2024 => ResultStatusMapper.MapResultStatus2024(resultStatus),
                   _ => ResultStatusMapper.MapResultStatus2025(resultStatus)
               };
    }

    /// <summary>
    /// Extract the eight values of a tyre stint array
    /// </summary>
    /// <param name="dataPacket">Received data packet</param>
    /// <param name="actOffset">Current offset</param>
    /// <param name="tyreStints">Tyre stint array to fill</param>
    /// <returns>New offset</returns>
    private int ExtractTyreStints(ref byte dataPacket, int actOffset, ushort[] tyreStints)
    {
        for (var tyreStint = 0; tyreStint < 8; tyreStint++)
        {
            tyreStints[tyreStint] = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

            actOffset += ConstData.TypeUInt8;
        }

        return actOffset;
    }

    #endregion // Private methods
}