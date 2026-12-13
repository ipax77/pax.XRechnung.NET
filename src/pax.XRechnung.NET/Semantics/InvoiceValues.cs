using System.Collections;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;

namespace pax.XRechnung.NET.Semantics;

/// <summary>Ordered, detached invoice values. Record equality compares the entries, including nested groups.</summary>
[CollectionBuilder(typeof(InvoiceValues), nameof(InvoiceValues.Create))]
public sealed class InvoiceValues<T> : IReadOnlyList<T>, IEquatable<InvoiceValues<T>>
{
    private readonly ImmutableArray<T> items;
    internal InvoiceValues(ImmutableArray<T> items) => this.items = items;
    /// <inheritdoc/>
    public int Count => items.Length;
    /// <inheritdoc/>
    public T this[int index] => items[index];
    /// <inheritdoc/>
    public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)items).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    /// <inheritdoc/>
    public bool Equals(InvoiceValues<T>? other) => other != null && items.AsSpan().SequenceEqual(other.items.AsSpan());
    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is InvoiceValues<T> other && Equals(other);
    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var item in items) hash.Add(item);
        return hash.ToHashCode();
    }
}

/// <summary>Construct an immutable sequence of values for a snapshot.</summary>
public static class InvoiceValues
{
    /// <summary>Copy values in their declared order.</summary>
    public static InvoiceValues<T> Create<T>(ReadOnlySpan<T> items) => new(ImmutableArray.Create(items));
    internal static InvoiceValues<T> ToInvoiceValues<T>(this IEnumerable<T> items) => new(items.ToImmutableArray());
}
