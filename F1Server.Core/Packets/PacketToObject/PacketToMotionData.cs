using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using F1Server.Core.Data;
using F1Server.Core.PacketData;
using F1Server.Core.Packets.Data;
using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.PacketToObject;

/// <summary>
/// Class to extract a motion data object from received packet
/// </summary>
internal class PacketToMotionData : PacketToXBase
{
    #region Static methods

    /// <summary>
    /// Reads a float value and moves the offset behind it
    /// </summary>
    /// <param name="dataPacket">Received data packet</param>
    /// <param name="actOffset">Current offset</param>
    /// <returns>Float value</returns>
    private static float ReadFloat(ref byte dataPacket, ref int actOffset)
    {
        var value = Unsafe.ReadUnaligned<float>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeFloat;

        return value;
    }

    /// <summary>
    /// Reads a 16-bit signed value and moves the offset behind it
    /// </summary>
    /// <param name="dataPacket">Received data packet</param>
    /// <param name="actOffset">Current offset</param>
    /// <returns>16-bit signed value</returns>
    private static short ReadInt16(ref byte dataPacket, ref int actOffset)
    {
        var value = Unsafe.ReadUnaligned<short>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeInt16;

        return value;
    }

    /// <summary>
    /// Reads a 16-bit signed normalised vector value and converts it into a float between -1.0 and 1.0
    /// </summary>
    /// <param name="dataPacket">Received data packet</param>
    /// <param name="actOffset">Current offset</param>
    /// <returns>Normalised float value</returns>
    private static float ReadNormalisedVector(ref byte dataPacket, ref int actOffset)
    {
        return ReadInt16(ref dataPacket, ref actOffset) / ConstData.NormalisedVectorDivisor;
    }

    /// <summary>
    /// Reads the values of all four wheels in the packet order rear left, rear right, front left, front right
    /// </summary>
    /// <param name="dataPacket">Received data packet</param>
    /// <param name="actOffset">Current offset</param>
    /// <param name="wheelValues">Wheel values to fill</param>
    private static void ReadWheelValues(ref byte dataPacket, ref int actOffset, WheelValues wheelValues)
    {
        wheelValues.RearLeft = ReadFloat(ref dataPacket, ref actOffset);
        wheelValues.RearRight = ReadFloat(ref dataPacket, ref actOffset);
        wheelValues.FrontLeft = ReadFloat(ref dataPacket, ref actOffset);
        wheelValues.FrontRight = ReadFloat(ref dataPacket, ref actOffset);
    }

    /// <summary>
    /// Extracts the additional player car data which is only part of the motion packet up to F1 2022
    /// </summary>
    /// <param name="dataPacket">Received data packet</param>
    /// <param name="actOffset">Current offset</param>
    /// <param name="motion2021">Motion data with additional player car data</param>
    private static void ExtractPlayerCarData(ref byte dataPacket, ref int actOffset, IMotion2021 motion2021)
    {
        ReadWheelValues(ref dataPacket, ref actOffset, motion2021.SuspensionPosition);
        ReadWheelValues(ref dataPacket, ref actOffset, motion2021.SuspensionVelocity);
        ReadWheelValues(ref dataPacket, ref actOffset, motion2021.SuspensionAcceleration);
        ReadWheelValues(ref dataPacket, ref actOffset, motion2021.WheelSpeed);
        ReadWheelValues(ref dataPacket, ref actOffset, motion2021.WheelSlip);

        motion2021.LocalVelocityX = ReadFloat(ref dataPacket, ref actOffset);
        motion2021.LocalVelocityY = ReadFloat(ref dataPacket, ref actOffset);
        motion2021.LocalVelocityZ = ReadFloat(ref dataPacket, ref actOffset);
        motion2021.AngularVelocityX = ReadFloat(ref dataPacket, ref actOffset);
        motion2021.AngularVelocityY = ReadFloat(ref dataPacket, ref actOffset);
        motion2021.AngularVelocityZ = ReadFloat(ref dataPacket, ref actOffset);
        motion2021.AngularAccelerationX = ReadFloat(ref dataPacket, ref actOffset);
        motion2021.AngularAccelerationY = ReadFloat(ref dataPacket, ref actOffset);
        motion2021.AngularAccelerationZ = ReadFloat(ref dataPacket, ref actOffset);
        motion2021.FrontWheelsAngle = ReadFloat(ref dataPacket, ref actOffset);
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Get motion data from received packet
    /// </summary>
    /// <param name="packetHeader">Header of packet</param>
    /// <param name="dataPacket">Received data packet</param>
    /// <returns>Motion data object, null when the game version is not supported or the packet is too short</returns>
    public object? ExtractMotionData(PacketHeader packetHeader, ReadOnlySpan<byte> dataPacket)
    {
        object? motionObject = null;

        Reset(packetHeader);

        if (dataPacket.Length > 0)
        {
            ref var memRef = ref MemoryMarshal.GetReference(dataPacket);

            MotionData? motionData = GameVersion switch
                                     {
                                         2021 => new MotionData(PacketHeader, new Motion2021()),
                                         2022 => new MotionData(PacketHeader, new Motion2022()),
                                         2023 => new MotionData(PacketHeader, new Motion2023()),
                                         2024 => new MotionData(PacketHeader, new Motion2024()),
                                         2025 => new MotionData(PacketHeader, new Motion2025()),
                                         2026 => new MotionData(PacketHeader, new Motion2026()),
                                         _ => null
                                     };

            if (motionData?.PacketData is not null
                && HasValidPacketLength(dataPacket.Length, GetExpectedPayloadSize()))
            {
                ExtractMotion(ref memRef, HeaderSize, motionData.PacketData);

                motionObject = motionData;
            }
        }

        return motionObject;
    }

    #endregion // Methods

    #region Private methods

    /// <summary>
    /// Returns the expected motion payload size for the current game version
    /// </summary>
    /// <returns>Expected payload size in bytes without the packet header</returns>
    private int GetExpectedPayloadSize()
    {
        return GameVersion switch
               {
                   2021 => ConstData.F12021MotionSize,
                   2022 => ConstData.F12022MotionSize,
                   2023 => ConstData.F12023MotionSize,
                   2024 => ConstData.F12024MotionSize,
                   2025 => ConstData.F12025MotionSize,
                   2026 => ConstData.F12026MotionSize,
                   _ => 0
               };
    }

    /// <summary>
    /// Extracts the motion data of all cars and, up to F1 2022, the additional player car data
    /// </summary>
    /// <param name="dataPacket">Received data packet</param>
    /// <param name="offsetToStart">Offset to start</param>
    /// <param name="motion">Motion data to fill</param>
    private void ExtractMotion(ref byte dataPacket, int offsetToStart, IMotionBase motion)
    {
        var actOffset = offsetToStart;

        foreach (var carMotionData in motion.CarMotionData)
        {
            ExtractCarMotionData(ref dataPacket, ref actOffset, carMotionData);
        }

        if (motion is IMotion2021 motion2021)
        {
            ExtractPlayerCarData(ref dataPacket, ref actOffset, motion2021);
        }
    }

    /// <summary>
    /// Extracts the motion data of a single car
    /// </summary>
    /// <param name="dataPacket">Received data packet</param>
    /// <param name="actOffset">Current offset</param>
    /// <param name="carMotionData">Motion data of the car to fill</param>
    private void ExtractCarMotionData(ref byte dataPacket, ref int actOffset, ICarMotionDataBase carMotionData)
    {
        carMotionData.WorldPositionX = ReadFloat(ref dataPacket, ref actOffset);
        carMotionData.WorldPositionY = ReadFloat(ref dataPacket, ref actOffset);
        carMotionData.WorldPositionZ = ReadFloat(ref dataPacket, ref actOffset);
        carMotionData.WorldVelocityX = ReadFloat(ref dataPacket, ref actOffset);
        carMotionData.WorldVelocityY = ReadFloat(ref dataPacket, ref actOffset);
        carMotionData.WorldVelocityZ = ReadFloat(ref dataPacket, ref actOffset);
        carMotionData.WorldForwardDirX = ReadNormalisedVector(ref dataPacket, ref actOffset);
        carMotionData.WorldForwardDirY = ReadNormalisedVector(ref dataPacket, ref actOffset);
        carMotionData.WorldForwardDirZ = ReadNormalisedVector(ref dataPacket, ref actOffset);
        carMotionData.WorldRightDirX = ReadNormalisedVector(ref dataPacket, ref actOffset);
        carMotionData.WorldRightDirY = ReadNormalisedVector(ref dataPacket, ref actOffset);
        carMotionData.WorldRightDirZ = ReadNormalisedVector(ref dataPacket, ref actOffset);

        // Since F1 2026 the G-force values are quantised into 16-bit signed values to save space for the bigger field
        if (GameVersion >= 2026)
        {
            carMotionData.GForceLateral = ReadInt16(ref dataPacket, ref actOffset) / ConstData.F12026GForceDivisor;
            carMotionData.GForceLongitudinal = ReadInt16(ref dataPacket, ref actOffset) / ConstData.F12026GForceDivisor;
            carMotionData.GForceVertical = ReadInt16(ref dataPacket, ref actOffset) / ConstData.F12026GForceDivisor;
        }
        else
        {
            carMotionData.GForceLateral = ReadFloat(ref dataPacket, ref actOffset);
            carMotionData.GForceLongitudinal = ReadFloat(ref dataPacket, ref actOffset);
            carMotionData.GForceVertical = ReadFloat(ref dataPacket, ref actOffset);
        }

        carMotionData.Yaw = ReadFloat(ref dataPacket, ref actOffset);
        carMotionData.Pitch = ReadFloat(ref dataPacket, ref actOffset);
        carMotionData.Roll = ReadFloat(ref dataPacket, ref actOffset);
    }

    #endregion // Private methods
}