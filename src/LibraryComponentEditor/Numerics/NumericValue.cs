namespace LibraryComponentEditor
{
    internal static class NumericValue
    {
        internal static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
