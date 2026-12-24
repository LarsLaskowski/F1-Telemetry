namespace F1Server.WebApi.Core;

/// <summary>
/// Reads the entries of a variable that holds a comma-separated list
/// </summary>
internal static class VariableEntryReader
{
    #region Static methods

#pragma warning disable RH2003 // Skeleton: removed with the implementation
    /// <summary>
    /// Splits the value into its entries and normalizes each entry that is not blank
    /// </summary>
    /// <param name="value">Value of the variable, or <see langword="null"/> when it is not set</param>
    /// <param name="normalizeEntry">Returns the normalized form of a trimmed entry, or <see langword="null"/> when it is invalid</param>
    /// <param name="reportInvalidEntry">Receives the position of each invalid entry, counted from 1 with the blank entries included</param>
    /// <returns>The normalized valid entries</returns>
    internal static List<string> Read(string? value, Func<string, string?> normalizeEntry, Action<int> reportInvalidEntry)
    {
        throw new NotImplementedException();
    }
#pragma warning restore RH2003

    #endregion // Static methods
}