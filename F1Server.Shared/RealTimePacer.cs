using System.Diagnostics;

namespace F1Server.Shared;

/// <summary>
/// Calculates how long a replay has to wait before sending a packet, so the packets are sent at the pace of the session time
/// in their headers instead of as fast as possible. A new session (session time going back) or a long gap starts a new pace.
/// </summary>
public sealed class RealTimePacer
{
    #region Constants

    /// <summary>
    /// Gaps in the session time above this number of seconds (e.g. a paused game) are skipped instead of waited for
    /// </summary>
    private const double MaxGapSeconds = 5.0D;

    /// <summary>
    /// Session times going back by at most this number of seconds are treated as jitter of unordered packets, not as a new session
    /// </summary>
    private const double RewindToleranceSeconds = 1.0D;

    #endregion // Constants

    #region Fields

    /// <summary>
    /// Clock returning the elapsed seconds
    /// </summary>
    private readonly Func<double> _clock;

    /// <summary>
    /// Session time the current pace started with, <see langword="null"/> if no pace is started
    /// </summary>
    private double? _startSessionTime;

    /// <summary>
    /// Clock value the current pace started with
    /// </summary>
    private double _startClock;

    /// <summary>
    /// Highest session time of the current pace
    /// </summary>
    private double _lastSessionTime;

    #endregion // Fields

    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    public RealTimePacer()
        : this(() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency)
    {
    }

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="clock">Clock returning the elapsed seconds</param>
    public RealTimePacer(Func<double> clock)
    {
        _clock = clock;
    }

    #endregion // Constructors

    #region Methods

    /// <summary>
    /// Forgets the current pace, e.g. after the replay was paused, so the next packet is sent immediately
    /// </summary>
    public void Reset()
    {
        _startSessionTime = null;
    }

    /// <summary>
    /// Calculates the time to wait before the packet with the session time is sent
    /// </summary>
    /// <param name="sessionTime">Session time of the packet header in seconds</param>
    /// <returns>Time to wait, <see cref="TimeSpan.Zero"/> if the packet is due</returns>
    public TimeSpan GetDelay(float sessionTime)
    {
        // Packets without a session time (e.g. sent in the menus) do not influence the pace
        if (float.IsFinite(sessionTime) == false || sessionTime <= 0)
        {
            return TimeSpan.Zero;
        }

        var now = _clock();

        if (_startSessionTime is null || sessionTime < _lastSessionTime - RewindToleranceSeconds)
        {
            Start(sessionTime, now);

            return TimeSpan.Zero;
        }

        _lastSessionTime = Math.Max(_lastSessionTime, sessionTime);

        var delay = sessionTime - _startSessionTime.Value - (now - _startClock);

        if (delay > MaxGapSeconds)
        {
            Start(sessionTime, now);

            return TimeSpan.Zero;
        }

        return delay > 0
                   ? TimeSpan.FromSeconds(delay)
                   : TimeSpan.Zero;
    }

    #endregion // Methods

    #region Private methods

    /// <summary>
    /// Starts a new pace with the session time
    /// </summary>
    /// <param name="sessionTime">Session time of the packet header in seconds</param>
    /// <param name="now">Current clock value</param>
    private void Start(double sessionTime, double now)
    {
        _startSessionTime = sessionTime;
        _startClock = now;
        _lastSessionTime = sessionTime;
    }

    #endregion // Private methods
}