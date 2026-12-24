using F1Server.WebApi.Core;

namespace F1Server.Tests.WebApi;

/// <summary>
/// Class to test the validation of the accepted host names
/// </summary>
[TestClass]
public class AllowedHostSettingsTests
{
    #region Consts

    /// <summary>
    /// Name of the variable holding the accepted host names
    /// </summary>
    private const string AllowedHostsVariable = "F1SERVER_ALLOWED_HOSTS";

    /// <summary>
    /// A valid host name
    /// </summary>
    private const string ValidHost = "f1.example.org";

    #endregion // Consts

    #region Properties

    /// <summary>
    /// Entries that are not a host name, or that would make the host filter accept every host
    /// </summary>
    public static IEnumerable<string> InvalidEntries => [
                                                            "*",
                                                            "*.example.org",
                                                            "0.0.0.0",
                                                            "::",
                                                            "[::]",
                                                            "[0::0]",
                                                            "f1.example.org:8080",
                                                            "[::1]:80",
                                                            "https://f1.example.org",
                                                            "f1.example.org/path",
                                                            "user@f1.example.org",
                                                            "f1 example",

                                                            // A name with the letter U+00FC, built at run time to keep the file free of the character
                                                            $"m{(char)0xFC}nchen.example"
                                                        ];

    #endregion // Properties

    #region Static methods

    /// <summary>
    /// Reads the accepted host names from the given value of the variable
    /// </summary>
    /// <param name="errorOutput">Writer receiving the reported lines</param>
    /// <param name="value">Value of the variable, <see langword="null"/> when it is not set</param>
    /// <returns>The accepted host names</returns>
    private static IReadOnlyList<string> ReadAllowedHosts(StringWriter errorOutput, string? value)
    {
        return AllowedHostSettings.Read(name => name == AllowedHostsVariable ? value : null, errorOutput).AllowedHosts;
    }

    /// <summary>
    /// Gets the line that reports an invalid entry, with its line end
    /// </summary>
    /// <param name="position">Position of the entry, counted from 1</param>
    /// <returns>The expected line</returns>
    private static string GetInvalidEntryLine(int position)
    {
        return $"Host check: entry {position} of F1SERVER_ALLOWED_HOSTS is not a host name such as f1.example.org and is ignored{Environment.NewLine}";
    }

    #endregion // Static methods

    #region Test methods

    /// <summary>
    /// Valid entries are trimmed, an IPv6 address is kept in its shortest form in brackets, and the local names come first
    /// </summary>
    /// <param name="value">Value of the variable</param>
    /// <param name="expectedEntries">The expected entries after the local names</param>
    [TestMethod]
    [TestCategory("AC4")]
    [DataRow("f1.example.org", new[] { "f1.example.org" })]
    [DataRow("pit_wall", new[] { "pit_wall" })]
    [DataRow("192.168.1.20", new[] { "192.168.1.20" })]
    [DataRow("fd00:0:0::1", new[] { "[fd00::1]" })]
    [DataRow("[fd00:0:0::1]", new[] { "[fd00::1]" })]
    [DataRow(" , f1.example.org ,, pitwall ,", new[] { "f1.example.org", "pitwall" })]
    public void AllowedHostSettingsReadValidEntriesAreNormalized(string value, string[] expectedEntries)
    {
        var errorOutput = new StringWriter();

        var allowedHosts = ReadAllowedHosts(errorOutput, value);

        Assert.AreSequenceEqual(["localhost", "127.0.0.1", "[::1]", .. expectedEntries], allowedHosts, $"The entries of '{value}' must be accepted in normalized form in addition to the local names!");
        Assert.IsEmpty(errorOutput.ToString(), $"The valid or blank entries of '{value}' must not be reported!");
    }

    /// <summary>
    /// An entry that is not a host name is ignored and reported by its position, blank entries included, while the others stay
    /// </summary>
    /// <param name="entry">The invalid entry</param>
    [TestMethod]
    [TestCategory("AC5")]
    [DynamicData(nameof(InvalidEntries))]
    public void AllowedHostSettingsReadInvalidEntryIsReportedAndIgnored(string entry)
    {
        var errorOutput = new StringWriter();

        var allowedHosts = ReadAllowedHosts(errorOutput, $"{ValidHost}, ,{entry},pitwall");

        Assert.AreSequenceEqual(["localhost", "127.0.0.1", "[::1]", ValidHost, "pitwall"], allowedHosts, $"The invalid entry '{entry}' must be ignored and the others must stay!");
        Assert.AreEqual(GetInvalidEntryLine(3), errorOutput.ToString(), $"The invalid entry '{entry}' must be reported in one line by its position, without its value!");
    }

    /// <summary>
    /// A list without any valid entry accepts the local names only, never an empty list, which would accept every host
    /// </summary>
    [TestMethod]
    [TestCategory("AC5")]
    public void AllowedHostSettingsReadOnlyInvalidEntriesKeepsLocalNames()
    {
        var errorOutput = new StringWriter();

        var allowedHosts = ReadAllowedHosts(errorOutput, "*,0.0.0.0");

        Assert.AreSequenceEqual(["localhost", "127.0.0.1", "[::1]"], allowedHosts, "A list with only invalid entries must accept the local names and nothing else!");
        Assert.AreEqual($"{GetInvalidEntryLine(1)}{GetInvalidEntryLine(2)}", errorOutput.ToString(), "Each invalid entry must be reported in one line by its position!");
    }

    /// <summary>
    /// An unset variable or one without any entry gives an empty list, which accepts every host, and reports nothing
    /// </summary>
    /// <param name="value">Value of the variable</param>
    [TestMethod]
    [TestCategory("AC3")]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow(" , ,")]
    public void AllowedHostSettingsReadUnsetVariableAcceptsEveryHost(string? value)
    {
        var errorOutput = new StringWriter();

        var allowedHosts = ReadAllowedHosts(errorOutput, value);

        Assert.IsEmpty(allowedHosts, $"The value '{value}' must leave the list empty, so that every host is accepted!");
        Assert.IsEmpty(errorOutput.ToString(), $"The value '{value}' must not be reported!");
    }

    #endregion // Test methods
}