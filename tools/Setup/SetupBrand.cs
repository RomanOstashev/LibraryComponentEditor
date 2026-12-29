using System.Drawing;

namespace LibraryComponentEditor.Setup
{
    internal static class SetupBrand
    {
        internal static Icon LoadIcon()
        {
            using (var stream = typeof(SetupBrand).Assembly.GetManifestResourceStream("LceLogo.ico"))
            using (var icon = new Icon(stream, new Size(32, 32)))
                return (Icon)icon.Clone();
        }
    }
}
