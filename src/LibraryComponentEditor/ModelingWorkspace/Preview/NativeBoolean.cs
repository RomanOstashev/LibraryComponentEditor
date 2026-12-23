using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Media.Media3D;

namespace LibraryComponentEditor.ModelingWorkspace
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeBooleanInfo
    {
        internal int Status, RawA, RawB, InputA, InputB, Result, MergesA, MergesB, Vertices, Triangles;
        internal double Volume, SizeX, SizeY, SizeZ;
    }

    internal sealed class NativeBooleanMesh
    {
        internal NativeBooleanMesh(MeshGeometry3D mesh, bool missingTriangle = false)
        {
            Points = mesh.Positions.SelectMany(p => new[] { p.X, p.Y, p.Z }).ToArray();
            Indices = mesh.TriangleIndices.Skip(missingTriangle ? 3 : 0).ToArray();
        }
        internal double[] Points { get; }
        internal int[] Indices { get; }
    }

    internal sealed class NativeBooleanResult
    {
        internal NativeBooleanResult(NativeBooleanInfo info, double[] points, int[] indices)
        {
            Info = info; Points = points; Indices = indices;
        }
        internal NativeBooleanInfo Info { get; }
        internal double[] Points { get; }
        internal int[] Indices { get; }
    }

    internal sealed class NativeBoolean : IDisposable
    {
        private const uint SearchDllLoadDir = 0x100, SearchSystem32 = 0x800;
        private IntPtr _module;
        private readonly Run _run;
        private readonly Info _info;
        private readonly Copy _copy;
        private readonly Free _free;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr Run([In] double[] a, int va, [In] int[] ia, int ta,
            [In] double[] b, int vb, [In] int[] ib, int tb, int operation, int repair);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Info(IntPtr result, out NativeBooleanInfo info);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Copy(IntPtr result, [Out] double[] points, int pointCount, [Out] int[] indices, int indexCount);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void Free(IntPtr result);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryEx(string path, IntPtr reserved, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true, SetLastError = true)]
        private static extern IntPtr GetProcAddress(IntPtr module, string name);
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool FreeLibrary(IntPtr module);

        internal NativeBoolean(string path)
        {
            _module = LoadLibraryEx(Path.GetFullPath(path), IntPtr.Zero, SearchDllLoadDir | SearchSystem32);
            if (_module == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                _run = Bind<Run>("LceProbeRun"); _info = Bind<Info>("LceProbeInfo");
                _copy = Bind<Copy>("LceProbeCopy"); _free = Bind<Free>("LceProbeFree");
            }
            catch { Dispose(); throw; }
        }
        private T Bind<T>(string name) where T : class
        {
            var entry = GetProcAddress(_module, name);
            if (entry == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            return (T)(object)Marshal.GetDelegateForFunctionPointer(entry, typeof(T));
        }
        internal NativeBooleanResult Calculate(NativeBooleanMesh a, NativeBooleanMesh b, int operation, bool repair)
        {
            if (_module == IntPtr.Zero) throw new ObjectDisposedException(nameof(NativeBoolean));
            var result = _run(a.Points, a.Points.Length / 3, a.Indices, a.Indices.Length / 3,
                b.Points, b.Points.Length / 3, b.Indices, b.Indices.Length / 3, operation, repair ? 1 : 0);
            if (result == IntPtr.Zero) throw new InvalidOperationException("Native calculation failed.");
            try
            {
                if (_info(result, out NativeBooleanInfo info) == 0) throw new InvalidOperationException("Missing result information.");
                if (info.Status != 0) return new NativeBooleanResult(info, Array.Empty<double>(), Array.Empty<int>());
                var points = new double[checked(info.Vertices * 3)];
                var indices = new int[checked(info.Triangles * 3)];
                if (_copy(result, points, points.Length, indices, indices.Length) == 0)
                    throw new InvalidOperationException("Could not copy the resulting mesh.");
                return new NativeBooleanResult(info, points, indices);
            }
            finally { _free(result); }
        }
        public void Dispose()
        {
            if (_module == IntPtr.Zero) return;
            FreeLibrary(_module);
            _module = IntPtr.Zero;
        }
    }
}
