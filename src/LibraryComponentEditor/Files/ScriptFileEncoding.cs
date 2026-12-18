using System.IO;
using System.Linq;
using System.Text;

namespace LibraryComponentEditor.Files
{
    internal static class ScriptFileEncoding
    {
        private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);
        private static readonly Encoding[] LuaBomEncodings =
        {
            // UTF-32 LE starts with the same bytes as UTF-16 LE.
            new UTF32Encoding(false, true, true), new UTF32Encoding(true, true, true),
            new UTF8Encoding(true, true),
            new UnicodeEncoding(false, true, true), new UnicodeEncoding(true, true, true)
        };

        internal static Encoding Detect(FileStream input)
        {
            var prefix = new byte[4];
            int count = 0;
            while (count < prefix.Length)
            {
                int read = input.Read(prefix, count, prefix.Length - count);
                if (read == 0)
                    break;
                count += read;
            }
            input.Position = 0;
            return LuaBomEncodings.FirstOrDefault(encoding =>
            {
                byte[] bom = encoding.GetPreamble();
                return count >= bom.Length && prefix.Take(bom.Length).SequenceEqual(bom);
            }) ?? StrictUtf8;
        }
    }
}
