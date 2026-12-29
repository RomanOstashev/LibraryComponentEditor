using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace LibraryComponentEditor.Setup
{
    internal static class SetupBrand
    {
        internal const string RepositoryUrl = "https://github.com/RomanOstashev/LibraryComponentEditor";

        internal static Bitmap LoadRepositoryLogo(Color background)
        {
            string color = background.GetBrightness() < 0.5 ? "White" : "Black";
            string resource = "GitHub_Invertocat_" + color + ".png";
            using (var stream = typeof(SetupBrand).Assembly.GetManifestResourceStream(resource))
            using (var source = Image.FromStream(stream))
            {
                const int size = 24;
                var bitmap = new Bitmap(size, size);
                using (var graphics = Graphics.FromImage(bitmap))
                {
                    graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    float scale = Math.Min((float)size / source.Width, (float)size / source.Height);
                    float width = source.Width * scale, height = source.Height * scale;
                    graphics.DrawImage(source, new RectangleF((size - width) / 2, (size - height) / 2, width, height));
                }
                return bitmap;
            }
        }

        internal static Icon LoadIcon()
        {
            using (var stream = typeof(SetupBrand).Assembly.GetManifestResourceStream("LceLogo.ico"))
            using (var icon = new Icon(stream, new Size(32, 32)))
                return (Icon)icon.Clone();
        }
    }
}
