using System;
using System.Runtime.InteropServices;

namespace LibraryComponentEditor
{
    internal static class FolderPicker
    {
        private const int ErrorCancelled = unchecked((int)0x800704C7);
        private const uint FileSystemPath = 0x80058000; // SIGDN_FILESYSPATH

        public static string Show(IntPtr owner, string initialFolder)
        {
            var dialog = (IFileDialog)new FileOpenDialog();
            try
            {
                // Keep the dialog's last location and size separate from Renga's file dialogs.
                var settingsId = new Guid("df9be157-f6e3-4af8-88ca-35d1997ce047");
                dialog.SetClientGuid(ref settingsId);
                dialog.GetOptions(out FileDialogOptions options);
                dialog.SetOptions(options | FileDialogOptions.PickFolders | FileDialogOptions.ForceFileSystem
                    | FileDialogOptions.DontAddToRecent);
                dialog.SetTitle("Выбор папки");
                dialog.SetOkButtonLabel("Выбрать папку");
                SetInitialFolder(dialog, initialFolder);

                int result = dialog.Show(owner);
                if (result == ErrorCancelled)
                    return null;
                Marshal.ThrowExceptionForHR(result);

                dialog.GetResult(out IShellItem selection);
                try
                {
                    selection.GetDisplayName(FileSystemPath, out string path);
                    return path;
                }
                finally
                {
                    Marshal.ReleaseComObject(selection);
                }
            }
            finally
            {
                Marshal.ReleaseComObject(dialog);
            }
        }

        private static void SetInitialFolder(IFileDialog dialog, string path)
        {
            if (string.IsNullOrEmpty(path))
                return;

            Guid itemId = typeof(IShellItem).GUID;
            if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref itemId, out IShellItem folder) < 0)
                return;

            try
            {
                // Use the shell's default location if the previous folder is no longer available.
                dialog.SetFolder(folder);
            }
            finally
            {
                Marshal.ReleaseComObject(folder);
            }
        }

        [Flags]
        private enum FileDialogOptions : uint
        {
            PickFolders = 0x20,
            ForceFileSystem = 0x40,
            DontAddToRecent = 0x02000000
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid interfaceId,
            out IShellItem item);

        [ComImport]
        [Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")]
        private class FileOpenDialog
        {
        }

        [ComImport]
        [Guid("42F85136-DB7E-439C-85F1-E4075D135FC8")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileDialog
        {
            // COM calls depend on the order in shobjidl_core.h, starting with IModalWindow.Show.
            [PreserveSig] int Show(IntPtr owner);
            void SetFileTypes(uint count, IntPtr filters);
            void SetFileTypeIndex(uint index);
            void GetFileTypeIndex(out uint index);
            void Advise(IntPtr events, out uint cookie);
            void Unadvise(uint cookie);
            void SetOptions(FileDialogOptions options);
            void GetOptions(out FileDialogOptions options);
            void SetDefaultFolder(IShellItem folder);
            [PreserveSig] int SetFolder(IShellItem folder);
            void GetFolder(out IShellItem folder);
            void GetCurrentSelection(out IShellItem selection);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
            void GetResult(out IShellItem selection);
            void AddPlace(IShellItem item, uint alignment);
            void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string extension);
            void Close(int result);
            void SetClientGuid(ref Guid id);
        }

        [ComImport]
        [Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            void BindToHandler(IntPtr bindContext, ref Guid handlerId, ref Guid interfaceId, out IntPtr result);
            void GetParent(out IShellItem parent);
            void GetDisplayName(uint format, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        }
    }
}
