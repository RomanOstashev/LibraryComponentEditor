using System.Windows;

namespace LibraryComponentEditor.ModelingWorkspace
{
    // Presentation gestures can legitimately move keyboard focus to a viewport or popup.
    // Inherit the guard into the draft card and its embedded pipe editor; explicit commits still work.
    internal static class DraftInputGuard
    {
        private static readonly DependencyProperty ActiveProperty = DependencyProperty.RegisterAttached(
            "Active", typeof(bool), typeof(DraftInputGuard),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

        internal static bool IsActive(DependencyObject target) => (bool)target.GetValue(ActiveProperty);
        internal static void SetActive(DependencyObject target, bool value) => target.SetValue(ActiveProperty, value);
    }
}
