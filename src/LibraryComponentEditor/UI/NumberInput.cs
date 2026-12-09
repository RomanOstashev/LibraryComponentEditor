using System.Globalization;

namespace LibraryComponentEditor
{
    internal static class NumberInput
    {
        internal static string NormalizeDecimalSeparator(string text) => text?.Replace(',', '.');

        internal static bool TryReadReal(string text, out double value)
        {
            return double.TryParse(NormalizeDecimalSeparator(text), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}
