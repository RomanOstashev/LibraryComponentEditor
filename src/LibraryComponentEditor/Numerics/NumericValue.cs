using System;

namespace LibraryComponentEditor
{
    internal static class NumericValue
    {
        internal static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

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
