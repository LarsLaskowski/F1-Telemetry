using System.Buffers.Binary;
using System.Text;

using F1Server.Core.Data;
using F1Server.Core.Packets.Data;

namespace F1Server.Tests.Data;

/// <summary>
/// Writes the fields of a synthetic or modified packet little-endian in spec field order, so a converter test can
/// build the exact bytes it expects to be decoded
/// </summary>
internal sealed class SyntheticPacketWriter
{
    #region Fields

    /// <summary>
    /// Size of the packet header in bytes
    /// </summary>
    private readonly int _headerSize;

    /// <summary>
    /// Offset of the next write within the packet content
    /// </summary>
    private int _position;

    #endregion // Fields

    #region Constructors

    /// <summary>
    /// Creates a zeroed packet that carries only the game version
    /// </summary>
    /// <param name="gameVersion">Game version written to the first two bytes</param>
    /// <param name="headerSize">Size of the packet header in bytes</param>
    /// <param name="payloadSize">Size of the packet payload in bytes</param>
    public SyntheticPacketWriter(int gameVersion, int headerSize, int payloadSize)
    {
        _headerSize = headerSize;
        _position = headerSize;

        Content = new byte[headerSize + payloadSize];

        BinaryPrimitives.WriteUInt16LittleEndian(Content, (ushort)gameVersion);
    }

    /// <summary>
    /// Creates a writer on a copy of a recorded packet
    /// </summary>
    /// <param name="packetContent">Content of the recorded packet</param>
    /// <param name="headerSize">Size of the packet header in bytes</param>
    public SyntheticPacketWriter(byte[] packetContent, int headerSize)
    {
        _headerSize = headerSize;
        _position = headerSize;

        Content = [.. packetContent];
    }

    #endregion // Constructors

    #region Properties

    /// <summary>
    /// Content of the packet
    /// </summary>
    public byte[] Content { get; }

    #endregion // Properties

    #region Methods

    /// <summary>
    /// Parses the header of the content through <see cref="ReceivedPacketData"/>
    /// </summary>
    /// <returns>Parsed packet header</returns>
    public PacketHeader CreatePacketHeader()
    {
        var receivedData = new ReceivedPacketData();

        receivedData.SetRawData(Content);

        Assert.IsNotNull(receivedData.PacketHeader, "Synthetic packet header could not be created!");

        return receivedData.PacketHeader;
    }

    /// <summary>
    /// Moves the write position
    /// </summary>
    /// <param name="payloadOffset">Offset from the start of the payload</param>
    public void MoveTo(int payloadOffset)
    {
        _position = _headerSize + payloadOffset;
    }

    /// <summary>
    /// Writes one byte
    /// </summary>
    /// <param name="value">Value to write</param>
    public void WriteByte(byte value)
    {
        Content[_position] = value;

        _position += sizeof(byte);
    }

    /// <summary>
    /// Writes an unsigned 16-bit value
    /// </summary>
    /// <param name="value">Value to write</param>
    public void WriteUInt16(ushort value)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(Content.AsSpan(_position), value);

        _position += sizeof(ushort);
    }

    /// <summary>
    /// Writes an unsigned 32-bit value
    /// </summary>
    /// <param name="value">Value to write</param>
    public void WriteUInt32(uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(Content.AsSpan(_position), value);

        _position += sizeof(uint);
    }

    /// <summary>
    /// Writes a 32-bit floating point value
    /// </summary>
    /// <param name="value">Value to write</param>
    public void WriteFloat(float value)
    {
        BinaryPrimitives.WriteSingleLittleEndian(Content.AsSpan(_position), value);

        _position += sizeof(float);
    }

    /// <summary>
    /// Writes a 64-bit floating point value
    /// </summary>
    /// <param name="value">Value to write</param>
    public void WriteDouble(double value)
    {
        BinaryPrimitives.WriteDoubleLittleEndian(Content.AsSpan(_position), value);

        _position += sizeof(double);
    }

    /// <summary>
    /// Writes the ASCII bytes of a text
    /// </summary>
    /// <param name="value">Text to write</param>
    public void WriteAscii(string value)
    {
        _position += Encoding.ASCII.GetBytes(value, Content.AsSpan(_position));
    }

    #endregion // Methods
}