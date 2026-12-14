namespace Lumyte.Virtualization;

/// <summary>Accounts the union of shared immutable owners. The viewport exclusively owns registrations.</summary>
/// <typeparam name="TValue">The immutable content type.</typeparam>
public interface IVirtualContentAccounting<TValue>
{
    /// <summary>Gets retained owner bytes, initially zero.</summary>
    long CpuBytes { get; }

    /// <summary>Adds a registration transactionally; shared owners are charged once.</summary>
    /// <param name="value">The retained immutable value.</param>
    void Add(TValue value);

    /// <summary>Removes one matching registration transactionally.</summary>
    /// <param name="value">The retained immutable value.</param>
    void Remove(TValue value);
}
