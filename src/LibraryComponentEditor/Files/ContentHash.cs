using System.IO;
using System.Security.Cryptography;

namespace LibraryComponentEditor.Files
{
    internal static class ContentHash
    {
        internal static byte[] Sha256(Stream contents)
        {
            using (var sha = SHA256.Create())
                return sha.ComputeHash(contents);
        }
    }
}
