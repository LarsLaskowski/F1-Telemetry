namespace F1Server.WebApi.Core;

/// <summary>
/// Settings of the cross-origin access: the origins of other web applications that may call the service
/// </summary>
public sealed class CrossOriginSettings
{
    #region Static methods

    /// <summary>
    /// Reads the configured origins from the environment variable <c>F1SERVER_ALLOWED_ORIGINS</c>
    /// </summary>
    /// <param name="readVariable">Returns the value of an environment variable, or <see langword="null"/> when it is not set</param>
    /// <param name="errorOutput">Writer that receives one line per ignored entry</param>
    /// <returns>The settings</returns>
#pragma warning disable RH2003 // Skeleton: removed with the implementation
    public static CrossOriginSettings Read(Func<string, string?> readVariable, TextWriter errorOutput)
    {
        throw new NotImplementedException();
    }
#pragma warning restore RH2003 // Skeleton: removed with the implementation

    #endregion // Static methods

    #region Methods

    /// <summary>
    /// Gets the origins that may call the service from another origin
    /// </summary>
    /// <param name="isDevelopment">Whether the service runs in the Development environment</param>
    /// <returns>The allowed origins</returns>
#pragma warning disable RH2003 // Skeleton: removed with the implementation
    public IReadOnlyList<string> GetAllowedOrigins(bool isDevelopment)
    {
        throw new NotImplementedException();
    }
#pragma warning restore RH2003 // Skeleton: removed with the implementation

    #endregion // Methods
}