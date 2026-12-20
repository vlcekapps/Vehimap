// SPDX-License-Identifier: GPL-3.0-or-later
namespace Vehimap.Application.Services;

// A null result is unavailable, not zero. Never sum a partial set of subtotals.
public static class AnalysisMath
{
    public static decimal? Add(decimal? left, decimal? right)
    {
        if (left is not decimal a || right is not decimal b) return null;
        try
        {
            var sum = a + b;
            // Decimal can silently discard the smaller operand's cents before overflowing.
            if (Math.Abs(a) < Math.Abs(b)) (a, b) = (b, a);
            return sum - a == b ? sum : null;
        }
        catch (OverflowException) { return null; }
    }

    public static decimal? Sum<T>(IEnumerable<T> rows, Func<T, decimal?> selector)
    {
        decimal? total = 0m;
        foreach (var row in rows)
        {
            total = Add(total, selector(row));
            if (!total.HasValue) break;
        }
        return total;
    }

    public static decimal? Multiply(decimal? value, decimal factor)
    {
        try
        {
            var result = value * factor;
            return result == 0 && value != 0 && factor != 0 ? null : result;
        }
        catch (OverflowException) { return null; }
    }

    public static decimal? Divide(decimal? numerator, decimal? denominator)
    {
        if (denominator is null or 0m) return null;
        try
        {
            var result = numerator / denominator;
            return result == 0 && numerator != 0 ? null : result;
        }
        catch (OverflowException) { return null; }
    }
}
