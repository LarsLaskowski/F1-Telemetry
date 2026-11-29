using F1Server.Core.Packets.Data;
using F1Server.Core.Packets.Interfaces;

namespace F1Server.Tests;

/// <summary>
/// Tests for the type hierarchy of the packet data classes, verifying that every game year builds on the previous one
/// instead of repeating its members
/// </summary>
[TestClass]
public class PacketDataHierarchyTests
{
    #region Methods

    /// <summary>
    /// Every game year of a packet data class has to derive directly from the previous game year, or from the shared
    /// abstract base class where the layout of the early game years differs
    /// </summary>
    /// <param name="derivedType">Packet data class of the newer game year</param>
    /// <param name="expectedBaseType">Expected direct base class</param>
    [TestMethod]
    [DataRow(typeof(CarTelemetryData2020), typeof(CarTelemetryData2019))]
    [DataRow(typeof(CarTelemetryData2021), typeof(CarTelemetryData2020))]
    [DataRow(typeof(CarTelemetryData2022), typeof(CarTelemetryData2021))]
    [DataRow(typeof(CarTelemetryData2023), typeof(CarTelemetryData2022))]
    [DataRow(typeof(CarTelemetryData2024), typeof(CarTelemetryData2023))]
    [DataRow(typeof(CarTelemetryData2025), typeof(CarTelemetryData2024))]
    [DataRow(typeof(SessionData2020), typeof(SessionData2019))]
    [DataRow(typeof(SessionData2021), typeof(SessionData2020))]
    [DataRow(typeof(SessionData2022), typeof(SessionData2021))]
    [DataRow(typeof(SessionData2023), typeof(SessionData2022))]
    [DataRow(typeof(FinalClassificationCarData2021), typeof(FinalClassificationCarData2020))]
    [DataRow(typeof(FinalClassificationCarData2022), typeof(FinalClassificationCarData2021))]
    [DataRow(typeof(FinalClassificationCarData2023), typeof(FinalClassificationCarData2022))]
    [DataRow(typeof(FinalClassificationCarData2024), typeof(FinalClassificationCarData2023))]
    [DataRow(typeof(FinalClassificationCarData2025), typeof(FinalClassificationCarData2024))]
    [DataRow(typeof(ParticipantData2024), typeof(ParticipantData2023))]
    [DataRow(typeof(ParticipantData2025), typeof(ParticipantData2024))]
    [DataRow(typeof(SessionHistoryLapData2024), typeof(SessionHistoryLapData2023))]
    [DataRow(typeof(SessionHistoryLapData2025), typeof(SessionHistoryLapData2024))]
    [DataRow(typeof(TimeTrialDataSet2025), typeof(TimeTrialDataSet2024))]
    [DataRow(typeof(LapData2019), typeof(LapDataBase))]
    [DataRow(typeof(LapData2020), typeof(LapDataBase))]
    [DataRow(typeof(LapData2021), typeof(LapDataBase))]
    [DataRow(typeof(LapData2022), typeof(LapData2021))]
    [DataRow(typeof(LapData2023), typeof(LapData2022))]
    [DataRow(typeof(LapData2024), typeof(LapData2023))]
    [DataRow(typeof(LapData2025), typeof(LapData2024))]
    [DataRow(typeof(CarStatusData2019), typeof(CarStatusDataBase))]
    [DataRow(typeof(CarStatusData2020), typeof(CarStatusDataBase))]
    [DataRow(typeof(CarStatusData2021), typeof(CarStatusDataBase))]
    [DataRow(typeof(CarStatusData2022), typeof(CarStatusData2021))]
    [DataRow(typeof(CarStatusData2023), typeof(CarStatusData2022))]
    [DataRow(typeof(CarStatusData2024), typeof(CarStatusData2023))]
    [DataRow(typeof(CarStatusData2025), typeof(CarStatusData2024))]
    [DataRow(typeof(EventDataDetails2023), typeof(EventDataDetails2022))]
    [DataRow(typeof(EventDataDetails2024), typeof(EventDataDetails2023))]
    [DataRow(typeof(EventDataDetails2025), typeof(EventDataDetails2024))]
    public void PacketDataGameYearDerivesFromPreviousGameYear(Type derivedType, Type expectedBaseType)
    {
        var baseType = derivedType.BaseType;

        Assert.AreEqual(expectedBaseType, baseType, $"{derivedType.Name} must derive from {expectedBaseType.Name} instead of repeating its members!");
    }

    /// <summary>
    /// Every game year of the event details interface has to extend the interface of the previous game year
    /// </summary>
    /// <param name="derivedInterface">Event details interface of the newer game year</param>
    /// <param name="expectedBaseInterface">Event details interface of the previous game year</param>
    [TestMethod]
    [DataRow(typeof(IEventDataDetails2023), typeof(IEventDataDetails2022))]
    [DataRow(typeof(IEventDataDetails2024), typeof(IEventDataDetails2023))]
    [DataRow(typeof(IEventDataDetails2025), typeof(IEventDataDetails2024))]
    public void EventDataDetailsInterfaceExtendsPreviousGameYear(Type derivedInterface, Type expectedBaseInterface)
    {
        var interfaces = derivedInterface.GetInterfaces();

        Assert.Contains(expectedBaseInterface, interfaces, $"{derivedInterface.Name} must extend {expectedBaseInterface.Name}!");
    }

    /// <summary>
    /// The F1 2020 session data has to keep the 20 weather forecast samples of its packet layout
    /// </summary>
    [TestMethod]
    public void SessionData2020WeatherForecastSamplesAreCreated()
    {
        var sessionData = new SessionData2020();

        Assert.HasCount(20, sessionData.WeatherForecastSamples, "The F1 2020 session data must offer 20 weather forecast samples!");
    }

    /// <summary>
    /// The F1 2021 session data has to create the 56 weather forecast samples of its packet layout
    /// </summary>
    [TestMethod]
    public void SessionData2021WeatherForecastSamplesAreCreated()
    {
        var sessionData = new SessionData2021();

        Assert.HasCount(56, sessionData.WeatherForecastSamples, "The F1 2021 session data must offer 56 weather forecast samples!");
    }

    /// <summary>
    /// The F1 2023 session data has to keep the 56 weather forecast samples of its packet layout
    /// </summary>
    [TestMethod]
    public void SessionData2023WeatherForecastSamplesAreCreated()
    {
        var sessionData = new SessionData2023();

        Assert.HasCount(56, sessionData.WeatherForecastSamples, "The F1 2023 session data must offer 56 weather forecast samples!");
    }

    /// <summary>
    /// The inherited F1 2019 constructor has to keep creating the marshal zones of the newer game years
    /// </summary>
    [TestMethod]
    public void SessionData2023MarshalZonesAreCreated()
    {
        var sessionData = new SessionData2023();

        Assert.HasCount(21, sessionData.MarshalZones, "The F1 2023 session data must offer 21 marshal zones!");
    }

    /// <summary>
    /// The inherited F1 2022 constructor has to keep creating the tyre stint end laps of the newer game years
    /// </summary>
    [TestMethod]
    public void FinalClassificationCarData2025TyreStintsEndLapsAreCreated()
    {
        var finalClassification = new FinalClassificationCarData2025();

        Assert.HasCount(8, finalClassification.TyreStintsEndLaps, "The F1 2025 final classification must offer eight tyre stint end laps!");
    }

    /// <summary>
    /// The inherited F1 2020 constructor has to keep creating the tyre stints of the newer game years
    /// </summary>
    [TestMethod]
    public void FinalClassificationCarData2025TyreStintsAreCreated()
    {
        var finalClassification = new FinalClassificationCarData2025();

        Assert.HasCount(8, finalClassification.TyreStintsActual, "The F1 2025 final classification must offer eight actual tyre stints!");
    }

    /// <summary>
    /// The lap data of F1 2021 and newer is empty as long as neither a grid position nor a lap time is known
    /// </summary>
    [TestMethod]
    public void LapData2025WithoutGridPositionAndLapTimeIsEmpty()
    {
        var lapData = new LapData2025();

        Assert.IsTrue(lapData.IsEmpty, "F1 2025 lap data without grid position and lap time must be empty!");
    }

    /// <summary>
    /// The lap data of F1 2021 and newer is not empty as soon as a lap time is known
    /// </summary>
    [TestMethod]
    public void LapData2025WithCurrentLapTimeIsNotEmpty()
    {
        var lapData = new LapData2025
                      {
                          CurrentLapTime = 1
                      };

        Assert.IsFalse(lapData.IsEmpty, "F1 2025 lap data with a current lap time must not be empty!");
    }

    /// <summary>
    /// The lap data of F1 2019 is not empty as soon as a distance has been driven
    /// </summary>
    [TestMethod]
    public void LapData2019WithTotalDistanceIsNotEmpty()
    {
        var lapData = new LapData2019
                      {
                          TotalDistance = 1
                      };

        Assert.IsFalse(lapData.IsEmpty, "F1 2019 lap data with a driven distance must not be empty!");
    }

    /// <summary>
    /// The 2025 session layout is unchanged compared to 2024, so the session data has to inherit the 2024 data
    /// </summary>
    [TestMethod]
    public void SessionData2025InheritsSessionData2024()
    {
        Assert.IsInstanceOfType<SessionData2024>(new SessionData2025(), "The F1 2025 session data must inherit the F1 2024 session data!");
    }

    /// <summary>
    /// The 2026 session data has to keep inheriting the 2025 session data
    /// </summary>
    [TestMethod]
    public void SessionData2026InheritsSessionData2025()
    {
        Assert.IsInstanceOfType<SessionData2025>(new SessionData2026(), "The F1 2026 session data must inherit the F1 2025 session data!");
    }

    /// <summary>
    /// The inherited constructor has to keep creating the weekend structure of the 2025 session data
    /// </summary>
    [TestMethod]
    public void SessionData2025WeekendStructureIsCreated()
    {
        var sessionData = new SessionData2025();

        Assert.HasCount(12, sessionData.WeekendStructure, "The weekend structure of the F1 2025 session data must offer twelve sessions!");
    }

    /// <summary>
    /// The inherited constructor has to keep creating the 2025 number of weather forecast samples
    /// </summary>
    [TestMethod]
    public void SessionData2025WeatherForecastSamplesAreCreated()
    {
        var sessionData = new SessionData2025();

        Assert.HasCount(64, sessionData.WeatherForecastSamples, "The F1 2025 session data must offer 64 weather forecast samples!");
    }

    /// <summary>
    /// The 2025 time trial data set interface describes a single data set, so it has to derive from the data set base
    /// interface and not from the container interface
    /// </summary>
    [TestMethod]
    public void TimeTrialDataSet2025InterfaceDerivesFromDataSetBase()
    {
        var dataSetInterfaces = typeof(ITimeTrialDataSet2025).GetInterfaces();

        Assert.Contains(typeof(ITimeTrialDataSetBase), dataSetInterfaces, "The F1 2025 time trial data set interface must derive from the data set base interface!");
        Assert.DoesNotContain(typeof(ITimeTrialDataBase), dataSetInterfaces, "The F1 2025 time trial data set interface must not derive from the time trial container interface!");
    }

    /// <summary>
    /// The 2025 time trial data set has to implement the interface of its game year
    /// </summary>
    [TestMethod]
    public void TimeTrialDataSet2025ImplementsGameYearInterface()
    {
        Assert.IsInstanceOfType<ITimeTrialDataSet2025>(new TimeTrialDataSet2025(), "The F1 2025 time trial data set must implement the F1 2025 data set interface!");
    }

    /// <summary>
    /// The 2026 time trial data set has to implement the interface of its game year
    /// </summary>
    [TestMethod]
    public void TimeTrialDataSet2026ImplementsGameYearInterface()
    {
        Assert.IsInstanceOfType<ITimeTrialDataSet2026>(new TimeTrialDataSet2026(), "The F1 2026 time trial data set must implement the F1 2026 data set interface!");
    }

    #endregion // Methods
}