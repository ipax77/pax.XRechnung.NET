using System.Numerics;

namespace pax.XRechnung.NET.Invoicing;

// Decimal inputs can multiply to more than 28 significant digits. Rounding that
// intermediate as decimal can move a value across a half-cent boundary before
// the intended monetary rounding. Keep exact base-10 coefficients until cents
// are selected; the public model and all calculated money remain decimal.
internal readonly record struct ExactInvoiceAmount(BigInteger Coefficient, int Scale)
{
    internal static ExactInvoiceAmount FromDecimal(decimal value)
    {
        var bits = decimal.GetBits(value);
        var coefficient = (BigInteger)(uint)bits[0]
            + ((BigInteger)(uint)bits[1] << 32)
            + ((BigInteger)(uint)bits[2] << 64);
        if (bits[3] < 0)
            coefficient = -coefficient;
        return new(coefficient, (bits[3] >> 16) & 0xFF);
    }

    internal static ExactInvoiceAmount Multiply(decimal left, decimal right)
    {
        var a = FromDecimal(left);
        var b = FromDecimal(right);
        return new(a.Coefficient * b.Coefficient, a.Scale + b.Scale);
    }

    internal ExactInvoiceAmount Add(decimal value)
    {
        var other = FromDecimal(value);
        var scale = Math.Max(Scale, other.Scale);
        return new(Coefficient * Power(scale - Scale) + other.Coefficient * Power(scale - other.Scale), scale);
    }

    internal int CompareTo(decimal value)
    {
        var other = FromDecimal(value);
        var scale = Math.Max(Scale, other.Scale);
        return (Coefficient * Power(scale - Scale)).CompareTo(other.Coefficient * Power(scale - other.Scale));
    }

    internal ExactInvoiceAmount DivideBy100() => new(Coefficient, Scale + 2);

    internal decimal RoundToCents(decimal basis = 1m)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(basis);
        var denominator = FromDecimal(basis);
        var divisor = Power(Scale) * denominator.Coefficient;
        var cents = BigInteger.DivRem(Coefficient * Power(denominator.Scale + 2), divisor, out var remainder);
        if (BigInteger.Abs(remainder) * 2 >= divisor)
            cents += Coefficient.Sign;
        return (decimal)cents / 100m;
    }

    private static BigInteger Power(int exponent) => BigInteger.Pow(10, exponent);
}
