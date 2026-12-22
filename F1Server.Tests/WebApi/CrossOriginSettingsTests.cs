using F1Server.WebApi.Core;

namespace F1Server.Tests.WebApi;

/// <summary>
/// Class to test the validation of the allowed origins
/// </summary>
[TestClass]
public class CrossOriginSettingsTests
{
    #region Consts

    /// <summary>
    /// Name of the variable holding the allowed origins
    /// </summary>
    private const string AllowedOriginsVariable = "F1SERVER_ALLOWED_ORIGINS";

    /// <summary>
    /// A valid origin
    /// </summary>
    private const string ValidOrigin = "https://f1.example.org";

    #endregion // Consts

    #region Static methods

    /// <summary>
    /// Reads the settings from the given value of the variable
    /// </summary>
    /// <param name="errorOutput">Writer receiving the reported lines</param>
    /// <param name="value">Value of the variable, <see langword="null"/> when it is not set</param>
    /// <returns>The settings</returns>
    private static CrossOriginSettings ReadSettings(StringWriter errorOutput, string? value)
    {
        return CrossOriginSettings.Read(name => name == AllowedOriginsVariable ? value : null, errorOutput);
    }

    /// <summary>
    /// Gets the lines of the error output
    /// </summary>
    /// <param name="errorOutput">The writer to read</param>
    /// <returns>The written lines</returns>
    private static string[] GetLines(StringWriter errorOutput)
    {
        return errorOutput.ToString().Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
    }

    #endregion // Static methods

    #region Test methods

    /// <summary>
    /// Valid entries are trimmed and stored as lower-case scheme and host with the port only when it is not the default one
    /// </summary>
    /// <param name="value">Value of the variable</param>
    /// <param name="expectedOrigins">The expected origins</param>
    [TestMethod]
    [TestCategory("AC5")]
    [DataRow("https://f1.example.org", new[] { "https://f1.example.org" })]
    [DataRow("HTTPS://F1.Example.ORG/", new[] { "https://f1.example.org" })]
    [DataRow("https://f1.example.org:443", new[] { "https://f1.example.org" })]
    [DataRow("http://f1.example.org:80/", new[] { "http://f1.example.org" })]
    [DataRow("http://f1.example.org:443", new[] { "http://f1.example.org:443" })]
    [DataRow("http://192.168.1.20:8080", new[] { "http://192.168.1.20:8080" })]
    [DataRow(" , https://f1.example.org ,, http://pitwall:8080 ,", new[] { "https://f1.example.org", "http://pitwall:8080" })]
    public void CrossOriginSettingsReadValidEntriesAreNormalized(string value, string[] expectedOrigins)
    {
        var errorOutput = new StringWriter();

        var origins = ReadSettings(errorOutput, value).GetAllowedOrigins(false);

        Assert.AreSequenceEqual(expectedOrigins, origins, $"The entries of '{value}' must be stored in the form a browser sends them!");
        Assert.IsEmpty(GetLines(errorOutput), $"The valid or blank entries of '{value}' must not be reported!");
    }

    /// <summary>
    /// An entry that is not an origin is ignored and reported by its position, blank entries included, while the others stay
    /// </summary>
    /// <param name="entry">The invalid entry</param>
    [TestMethod]
    [TestCategory("AC5")]
    [DataRow("*")]
    [DataRow("null")]
    [DataRow("f1.example.org")]
    [DataRow("f1.example.org:8080")]
    [DataRow("localhost:4810")]
    [DataRow("https://*.example.org")]
    [DataRow("ftp://h")]
    [DataRow("https://")]
    [DataRow("/f1")]
    [DataRow("https://h/path")]
    [DataRow("https://h/?query=1")]
    [DataRow("https://h/#fragment")]
    [DataRow("https://user@h")]
    public void CrossOriginSettingsReadInvalidEntryIsReportedAndIgnored(string entry)
    {
        var errorOutput = new StringWriter();

        var origins = ReadSettings(errorOutput, $"{ValidOrigin}, ,{entry},http://pitwall:8080").GetAllowedOrigins(false);

        Assert.AreSequenceEqual([ValidOrigin, "http://pitwall:8080"], origins, $"The invalid entry '{entry}' must be ignored and the others must stay!");
        Assert.AreSequenceEqual(["Cross-origin access: entry 3 of F1SERVER_ALLOWED_ORIGINS is not an origin such as https://f1.example.org and is ignored"],
                                GetLines(errorOutput),
                                $"The invalid entry '{entry}' must be reported in one line by its position, without its value!");
    }

    /// <summary>
    /// An unset or blank variable allows no origin and reports nothing
    /// </summary>
    /// <param name="value">Value of the variable</param>
    [TestMethod]
    [TestCategory("AC2")]
    [TestCategory("AC5")]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow(" , ,")]
    public void CrossOriginSettingsReadUnsetVariableAllowsNoOrigin(string? value)
    {
        var errorOutput = new StringWriter();

        var origins = ReadSettings(errorOutput, value).GetAllowedOrigins(false);

        Assert.IsEmpty(origins, $"The value '{value}' must allow no origin!");
        Assert.IsEmpty(GetLines(errorOutput), $"The value '{value}' must not be reported!");
    }

    /// <summary>
    /// In Development the local origins of the web app are allowed in addition to the configured ones
    /// </summary>
    /// <param name="value">Value of the variable</param>
    /// <param name="expectedOrigins">The expected origins, in any order</param>
    [TestMethod]
    [TestCategory("AC6")]
    [DataRow(null, new[] { "http://localhost:4810", "http://127.0.0.1:4810", "http://localhost:4812" })]
    [DataRow(ValidOrigin, new[] { ValidOrigin, "http://localhost:4810", "http://127.0.0.1:4810", "http://localhost:4812" })]
    public void CrossOriginSettingsGetAllowedOriginsDevelopmentAddsLocalOrigins(string? value, string[] expectedOrigins)
    {
        var settings = ReadSettings(new StringWriter(), value);

        var origins = settings.GetAllowedOrigins(true);

        Assert.AreSequenceEqual(expectedOrigins, origins, SequenceOrder.InAnyOrder, "Development must allow the local origins in addition to the configured ones!");
    }

    /// <summary>
    /// Outside Development only the configured origins are allowed
    /// </summary>
    [TestMethod]
    [TestCategory("AC6")]
    public void CrossOriginSettingsGetAllowedOriginsOutsideDevelopmentReturnsConfiguredOnly()
    {
        var settings = ReadSettings(new StringWriter(), ValidOrigin);

        var origins = settings.GetAllowedOrigins(false);

        Assert.AreSequenceEqual([ValidOrigin], origins, "Outside Development only the configured origins may be allowed!");
    }

    #endregion // Test methods
}