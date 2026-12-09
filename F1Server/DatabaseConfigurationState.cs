namespace F1Server;

/// <summary>
/// State of the database configuration read from the environment variables
/// </summary>
internal enum DatabaseConfigurationState
{
    /// <summary>
    /// No database configuration exists
    /// </summary>
    NotConfigured,

    /// <summary>
    /// The database configuration is complete
    /// </summary>
    Configured,

    /// <summary>
    /// Some, but not all required database settings exist
    /// </summary>
    Incomplete
}