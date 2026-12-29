using System.Windows.Controls;
using System.Windows.Media;

namespace LibraryComponentEditor
{
    internal static class FormFieldFeedback
    {
        internal static void MarkInvalid(Border outline, bool invalid) =>
            outline.BorderBrush = invalid ? (Brush)outline.FindResource("EntryInvalidBrush") : Brushes.Transparent;
    }
}
