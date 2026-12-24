using System.Net;
using System.Net.Sockets;
using System.Text;

namespace F1Server.WebApi.Core;

/// <summary>
/// Settings of the accepted host names: the names under which the service may be requested
/// </summary>
public sealed class AllowedHostSettings
{
    #region Consts

    /// <summary>
    /// Name of the variable holding the accepted host names
    /// </summary>
    private const string AllowedHostsVariable = "F1SERVER_ALLOWED_HOSTS";

    #endregion // Consts

    #region Fields

    /// <summary>
    /// Names of the local machine, accepted whenever the variable has an entry
    /// </summary>
    private static readonly string[] _localHosts = ["localhost", "127.0.0.1", "[::1]"];

    #endregion // Fields

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="AllowedHostSettings"/> class
    /// </summary>
    /// <param name="allowedHosts">Accepted host names</param>
    private AllowedHostSettings(IReadOnlyList<string> allowedHosts)
    {
        AllowedHosts = allowedHosts;
    }

    #endregion // Constructors

    #region Properties

    /// <summary>
    /// Accepted host names, empty when every host is accepted
    /// </summary>
    public IReadOnlyList<string> AllowedHosts { get; }

    #endregion // Properties

    #region Static methods

    /// <summary>
    /// Reads the accepted host names from the environment variable <c>F1SERVER_ALLOWED_HOSTS</c>
    /// </summary>
    /// <param name="readVariable">Returns the value of an environment variable, or <see langword="null"/> when it is not set</param>
    /// <param name="errorOutput">Writer that receives one line per ignored entry</param>
    /// <returns>The settings</returns>
    public static AllowedHostSettings Read(Func<string, string?> readVariable, TextWriter errorOutput)
    {
        var hasEntry = false;
        var hosts = VariableEntryReader.Read(readVariable(AllowedHostsVariable),
                                             entry =>
                                             {
                                                 hasEntry = true;

                                                 return GetHost(entry);
                                             },
                                             position => errorOutput.WriteLine($"Host check: entry {position} of {AllowedHostsVariable} is not a host name such as f1.example.org and is ignored"));

        return new AllowedHostSettings(hasEntry
                                           ? [.. _localHosts, .. hosts]
                                           : []);
    }

    /// <summary>
    /// Converts an entry to the form in which the host filter compares it
    /// </summary>
    /// <param name="entry">Trimmed entry of the variable</param>
    /// <returns>
    /// The DNS name as written or the address, IPv6 in brackets, or <see langword="null"/> when the entry is no host name of
    /// ASCII characters or is an address that stands for every address
    /// </returns>
    private static string? GetHost(string entry)
    {
        // The host filter converts a name to punycode, which can turn other characters into a wildcard
        if (Ascii.IsValid(entry) == false)
        {
            return null;
        }

        var hostNameType = Uri.CheckHostName(entry);

        if (hostNameType == UriHostNameType.Dns)
        {
            return entry;
        }

        if (hostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6
            && IPAddress.TryParse(entry, out var address)
            && address.Equals(IPAddress.Any) == false
            && address.Equals(IPAddress.IPv6Any) == false)
        {
            return address.AddressFamily == AddressFamily.InterNetworkV6
                       ? $"[{address}]"
                       : address.ToString();
        }

        return null;
    }

    #endregion // Static methods
}