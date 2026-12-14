using F1Server.Service.Processors;

namespace F1Server.Tests.Processors;

/// <summary>
/// Class to test the sector time converter class
/// </summary>
[TestClass]
public class SectorTimeConverterTests
{
    #region Test methods

    /// <summary>
    /// The largest minute part and millisecond part the game can send are combined without an overflow:
    /// 255 * 60 000 + 65 535 = 15 365 535
    /// </summary>
    [TestMethod]
    [TestCategory("AC7")]
    public void SectorTimeConverterLargestPartsDoNotOverflow()
    {
        var milliseconds = SectorTimeConverter.ToMilliseconds(ushort.MaxValue, byte.MaxValue);

        Assert.AreEqual(15365535u, milliseconds, "The largest minute and millisecond part must be combined without an overflow!");
    }

    #endregion // Test methods
}