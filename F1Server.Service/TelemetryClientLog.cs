using F1Server.Core.Enumerations;

using Microsoft.Extensions.Logging;

namespace F1Server.Service;

/// <summary>
/// Source-generated, high performance logger extension methods used by <see cref="TelemetryClient"/>
/// </summary>
internal static partial class TelemetryClientLog
{
    #region Methods

    /// <summary>
    /// Logs a warning that web hosting was requested but no implementation is registered
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="interface">Name of the missing interface</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "Web hosting was requested, but no implementation of {Interface} is registered!")]
    public static partial void WebHostingNotRegistered(this ILogger logger, string @interface);

    /// <summary>
    /// Logs an error while starting to receive packets
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that occurred</param>
    [LoggerMessage(EventId = 2, Level = LogLevel.Error, Message = "Error starting receiving packets!")]
    public static partial void ErrorStartingReceiving(this ILogger logger, Exception exception);

    /// <summary>
    /// Logs the length of a received TCP replay packet
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="length">Length of the packet in bytes</param>
    [LoggerMessage(EventId = 3, Level = LogLevel.Trace, Message = "Received TCP packet with length: {Length}")]
    public static partial void ReceivedTcpPacket(this ILogger logger, int length);

    /// <summary>
    /// Logs an error while initializing the database connection
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that occurred</param>
    [LoggerMessage(EventId = 4, Level = LogLevel.Error, Message = "Error initializing database connection!")]
    public static partial void ErrorInitializingDatabase(this ILogger logger, Exception exception);

    /// <summary>
    /// Logs an error while loading the cache data from the database
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that occurred</param>
    [LoggerMessage(EventId = 5, Level = LogLevel.Error, Message = "Error loading cache data from database!")]
    public static partial void ErrorLoadingCacheData(this ILogger logger, Exception exception);

    /// <summary>
    /// Logs that the UDP client or its endpoint was not initialized while receiving
    /// </summary>
    /// <param name="logger">Logger instance</param>
    [LoggerMessage(EventId = 6, Level = LogLevel.Error, Message = "Error receiving UDP packet: UDP client or endpoint is not initialized!")]
    public static partial void UdpClientNotInitialized(this ILogger logger);

    /// <summary>
    /// Logs the length of a received UDP packet
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="length">Length of the packet in bytes</param>
    [LoggerMessage(EventId = 7, Level = LogLevel.Trace, Message = "Received packet with length: {Length}")]
    public static partial void ReceivedUdpPacket(this ILogger logger, int length);

    /// <summary>
    /// Logs an error while receiving a UDP packet
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that occurred</param>
    [LoggerMessage(EventId = 8, Level = LogLevel.Error, Message = "Error receiving UDP packet!")]
    public static partial void ErrorReceivingUdpPacket(this ILogger logger, Exception exception);

    /// <summary>
    /// Logs that the UDP client was disposed and receiving stopped
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that occurred</param>
    [LoggerMessage(EventId = 9, Level = LogLevel.Debug, Message = "UDP client was disposed, stopped receiving packets")]
    public static partial void UdpClientDisposed(this ILogger logger, Exception exception);

    /// <summary>
    /// Logs a packet that is about to be processed
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="packetId">Packet number</param>
    /// <param name="packetType">Packet type</param>
    /// <param name="sessionId">Session identifier of the packet</param>
    [LoggerMessage(EventId = 10, Level = LogLevel.Trace, Message = "Processing packet with id: {PacketId}, type: {PacketType}, session id: {SessionId}")]
    public static partial void ProcessingPacket(this ILogger logger, ulong packetId, PacketTypes? packetType, ulong? sessionId);

    /// <summary>
    /// Logs a packet without session identifier that is assigned the last known session identifier
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="packetType">Packet type</param>
    /// <param name="sessionId">Session identifier that was assigned</param>
    [LoggerMessage(EventId = 11, Level = LogLevel.Warning, Message = "Packet (type: {PacketType}) without session id, using last session id: {SessionId}")]
    public static partial void PacketWithoutSessionId(this ILogger logger, PacketTypes? packetType, ulong sessionId);

    /// <summary>
    /// Logs an error reported by the packet processor
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="error">Error message of the packet processor</param>
    [LoggerMessage(EventId = 12, Level = LogLevel.Error, Message = "Error processing packet: {Error}")]
    public static partial void PacketProcessingFailed(this ILogger logger, string? error);

    /// <summary>
    /// Logs an error while writing packet data to a file
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that occurred</param>
    [LoggerMessage(EventId = 13, Level = LogLevel.Error, Message = "Error writing packet data to file!")]
    public static partial void ErrorWritingPacketToFile(this ILogger logger, Exception exception);

    /// <summary>
    /// Logs an error while processing the packet queue
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that occurred</param>
    [LoggerMessage(EventId = 14, Level = LogLevel.Error, Message = "Error processing packet queue!")]
    public static partial void ErrorProcessingPacketQueue(this ILogger logger, Exception exception);

    /// <summary>
    /// Logs a replay connection that was closed unexpectedly
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that occurred</param>
    [LoggerMessage(EventId = 15, Level = LogLevel.Warning, Message = "Replay connection closed unexpectedly!")]
    public static partial void ReplayConnectionClosed(this ILogger logger, Exception exception);

    /// <summary>
    /// Logs an error while processing the logging packet queue
    /// </summary>
    /// <param name="logger">Logger instance</param>
    /// <param name="exception">Exception that occurred</param>
    [LoggerMessage(EventId = 16, Level = LogLevel.Error, Message = "Error processing logging packet queue!")]
    public static partial void ErrorProcessingLoggingQueue(this ILogger logger, Exception exception);

    #endregion // Methods
}