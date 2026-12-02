using F1Server.Shared;

namespace F1Server.Tests.Shared;

/// <summary>
/// Class to test the pacing of a replay at the session time of the packets
/// </summary>
[TestClass]
public class RealTimePacerTests
{
    #region Fields

    /// <summary>
    /// Current value of the test clock in seconds
    /// </summary>
    private double _now;

    #endregion // Fields

    #region Methods

    /// <summary>
    /// Verifies that the first packet is sent immediately
    /// </summary>
    [TestMethod]
    public void GetDelayFirstPacketReturnsZero()
    {
        var pacer = CreatePacer();

        var delay = pacer.GetDelay(10.0F);

        Assert.AreEqual(TimeSpan.Zero, delay, "The first packet must start the pace without waiting!");
    }

    /// <summary>
    /// Verifies that a later packet waits for the remaining difference of the session time
    /// </summary>
    [TestMethod]
    public void GetDelayLaterSessionTimeReturnsRemainingTime()
    {
        var pacer = CreatePacer();

        pacer.GetDelay(10.0F);

        _now = 0.5D;

        var delay = pacer.GetDelay(11.0F);

        Assert.AreEqual(TimeSpan.FromSeconds(0.5D), delay, "The packet must be sent one session second after the first packet!");
    }

    /// <summary>
    /// Verifies that a packet that is already due is sent immediately
    /// </summary>
    [TestMethod]
    public void GetDelayElapsedSessionTimeReturnsZero()
    {
        var pacer = CreatePacer();

        pacer.GetDelay(10.0F);

        _now = 2.0D;

        var delay = pacer.GetDelay(11.0F);

        Assert.AreEqual(TimeSpan.Zero, delay, "A packet that is already due must not wait!");
    }

    /// <summary>
    /// Verifies that a session time going back (a new session) starts a new pace
    /// </summary>
    [TestMethod]
    public void GetDelayAfterRewindPacesNewSession()
    {
        var pacer = CreatePacer();

        pacer.GetDelay(100.0F);
        pacer.GetDelay(10.0F);

        var delay = pacer.GetDelay(11.0F);

        Assert.AreEqual(TimeSpan.FromSeconds(1.0D), delay, "The pace must start again with the first packet of the new session!");
    }

    /// <summary>
    /// Verifies that a long gap in the session time is skipped instead of waited for
    /// </summary>
    [TestMethod]
    public void GetDelayLongGapReturnsZero()
    {
        var pacer = CreatePacer();

        pacer.GetDelay(10.0F);

        var delay = pacer.GetDelay(60.0F);

        Assert.AreEqual(TimeSpan.Zero, delay, "A gap of the session time above the maximum must not be waited for!");
    }

    /// <summary>
    /// Verifies that a reset starts a new pace with the next packet
    /// </summary>
    [TestMethod]
    public void GetDelayAfterResetReturnsZero()
    {
        var pacer = CreatePacer();

        pacer.GetDelay(10.0F);
        pacer.Reset();

        var delay = pacer.GetDelay(12.0F);

        Assert.AreEqual(TimeSpan.Zero, delay, "The first packet after a reset must be sent without waiting!");
    }

    /// <summary>
    /// Verifies that packets without a valid session time are sent immediately
    /// </summary>
    /// <param name="sessionTime">Session time of the packet</param>
    [TestMethod]
    [DataRow(0.0F)]
    [DataRow(-1.0F)]
    [DataRow(float.NaN)]
    public void GetDelayInvalidSessionTimeReturnsZero(float sessionTime)
    {
        var pacer = CreatePacer();

        pacer.GetDelay(10.0F);

        var delay = pacer.GetDelay(sessionTime);

        Assert.AreEqual(TimeSpan.Zero, delay, $"A packet with the session time {sessionTime} must not wait!");
    }

    /// <summary>
    /// Creates a pacer using the test clock
    /// </summary>
    /// <returns>Pacer</returns>
    private RealTimePacer CreatePacer()
    {
        return new RealTimePacer(() => _now);
    }

    #endregion // Methods
}