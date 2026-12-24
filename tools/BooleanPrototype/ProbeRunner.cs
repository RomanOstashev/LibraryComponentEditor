using LibraryComponentEditor.ModelingWorkspace;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace LceBooleanPrototype
{
    public static class ProbeRunner
    {
        private const int Repeats = 20;
        public static bool Run(string folder) => Run(folder, CancellationToken.None);
        internal static bool Run(string folder, CancellationToken cancellation)
        {
            Directory.CreateDirectory(folder);
            var rows = new List<string>();
            string nativePath = Path.Combine(Path.GetDirectoryName(typeof(ProbeRunner).Assembly.Location), "LceBooleanProbeNative.dll");
            using (var process = Process.GetCurrentProcess())
            {
                process.Refresh();
                long before = process.WorkingSet64;
                string header = $"Host: {process.ProcessName} (PID {process.Id}); x64: {Environment.Is64BitProcess}\n" +
                    $"Native DLL: {nativePath}\nRun (UTC): {DateTime.UtcNow:O}\n";
                File.WriteAllText(Path.Combine(folder, "started.txt"), header);
                bool success = true;
                try
                {
                    header += $"DLL size: {new FileInfo(nativePath).Length:N0} bytes\n";
                    using (var native = new NativeBoolean(nativePath))
                    {
                        foreach (var test in ProbeCases.Create())
                        {
                            cancellation.ThrowIfCancellationRequested();
                            var path = Path.Combine(folder, test.Name);
                            Directory.CreateDirectory(path);
                            ProbeReport.WriteFixture(path, test);
                            var first = native.Calculate(test.A, test.B, test.Operation, test.Repair);
                            var timings = new double[Repeats];
                            bool firstMeshValid = ProbeMeshValidation.Matches(first);
                            bool passed = test.Matches(first.Info) && firstMeshValid;
                            if (test.CheckCorruptCopies) passed &= ProbeMeshValidation.RejectsCorruptCopies(first);
                            for (int i = 0; i < Repeats; i++)
                            {
                                cancellation.ThrowIfCancellationRequested();
                                var clock = Stopwatch.StartNew();
                                var result = native.Calculate(test.A, test.B, test.Operation, test.Repair);
                                clock.Stop();
                                timings[i] = clock.Elapsed.TotalMilliseconds;
                                passed &= test.Matches(result.Info) && ProbeMeshValidation.Matches(result);
                            }
                            success &= passed;
                            if (first.Info.Status == 0 && firstMeshValid) ProbeReport.WriteMesh(path, first);
                            var info = first.Info;
                            Array.Sort(timings);
                            double median = (timings[Repeats / 2 - 1] + timings[Repeats / 2]) / 2;
                            rows.Add(ProbeReport.CaseRow(test, info, passed, firstMeshValid, median, timings[timings.Length - 1]));
                            Console.WriteLine($"{test.Name}: {(passed ? "PASS" : "FAIL")}; status={info.Status}; volume={ProbeReport.Number(info.Volume)}; median={ProbeReport.Number(median)} ms");
                        }
                    }
                }
                catch (Exception error)
                {
                    success = false;
                    header += "\n" + error.ToString();
                }
                process.Refresh();
                header += $"\nProcess working set before/after: {before:N0} / {process.WorkingSet64:N0} bytes (not a leak measurement).\n" +
                    $"{Repeats} warm repetitions per case; measured input conversion, Boolean result and mesh copy (excludes file output).";
                ProbeReport.Write(folder, header, rows, success);
                return success;
            }
        }
    }
}
