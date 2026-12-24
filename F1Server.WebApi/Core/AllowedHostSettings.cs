namespace F1Server.WebApi.Core;

#pragma warning disable S3453 // Skeleton: removed with the implementation
/// <summary>
/// Settings of the accepted host names: the names under which the service may be requested
/// </summary>
public sealed class AllowedHostSettings
#pragma warning restore S3453
{
    #region Constructors

#pragma warning disable S1144 // Skeleton: removed with the implementation
    /// <summary>
    /// Initializes a new instance of the <see cref="AllowedHostSettings"/> class
    /// </summary>
    /// <param name="allowedHosts">Accepted host names</param>
    private AllowedHostSettings(IReadOnlyList<string> allowedHosts)
    {
        AllowedHosts = allowedHosts;
    }
#pragma warning restore S1144

    #endregion // Constructors

    #region Properties

    /// <summary>
    /// Accepted host names, empty when every host is accepted
    /// </summary>
    public IReadOnlyList<string> AllowedHosts { get; }

    #endregion // Properties

    #region Static methods

#pragma warning disable RH2003 // Skeleton: removed with the implementation
    /// <summary>
    /// Reads the accepted host names from the environment variable <c>F1SERVER_ALLOWED_HOSTS</c>
    /// </summary>
    /// <param name="readVariable">Returns the value of an environment variable, or <see langword="null"/> when it is not set</param>
    /// <param name="errorOutput">Writer that receives one line per ignored entry</param>
    /// <returns>The settings</returns>
    public static AllowedHostSettings Read(Func<string, string?> readVariable, TextWriter errorOutput)
    {
        throw new NotImplementedException();
    }
#pragma warning restore RH2003

    #endregion // Static methods
}