using System;

namespace LibraryComponentEditor
{
    internal static class NumericValue
    {
        internal static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        internal static bool AreFinite(double x, double y, double z) =>
            IsFinite(x) && IsFinite(y) && IsFinite(z);

        internal static bool TryConvertExactInteger(long integer, out double value)
        {
            value = integer;
            return TryGetExactInteger(value, out long roundTrip) && roundTrip == integer;
        }

        internal static bool TryGetExactInteger(double value, out long integer)
        {
            integer = 0;
            if (!IsFinite(value) || value < long.MinValue || value >= 9223372036854775808d || Math.Truncate(value) != value)
                return false;
            integer = (long)value;
            return true;
        }
    }
}
