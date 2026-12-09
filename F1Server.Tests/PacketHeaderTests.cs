using F1Server.Core.Packets.Data;

namespace F1Server.Tests;

/// <summary>
/// Test of <see cref="PacketHeader"/>
/// </summary>
[TestClass]
public class PacketHeaderTests
{
    #region Methods

    /// <summary>
    /// Test to verify that only the game versions with a known header size are reported as supported
    /// </summary>
    /// <param name="gameVersion">Game version of the header</param>
    /// <param name="expected">Expected result</param>
    [TestMethod]
    [TestCategory("AC2")]
    [DataRow((ushort)0, false)]
    [DataRow((ushort)2018, false)]
    [DataRow((ushort)2019, true)]
    [DataRow((ushort)2026, true)]
    [DataRow((ushort)2027, false)]
    public void PacketHeaderIsSupportedGameVersionMatchesHeaderSizes(ushort gameVersion, bool expected)
    {
        var header = new PacketHeader
                     {
                         GameVersion = gameVersion
                     };

        Assert.AreEqual(expected, header.IsSupportedGameVersion, $"Wrong support result for game version {gameVersion}!");
        Assert.AreEqual(header.HeaderSize > 0, header.IsSupportedGameVersion, $"Support must follow the header size for game version {gameVersion}!");
    }

    #endregion // Methods
}