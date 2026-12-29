using System.Globalization;

namespace LibraryComponentEditor
{
    internal static class NumberInput
    {
        internal static string NormalizeDecimalSeparator(string text) => text?.Replace(',', '.');

        // Parse integer text before converting to the preview's double representation.
        internal static bool TryReadExactInteger(string text, out double value)
        {
            value = 0;
            if (!long.TryParse(NormalizeDecimalSeparator(text), NumberStyles.Float, CultureInfo.InvariantCulture, out long integer))
                return false;
            value = integer;
            return NumericValue.TryGetExactInteger(value, out long roundTrip) && roundTrip == integer;
        }

        internal static bool TryReadReal(string text, out double value)
        {
            return double.TryParse(NormalizeDecimalSeparator(text), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && NumericValue.IsFinite(value);
        }
    }
}
