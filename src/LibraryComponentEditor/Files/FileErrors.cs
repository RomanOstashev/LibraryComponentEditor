using System;
using System.IO;
using System.Xml;

namespace LibraryComponentEditor.Files
{
    internal static class FileErrors
    {
        internal static bool IsExpected(Exception error)
        {
            return error is IOException || error is UnauthorizedAccessException || error is XmlException;
        }
    }
}
