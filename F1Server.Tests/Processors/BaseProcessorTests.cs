using System.Diagnostics;

using F1Server.Core.Data;
using F1Server.Core.Observability;
using F1Server.Core.Packets.Data;
using F1Server.Data;
using F1Server.Tests.Data;

namespace F1Server.Tests.Processors;

/// <summary>
/// Class to test the shared <see cref="F1Server.Service.Processors.BaseProcessor"/> tracing behavior
/// </summary>
[TestClass]
public class BaseProcessorTests
{
    #region Test methods

    /// <summary>
    /// A fast, successfully processed packet must not record a tracing span
    /// </summary>
    [TestMethod]
    public void BaseProcessorRecordSlowProcessingActivityFastSuccessDoesNotRecordActivity()
    {
        var recordedActivity = InvokeWithListener(processor => processor.InvokeRecordSlowProcessingActivity("TestProcessor", TimeSpan.FromMilliseconds(1), true));

        Assert.IsNull(recordedActivity, "A fast, successfully processed packet recorded a tracing span!");
    }

    /// <summary>
    /// A slow but successfully processed packet must record a tracing span with an Ok status
    /// </summary>
    [TestMethod]
    public void BaseProcessorRecordSlowProcessingActivitySlowSuccessRecordsOkActivity()
    {
        var recordedActivity = InvokeWithListener(processor => processor.InvokeRecordSlowProcessingActivity("TestProcessor", TimeSpan.FromMilliseconds(ConstData.SlowPacketProcessingThresholdMs + 1), true));

        Assert.IsNotNull(recordedActivity, "A slow, successfully processed packet did not record a tracing span!");
        Assert.AreEqual(ActivityStatusCode.Ok, recordedActivity.Status, "The recorded span status was not Ok!");
    }

    /// <summary>
    /// A fast but failed packet must still record a tracing span with an Error status
    /// </summary>
    [TestMethod]
    public void BaseProcessorRecordSlowProcessingActivityFastFailureRecordsErrorActivity()
    {
        var recordedActivity = InvokeWithListener(processor => processor.InvokeRecordSlowProcessingActivity("TestProcessor", TimeSpan.FromMilliseconds(1), false));

        Assert.IsNotNull(recordedActivity, "A failed packet did not record a tracing span!");
        Assert.AreEqual(ActivityStatusCode.Error, recordedActivity.Status, "The recorded span status was not Error!");
    }

    /// <summary>
    /// Recording an exception stores its full text and its type name
    /// </summary>
    [TestMethod]
    [TestCategory("AC4")]
    public void BaseProcessorSetLastExceptionRecordsTextAndTypeName()
    {
        var processor = CreateProcessor();
        var exception = new InvalidOperationException("marker-705 secret text");

        processor.InvokeSetLastException(exception);

        Assert.AreEqual(exception.ToString(), processor.LastException, "The last exception must hold the full exception text!");
        Assert.AreEqual("InvalidOperationException", processor.LastExceptionType, "The last exception type must hold the type name only!");
    }

    /// <summary>
    /// Clearing the last exception resets its text and its type name
    /// </summary>
    [TestMethod]
    [TestCategory("AC4")]
    public void BaseProcessorClearLastExceptionResetsTextAndTypeName()
    {
        var processor = CreateProcessor();

        processor.InvokeSetLastException(new InvalidOperationException("marker-705 secret text"));
        processor.InvokeClearLastException();

        Assert.AreEqual(string.Empty, processor.LastException, "The last exception text must be cleared!");
        Assert.AreEqual(string.Empty, processor.LastExceptionType, "The last exception type must be cleared!");
    }

    /// <summary>
    /// A new processor has neither an exception text nor an exception type
    /// </summary>
    [TestMethod]
    [TestCategory("AC4")]
    public void BaseProcessorNewProcessorHasNoLastException()
    {
        var processor = CreateProcessor();

        Assert.AreEqual(string.Empty, processor.LastException, "A new processor must have an empty last exception text!");
        Assert.AreEqual(string.Empty, processor.LastExceptionType, "A new processor must have an empty last exception type!");
    }

    #endregion // Test methods

    #region Private methods

    /// <summary>
    /// Creates a testable processor
    /// </summary>
    /// <returns>Testable processor</returns>
    private static TestableProcessor CreateProcessor()
    {
        return new TestableProcessor(TestData.ServiceProvider,
                                     new PacketHeader(),
                                     new LiveGameData
                                     {
                                         GameVersion = 2025
                                     });
    }

    /// <summary>
    /// Attaches an <see cref="ActivityListener"/> to <see cref="AppActivity.SrvSource"/>, runs <paramref name="invoke"/>
    /// against a fresh <see cref="TestableProcessor"/>, and returns the span it recorded, if any
    /// </summary>
    /// <param name="invoke">Callback that triggers the code under test</param>
    /// <returns>The recorded span, or null if none was recorded</returns>
    private static Activity? InvokeWithListener(Action<TestableProcessor> invoke)
    {
        Activity? recordedActivity = null;

        using var listener = new ActivityListener
                             {
                                 ShouldListenTo = source => source.Name == AppActivity.SrvSource.Name,
                                 Sample = (ref options) => ActivitySamplingResult.AllData,
                                 ActivityStopped = activity => recordedActivity = activity
                             };

        ActivitySource.AddActivityListener(listener);

        var processor = new TestableProcessor(TestData.ServiceProvider,
                                              new PacketHeader(),
                                              new LiveGameData
                                              {
                                                  GameVersion = 2025
                                              });

        invoke(processor);

        return recordedActivity;
    }

    #endregion // Private methods
}