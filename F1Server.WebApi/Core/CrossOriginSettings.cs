namespace F1Server.WebApi.Core;

/// <summary>
/// Settings of the cross-origin access: the origins of other web applications that may call the service
/// </summary>
public sealed class CrossOriginSettings
{
    #region Consts

    /// <summary>
    /// Name of the variable holding the allowed origins
    /// </summary>
    private const string AllowedOriginsVariable = "F1SERVER_ALLOWED_ORIGINS";

    #endregion // Consts

    #region Fields

    /// <summary>
    /// Origins of the local web app, allowed in Development only
    /// </summary>
    private static readonly string[] _developmentOrigins = ["http://localhost:4810", "http://127.0.0.1:4810", "http://localhost:4812"];

    /// <summary>
    /// Configured origins
    /// </summary>
    private readonly List<string> _origins;

    #endregion // Fields

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="CrossOriginSettings"/> class
    /// </summary>
    /// <param name="origins">Configured origins</param>
    private CrossOriginSettings(List<string> origins)
    {
        _origins = origins;
    }

    #endregion // Constructors

    #region Static methods

    /// <summary>
    /// Reads the configured origins from the environment variable <c>F1SERVER_ALLOWED_ORIGINS</c>
    /// </summary>
    /// <param name="readVariable">Returns the value of an environment variable, or <see langword="null"/> when it is not set</param>
    /// <param name="errorOutput">Writer that receives one line per ignored entry</param>
    /// <returns>The settings</returns>
    public static CrossOriginSettings Read(Func<string, string?> readVariable, TextWriter errorOutput)
    {
        var origins = VariableEntryReader.Read(readVariable(AllowedOriginsVariable),
                                               GetOrigin,
                                               position => errorOutput.WriteLine($"Cross-origin access: entry {position} of {AllowedOriginsVariable} is not an origin such as https://f1.example.org and is ignored"));

        return new CrossOriginSettings(origins);
    }

    /// <summary>
    /// Converts an entry to the form in which a browser sends an origin
    /// </summary>
    /// <param name="entry">Trimmed entry of the variable</param>
    /// <returns>
    /// Lower-case scheme and host with the port only when it is not the default one, or <see langword="null"/> when the entry is
    /// no <c>http</c> or <c>https</c> URL without user info, path, query and fragment
    /// </returns>
    private static string? GetOrigin(string entry)
    {
        if (Uri.TryCreate(entry, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            && uri.UserInfo.Length == 0
            && uri.PathAndQuery == "/"
            && uri.Fragment.Length == 0)
        {
            return uri.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped);
        }

        return null;
    }

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Gets the origins that may call the service from another origin
    /// </summary>
    /// <param name="isDevelopment">Whether the service runs in the Development environment</param>
    /// <returns>The allowed origins</returns>
    public IReadOnlyList<string> GetAllowedOrigins(bool isDevelopment)
    {
        return isDevelopment
                   ? [.. _origins, .. _developmentOrigins]
                   : _origins;
    }

    #endregion // Methods
}