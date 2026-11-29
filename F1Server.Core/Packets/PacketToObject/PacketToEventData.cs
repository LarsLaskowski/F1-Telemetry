using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

using F1Server.Core.Data;
using F1Server.Core.Enumerations;
using F1Server.Core.PacketData;
using F1Server.Core.Packets.Data;
using F1Server.Core.Packets.Interfaces;

namespace F1Server.Core.Packets.PacketToObject;

/// <summary>
/// Class to extract event information from event packet
/// </summary>
internal class PacketToEventData : PacketToXBase
{
    #region Methods

    /// <summary>
    /// Get event data from received data packet
    /// </summary>
    /// <param name="packetHeader">Header of packet</param>
    /// <param name="dataPacket">Received data</param>
    /// <returns>Object</returns>
    public object? ExtractEventData(PacketHeader packetHeader, ReadOnlySpan<byte> dataPacket)
    {
        object? eventDataObject = null;

        Reset(packetHeader);

        if (dataPacket.Length > 0)
        {
            ref var memRef = ref MemoryMarshal.GetReference(dataPacket);

            PacketDataBase<IEventDataBase>? packetDataBase = GameVersion switch
                                                             {
                                                                 2019 => new EventData(PacketHeader, new EventData2019()),
                                                                 2020 => new EventData(PacketHeader, new EventData2020()),
                                                                 2021 => new EventData(PacketHeader, new EventData2021()),
                                                                 2022 => new EventData(PacketHeader, new EventData2022()),
                                                                 2023 => new EventData(PacketHeader, new EventData2023()),
                                                                 2024 => new EventData(PacketHeader, new EventData2024()),
                                                                 2025 => new EventData(PacketHeader, new EventData2025()),
                                                                 2026 => new EventData(PacketHeader, new EventData2026()),
                                                                 _ => null
                                                             };

            if (packetDataBase is not null
                && HasValidPacketLength(dataPacket.Length, GetExpectedPayloadSize())
                && ExtractEventData(ref memRef, HeaderSize, dataPacket.Length, packetDataBase.PacketData))
            {
                eventDataObject = packetDataBase;
            }
        }

        return eventDataObject;
    }

    #endregion // Methods

    #region Private methods

    /// <summary>
    /// Returns the expected event payload size for the current game version
    /// </summary>
    /// <returns>Expected payload size in bytes without the packet header</returns>
    private int GetExpectedPayloadSize()
    {
        return GameVersion switch
               {
                   2019 => ConstData.F12019EventSize,
                   2020 => ConstData.F12020EventSize,
                   2021 => ConstData.F12021EventSize,
                   2022 => ConstData.F12022EventSize,
                   2023 => ConstData.F12023EventSize,
                   2024 => ConstData.F12024EventSize,
                   2025 => ConstData.F12025EventSize,
                   2026 => ConstData.F12026EventSize,
                   _ => 0
               };
    }

    /// <summary>
    /// Converts received data to a event object
    /// </summary>
    /// <param name="dataPacket">Received data</param>
    /// <param name="offsetToStart">Offset to start</param>
    /// <param name="packetLength">Size of received packet</param>
    /// <param name="eventData">Object for details</param>
    /// <returns>Event data object</returns>
    private bool ExtractEventData(ref byte dataPacket, int offsetToStart, int packetLength, IEventDataBase? eventData)
    {
        var retValue = false;
        var actOffset = offsetToStart;

        if (packetLength >= offsetToStart && eventData is not null)
        {
            try
            {
                var eventCodeSpan = MemoryMarshal.CreateReadOnlySpan<byte>(ref Unsafe.Add(ref dataPacket, offsetToStart), ConstData.EventCodeLength);

                eventData.EventCode = Encoding.ASCII.GetString(eventCodeSpan).Trim('\0');

                actOffset += 4;

                // For all versions identically
                ExtractEventData2019(ref dataPacket, actOffset, eventData);

                retValue = GameVersion switch
                           {
                               2020 => ExtractEventData2020(ref dataPacket, actOffset, eventData),
                               2021 => ExtractEventData2021(ref dataPacket, actOffset, eventData),
                               2022 or 2023 or 2024 or 2025 or 2026 => ExtractEventDataSince2022(ref dataPacket, actOffset, eventData),
                               _ => true
                           };
            }
            catch (Exception ex)
            {
                LastError = ex.ToString();
            }
        }

        return retValue;
    }

    /// <summary>
    /// Extract event data from packet, no changes since 2019
    /// </summary>
    /// <param name="dataPacket">Received packet</param>
    /// <param name="actOffset">Current offset</param>
    /// <param name="eventData">Event data</param>
    private void ExtractEventData2019(ref byte dataPacket, int actOffset, IEventDataBase eventData)
    {
        if (eventData.EventDetails is EventDataDetails2019 eventDetailsData)
        {
            switch (eventData.EventCode)
            {
                case EventCodes.FastestLap:
                    {
                        eventDetailsData.EventType = EventType.FastestLap;
                        eventDetailsData.VehicleIndex = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

                        actOffset += ConstData.TypeUInt8;

                        eventDetailsData.FastestLap = Unsafe.ReadUnaligned<float>(ref Unsafe.Add(ref dataPacket, actOffset));
                    }
                    break;

                case EventCodes.Retirement:
                    {
                        eventDetailsData.EventType = EventType.Retirement;
                        eventDetailsData.VehicleIndex = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));
                    }
                    break;

                case EventCodes.TeamMateInPits:
                    {
                        eventDetailsData.EventType = EventType.TeamMateInPit;
                        eventDetailsData.VehicleIndex = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));
                    }
                    break;

                case EventCodes.RaceWinner:
                    {
                        eventDetailsData.EventType = EventType.RaceWinner;
                        eventDetailsData.VehicleIndex = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));
                    }
                    break;
            }
        }
    }

    /// <summary>
    /// Extract F1 2020 relevant event data
    /// </summary>
    /// <param name="dataPacket">Received packet</param>
    /// <param name="actOffset">Current offset</param>
    /// <param name="eventData">Event data</param>
    /// <returns>Status</returns>
    private bool ExtractEventData2020(ref byte dataPacket, int actOffset, IEventDataBase eventData)
    {
        var retValue = false;

        if (eventData.EventDetails is EventDataDetails2020 eventDetailsData)
        {
            if (eventData.EventCode == EventCodes.PenaltyIssued)
            {
                eventDetailsData.EventType = EventType.Penalty;

                ushort penaltyType = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

                // First value of game is zero based, enumeration zero value is a default value, corresponding type is one for first value and so on
                penaltyType += 1;

                eventDetailsData.PenaltyType = (PenaltyType)penaltyType;

                actOffset += ConstData.TypeUInt8;

                ushort infringementType = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

                // First value of game is zero based, enumeration zero value is a default value, corresponding type is one for first value and so on
                infringementType += 1;

                // In F1 2022 two values are inserted and not appended
                if (infringementType >= 41)
                {
                    // InfringementType.FormationLapParking (41) was inserted in F1 2022
                    infringementType += 1;
                }

                if (infringementType >= 50)
                {
                    // InfringementType.ParcFermeChange (50) was inserted in F1 2022
                    infringementType += 1;
                }

                eventDetailsData.PenaltyInfringementType = (InfringementType)infringementType;

                actOffset += ConstData.TypeUInt8;

                eventDetailsData.VehicleIndex = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

                actOffset += ConstData.TypeUInt8;

                eventDetailsData.PenaltyOtherVehicleIndex = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

                actOffset += ConstData.TypeUInt8;

                eventDetailsData.PenaltyTimeGained = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

                actOffset += ConstData.TypeUInt8;

                eventDetailsData.PenaltyLapNumber = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

                actOffset += ConstData.TypeUInt8;

                eventDetailsData.PenaltyPlacesGained = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));
            }

            if (eventData.EventCode == EventCodes.SpeedTrapTriggered)
            {
                eventDetailsData.EventType = EventType.SpeedTrap;
                eventDetailsData.VehicleIndex = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

                actOffset += ConstData.TypeUInt8;

                eventDetailsData.TopSpeed = Unsafe.ReadUnaligned<float>(ref Unsafe.Add(ref dataPacket, actOffset));
            }

            retValue = true;
        }

        return retValue;
    }

    /// <summary>
    /// Extract F1 2021 relevant event data
    /// </summary>
    /// <param name="dataPacket">Received packet</param>
    /// <param name="actOffset">Current offset</param>
    /// <param name="eventData">Event data</param>
    /// <returns>Status</returns>
    private bool ExtractEventData2021(ref byte dataPacket, int actOffset, IEventDataBase eventData)
    {
        var retValue = false;

        if (eventData.EventDetails is EventDataDetails2021 eventDetails21Data)
        {
            switch (eventData.EventCode)
            {
                case EventCodes.PenaltyIssued:
                    {
                        eventDetails21Data.EventType = EventType.Penalty;

                        ExtractPenalty2021(ref dataPacket, actOffset, eventDetails21Data);
                    }
                    break;

                case EventCodes.SpeedTrapTriggered:
                    {
                        eventDetails21Data.EventType = EventType.SpeedTrap;
                        eventDetails21Data.VehicleIndex = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

                        actOffset += ConstData.TypeUInt8;

                        eventDetails21Data.TopSpeed = Unsafe.ReadUnaligned<float>(ref Unsafe.Add(ref dataPacket, actOffset));

                        actOffset += ConstData.TypeFloat;

                        eventDetails21Data.IsTopSpeedOverallFastestInSession = Unsafe.ReadUnaligned<bool>(ref Unsafe.Add(ref dataPacket, actOffset));

                        actOffset += ConstData.TypeUInt8;

                        eventDetails21Data.IsTopSpeedDriverFastestInSession = Unsafe.ReadUnaligned<bool>(ref Unsafe.Add(ref dataPacket, actOffset));
                    }
                    break;

                case EventCodes.StartLights:
                    {
                        eventDetails21Data.EventType = EventType.StartLights;
                        eventDetails21Data.StartLightsNumbers = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));
                    }
                    break;

                case EventCodes.DriveThroughServed:
                    {
                        eventDetails21Data.EventType = EventType.DriveThroughPenaltyServed;
                        eventDetails21Data.VehicleIndex = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));
                    }
                    break;

                case EventCodes.StopGoServed:
                    {
                        eventDetails21Data.EventType = EventType.StopAndGoPenaltyServed;
                        eventDetails21Data.VehicleIndex = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));
                    }
                    break;

                case EventCodes.Flashback:
                    {
                        eventDetails21Data.EventType = EventType.Flashback;
                        eventDetails21Data.FlashbackFrame = Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref dataPacket, actOffset));

                        actOffset += ConstData.TypeUInt32;

                        eventDetails21Data.FlashbackSessionTime = Unsafe.ReadUnaligned<float>(ref Unsafe.Add(ref dataPacket, actOffset));
                    }
                    break;

                case EventCodes.ButtonStatus:
                    {
                        eventDetails21Data.EventType = EventType.Buttons;
                        eventDetails21Data.ButtonsTriggered = Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref dataPacket, actOffset));
                    }
                    break;
            }

            retValue = true;
        }

        return retValue;
    }

    /// <summary>
    /// Extract the event data of F1 2022 and newer. Every later game year only adds events and fields to the F1 2022
    /// event details, so the events added by a later game year are handed down to the extraction of that year
    /// </summary>
    /// <param name="dataPacket">Received packet</param>
    /// <param name="actOffset">Current offset</param>
    /// <param name="eventData">Event data</param>
    /// <returns>Status</returns>
    private bool ExtractEventDataSince2022(ref byte dataPacket, int actOffset, IEventDataBase eventData)
    {
        var retValue = false;

        if (eventData.EventDetails is EventDataDetails2022 eventDetailsData)
        {
            switch (eventData.EventCode)
            {
                case EventCodes.PenaltyIssued:
                    {
                        eventDetailsData.EventType = EventType.Penalty;

                        ExtractPenaltySince2022(ref dataPacket, actOffset, eventDetailsData);
                    }
                    break;

                case EventCodes.SpeedTrapTriggered:
                    {
                        eventDetailsData.EventType = EventType.SpeedTrap;

                        ExtractSpeedTrapSince2022(ref dataPacket, actOffset, eventDetailsData);
                    }
                    break;

                case EventCodes.StartLights:
                    {
                        eventDetailsData.EventType = EventType.StartLights;

                        eventDetailsData.StartLightsNumbers = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));
                    }
                    break;

                case EventCodes.DriveThroughServed:
                    {
                        eventDetailsData.EventType = EventType.DriveThroughPenaltyServed;
                        eventDetailsData.VehicleIndex = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));
                    }
                    break;

                case EventCodes.StopGoServed:
                    {
                        eventDetailsData.EventType = EventType.StopAndGoPenaltyServed;
                        eventDetailsData.VehicleIndex = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

                        // F1 2025 added the duration of the stop-and-go penalty
                        if (GameVersion >= 2025 && eventDetailsData is EventDataDetails2025 eventDetails2025)
                        {
                            actOffset += ConstData.TypeUInt8;

                            eventDetails2025.StopAndGoPenaltyTime = Unsafe.ReadUnaligned<float>(ref Unsafe.Add(ref dataPacket, actOffset));
                        }
                    }
                    break;

                case EventCodes.Flashback:
                    {
                        eventDetailsData.EventType = EventType.Flashback;
                        eventDetailsData.FlashbackFrame = Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref dataPacket, actOffset));

                        actOffset += ConstData.TypeUInt32;

                        eventDetailsData.FlashbackSessionTime = Unsafe.ReadUnaligned<float>(ref Unsafe.Add(ref dataPacket, actOffset));
                    }
                    break;

                case EventCodes.ButtonStatus:
                    {
                        eventDetailsData.EventType = EventType.Buttons;
                        eventDetailsData.ButtonsTriggered = Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref dataPacket, actOffset));
                    }
                    break;

                default:
                    {
                        if (GameVersion >= 2023 && eventDetailsData is EventDataDetails2023 eventDetails2023)
                        {
                            ExtractEventDataSince2023(ref dataPacket, actOffset, eventData.EventCode, eventDetails2023);
                        }
                    }
                    break;
            }

            retValue = true;
        }

        return retValue;
    }

    /// <summary>
    /// Extract the events which were added in F1 2023
    /// </summary>
    /// <param name="dataPacket">Received packet</param>
    /// <param name="actOffset">Current offset</param>
    /// <param name="eventCode">Code of the event</param>
    /// <param name="eventDetailsData">Event details</param>
    private void ExtractEventDataSince2023(ref byte dataPacket, int actOffset, string eventCode, EventDataDetails2023 eventDetailsData)
    {
        switch (eventCode)
        {
            case EventCodes.RedFlag:
                {
                    eventDetailsData.EventType = EventType.RedFlag;
                    eventDetailsData.IsRedFlag = true;
                }
                break;

            case EventCodes.Overtake:
                {
                    eventDetailsData.EventType = EventType.Overtake;
                    eventDetailsData.OvertakingVehicleIndex = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

                    actOffset += ConstData.TypeUInt8;

                    eventDetailsData.BeingOvertakenVehicleIndex = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));
                }
                break;

            default:
                {
                    if (GameVersion >= 2024 && eventDetailsData is EventDataDetails2024 eventDetails2024)
                    {
                        ExtractEventDataSince2024(ref dataPacket, actOffset, eventCode, eventDetails2024);
                    }
                }
                break;
        }
    }

    /// <summary>
    /// Extract the events which were added in F1 2024
    /// </summary>
    /// <param name="dataPacket">Received packet</param>
    /// <param name="actOffset">Current offset</param>
    /// <param name="eventCode">Code of the event</param>
    /// <param name="eventDetailsData">Event details</param>
    private void ExtractEventDataSince2024(ref byte dataPacket, int actOffset, string eventCode, EventDataDetails2024 eventDetailsData)
    {
        switch (eventCode)
        {
            case EventCodes.SafetyCar:
                {
                    eventDetailsData.EventType = EventType.SafetyCar;

                    var safetyCarType = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

                    eventDetailsData.SafetyCarType = (SafetyCarStatus)safetyCarType;

                    actOffset += ConstData.TypeUInt8;

                    var eventType = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

                    // First value of game is zero based, enumeration zero value is a default value, corresponding type is one for first value and so on
                    eventType += 1;

                    eventDetailsData.SafetyCarEvent = (SafetyCarEventType)eventType;
                }
                break;

            case EventCodes.Collision:
                {
                    eventDetailsData.EventType = EventType.Collision;
                    eventDetailsData.CollisionVehicleIndex1 = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

                    actOffset += ConstData.TypeUInt8;

                    eventDetailsData.CollisionVehicleIndex2 = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));
                }
                break;

            default:
                {
                    if (GameVersion >= 2025 && eventDetailsData is EventDataDetails2025 eventDetails2025)
                    {
                        ExtractEventDataSince2025(ref dataPacket, actOffset, eventCode, eventDetails2025);
                    }
                }
                break;
        }
    }

    /// <summary>
    /// Extract the events which were added in F1 2025
    /// </summary>
    /// <param name="dataPacket">Received packet</param>
    /// <param name="actOffset">Current offset</param>
    /// <param name="eventCode">Code of the event</param>
    /// <param name="eventDetailsData">Event details</param>
    private void ExtractEventDataSince2025(ref byte dataPacket, int actOffset, string eventCode, EventDataDetails2025 eventDetailsData)
    {
        switch (eventCode)
        {
            case EventCodes.Retirement:
                {
                    eventDetailsData.EventType = EventType.Retirement;

                    actOffset += ConstData.TypeUInt8;

                    var retirementReason = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

                    eventDetailsData.RetirementReason = (ResultReason)retirementReason + 1;
                }
                break;

            case EventCodes.DRSDisabled:
                {
                    eventDetailsData.EventType = EventType.DrsDisabled;

                    var drsDisabledReason = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

                    eventDetailsData.DrsDisabledReason = (DrsDisabledReason)drsDisabledReason + 1;
                }
                break;
        }
    }

    /// <summary>
    /// Extract penalty data from F1 2021
    /// </summary>
    /// <param name="dataPacket">Data packet</param>
    /// <param name="actOffset">Current offset</param>
    /// <param name="eventDetails21Data">Eventdata</param>
    private void ExtractPenalty2021(ref byte dataPacket, int actOffset, EventDataDetails2021 eventDetails21Data)
    {
        ushort penaltyType = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        // First value of game is zero based, enumeration zero value is a default value, corresponding type is one for first value and so on
        penaltyType += 1;

        eventDetails21Data.PenaltyType = (PenaltyType)penaltyType;

        actOffset += ConstData.TypeUInt8;

        ushort infringementType = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        // First value of game is zero based, enumeration zero value is a default value, corresponding type is one for first value and so on
        infringementType += 1;

        // In F1 2022 two values are inserted and not appended
        if (infringementType >= 41)
        {
            // InfringementType.FormationLapParking (41) was inserted in F1 2022
            infringementType += 1;
        }

        if (infringementType >= 50)
        {
            // InfringementType.ParcFermeChange (50) was inserted in F1 2022
            infringementType += 1;
        }

        eventDetails21Data.PenaltyInfringementType = (InfringementType)infringementType;

        actOffset += ConstData.TypeUInt8;

        eventDetails21Data.VehicleIndex = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt8;

        eventDetails21Data.PenaltyOtherVehicleIndex = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt8;

        eventDetails21Data.PenaltyTimeGained = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt8;

        eventDetails21Data.PenaltyLapNumber = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt8;

        eventDetails21Data.PenaltyPlacesGained = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));
    }

    /// <summary>
    /// Extract penalty data of F1 2022 and newer
    /// </summary>
    /// <param name="dataPacket">Data packet</param>
    /// <param name="actOffset">Current offset</param>
    /// <param name="eventDetailsData">Eventdata</param>
    private void ExtractPenaltySince2022(ref byte dataPacket, int actOffset, EventDataDetails2022 eventDetailsData)
    {
        ushort penaltyType = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        // First value of game is zero based, enumeration zero value is a default value, corresponding type is one for first value and so on
        penaltyType += 1;

        eventDetailsData.PenaltyType = (PenaltyType)penaltyType;

        actOffset += ConstData.TypeUInt8;

        ushort infringementType = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        // First value of game is zero based, enumeration zero value is a default value, corresponding type is one for first value and so on
        infringementType += 1;

        eventDetailsData.PenaltyInfringementType = (InfringementType)infringementType;

        actOffset += ConstData.TypeUInt8;

        eventDetailsData.VehicleIndex = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt8;

        eventDetailsData.PenaltyOtherVehicleIndex = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt8;

        eventDetailsData.PenaltyTimeGained = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt8;

        eventDetailsData.PenaltyLapNumber = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt8;

        eventDetailsData.PenaltyPlacesGained = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));
    }

    /// <summary>
    /// Extract Speed trap data of F1 2022 and newer
    /// </summary>
    /// <param name="dataPacket">Data packet</param>
    /// <param name="actOffset">Current offset</param>
    /// <param name="eventDetailsData">Eventdata</param>
    private void ExtractSpeedTrapSince2022(ref byte dataPacket, int actOffset, EventDataDetails2022 eventDetailsData)
    {
        eventDetailsData.VehicleIndex = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt8;

        eventDetailsData.TopSpeed = Unsafe.ReadUnaligned<float>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeFloat;

        eventDetailsData.IsOverallFastestInSession = Unsafe.ReadUnaligned<bool>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt8;

        eventDetailsData.IsDriverFastestInSession = Unsafe.ReadUnaligned<bool>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt8;

        eventDetailsData.FastestVehicleIndexInSession = Unsafe.ReadUnaligned<byte>(ref Unsafe.Add(ref dataPacket, actOffset));

        actOffset += ConstData.TypeUInt8;

        eventDetailsData.FastestSpeedInSession = Unsafe.ReadUnaligned<float>(ref Unsafe.Add(ref dataPacket, actOffset));
    }

    #endregion // Private methods
}