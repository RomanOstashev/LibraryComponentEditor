using System;
using System.IO;
using System.Runtime.InteropServices;
using FILETIME = System.Runtime.InteropServices.ComTypes.FILETIME;
using Microsoft.Win32.SafeHandles;

namespace LibraryComponentEditor.Setup
{
    internal static class ObsoleteBackup
    {
        internal static string Remove(string directory)
        {
            try
            {
                DeleteDirectory(directory);
                return null;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                // Publication already succeeded. Do not report a clean-up error as a failed install.
                // This GUID directory does not match the .rndesc name and is not an active plugin.
                return "Новая версия установлена, но не удалось удалить старую резервную копию. " +
                    "Удалите её вручную после проверки: " + directory + Environment.NewLine + error.Message;
            }
        }

        private static void DeleteDirectory(string directory)
        {
            RejectReparsePoint(directory, File.GetAttributes(directory));
            foreach (var entry in Directory.GetFileSystemEntries(directory))
            {
                var attributes = File.GetAttributes(entry);
                RejectReparsePoint(entry, attributes);
                if ((attributes & FileAttributes.Directory) != 0)
                    DeleteDirectory(entry);
                else
                {
                    if ((attributes & FileAttributes.ReadOnly) != 0)
                        ClearReadOnly(entry);
                    File.Delete(entry);
                }
            }
            Directory.Delete(directory);
        }

        private static void RejectReparsePoint(string path, FileAttributes attributes)
        {
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Не удалена ссылка или точка повторной обработки: " + path);
        }

        private static void ClearReadOnly(string path)
        {
            // Inspect and modify attributes through the same handle. In particular, never clear
            // ReadOnly on a hardlink: it would also change that file outside the obsolete backup.
            const uint readAttributes = 0x80, writeAttributes = 0x100;
            const uint shareReadWrite = 3, openExisting = 3, openReparsePoint = 0x00200000;
            using (var handle = CreateFile(path, readAttributes | writeAttributes, shareReadWrite,
                IntPtr.Zero, openExisting, openReparsePoint, IntPtr.Zero))
            {
                if (handle.IsInvalid || !GetFileInformationByHandle(handle, out var information))
                    throw new IOException("Не удалось безопасно проверить атрибуты файла: " + path);
                var attributes = (FileAttributes)information.Attributes;
                RejectReparsePoint(path, attributes);
                if (information.Links != 1)
                    throw new IOException("Не изменены атрибуты файла с несколькими жёсткими ссылками: " + path);

                // FileBasicInfo: zero timestamps preserve the existing times.
                attributes &= ~FileAttributes.ReadOnly;
                var basic = new FileBasicInformation
                {
                    Attributes = (uint)(attributes == 0 ? FileAttributes.Normal : attributes)
                };
                if (!SetFileInformationByHandle(handle, 0, ref basic, (uint)Marshal.SizeOf(typeof(FileBasicInformation))))
                    throw new IOException("Не удалось снять атрибут «только чтение»: " + path);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FileInformation
        {
            internal uint Attributes;
            internal FILETIME CreationTime, AccessTime, WriteTime;
            internal uint VolumeSerialNumber, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FileBasicInformation
        {
            internal long CreationTime, AccessTime, WriteTime, ChangeTime;
            internal uint Attributes;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security,
            uint creation, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInformation information);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetFileInformationByHandle(SafeFileHandle handle, int informationClass,
            ref FileBasicInformation information, uint size);
    }
}
