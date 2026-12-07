using System;
using System.IO;
using System.Windows;

namespace LibraryComponentEditor
{
    internal static class PluginLogo
    {
        public static Stream Open()
        {
            var uri = new Uri("/LibraryComponentEditor;component/Resources/Icons/LceLogo.png", UriKind.Relative);
            return Application.GetResourceStream(uri).Stream;
        }
    }
}
