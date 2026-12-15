using F1Server.Core.Packets.Interfaces;

namespace F1Server.Tests.Processors;

/// <summary>
/// Final classification whose number of cars cannot be read, or whose car entries are missing
/// </summary>
internal sealed class FailingFinalClassification : IFinalClassificationData
{
    #region Fields

    /// <summary>
    /// Throw when the number of cars is read?
    /// </summary>
    private readonly bool _throwOnNumberOfCars;

    #endregion // Fields

    #region Constructors

    /// <summary>
    /// Constructor
    /// </summary>
    /// <param name="throwOnNumberOfCars">Throw when the number of cars is read?</param>
    public FailingFinalClassification(bool throwOnNumberOfCars = true)
    {
        _throwOnNumberOfCars = throwOnNumberOfCars;
    }

    #endregion // Constructors

    #region IFinalClassificationData

    /// <inheritdoc/>
    public ushort NumberOfCars
    {
        get => _throwOnNumberOfCars ? throw new InvalidOperationException("The number of cars cannot be read!") : (ushort)1;
        set => _ = value;
    }

    /// <inheritdoc/>
    public IFinalClassificationCarBase[] FinalClassifications { get; } = [];

    #endregion // IFinalClassificationData
}