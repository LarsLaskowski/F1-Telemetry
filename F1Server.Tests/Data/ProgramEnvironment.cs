namespace F1Server.Tests.Data;

/// <summary>
/// Runs code of the program under given environment variables and captures its console output
/// </summary>
internal static class ProgramEnvironment
{
    #region Static methods

    /// <summary>
    /// Runs an action with the given environment variables and captures its console output; the environment
    /// variables and the console writers are restored afterwards
    /// </summary>
    /// <typeparam name="T">Result type of the action</typeparam>
    /// <param name="variables">Environment variables set while the action runs; a <see langword="null"/> value unsets one</param>
    /// <param name="action">Action to run</param>
    /// <param name="output">Captured standard output</param>
    /// <param name="errorOutput">Captured standard error output</param>
    /// <returns>Result of the action</returns>
    internal static T RunWithEnvironment<T>(IReadOnlyDictionary<string, string?> variables, Func<T> action, out string output, out string errorOutput)
    {
        var originalValues = variables.Keys.ToDictionary(name => name, Environment.GetEnvironmentVariable);
        var originalOut = Console.Out;
        var originalError = Console.Error;

        try
        {
            using (var outWriter = new StringWriter())
            {
                using (var errorWriter = new StringWriter())
                {
                    SetEnvironmentVariables(variables);

                    Console.SetOut(outWriter);
                    Console.SetError(errorWriter);

                    var result = action();

                    output = outWriter.ToString();
                    errorOutput = errorWriter.ToString();

                    return result;
                }
            }
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);

            SetEnvironmentVariables(originalValues);
        }
    }

    /// <summary>
    /// Sets the given environment variables
    /// </summary>
    /// <param name="variables">Environment variables; a <see langword="null"/> value unsets one</param>
    private static void SetEnvironmentVariables(IReadOnlyDictionary<string, string?> variables)
    {
        foreach (var variable in variables)
        {
            Environment.SetEnvironmentVariable(variable.Key, variable.Value);
        }
    }

    #endregion // Static methods
}