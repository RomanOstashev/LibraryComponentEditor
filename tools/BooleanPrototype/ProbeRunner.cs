using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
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
                    using (var native = new NativeProbe(nativePath))
                    {
                        foreach (var test in ProbeCases.Create())
                        {
                            cancellation.ThrowIfCancellationRequested();
                            var path = Path.Combine(folder, test.Name);
                            Directory.CreateDirectory(path);
                            ProbeReport.WriteFixture(path, test);
                            var first = native.Calculate(test.A, test.B, test.Operation, test.Repair);
                            var timings = new double[Repeats];
                            bool passed = test.Matches(first.Info) && ValidMesh(first);
                            for (int i = 0; i < Repeats; i++)
                            {
                                cancellation.ThrowIfCancellationRequested();
                                var clock = Stopwatch.StartNew();
                                var result = native.Calculate(test.A, test.B, test.Operation, test.Repair);
                                clock.Stop();
                                timings[i] = clock.Elapsed.TotalMilliseconds;
                                passed &= test.Matches(result.Info) && ValidMesh(result);
                            }
                            success &= passed;
                            if (first.Info.Status == 0 && ValidMesh(first)) ProbeReport.WriteMesh(path, first);
                            var info = first.Info;
                            Array.Sort(timings);
                            double median = (timings[Repeats / 2 - 1] + timings[Repeats / 2]) / 2;
                            string fmt(double d) => ProbeReport.Number(d);
                            string link = test.Lua == null ? "" : $"<br><a href=\"{test.Name}/script.lua\">script.lua</a> · <a href=\"{test.Name}/parameters.json\">parameters.json</a>";
                            string image = info.Status == 0 && ValidMesh(first) ? $"<a href=\"{test.Name}/preview.obj\">OBJ</a><br><img src=\"{test.Name}/top.svg\"><img src=\"{test.Name}/iso.svg\">" : "—";
                            rows.Add($"<tr><td>{test.Name}{link}<br>{ProbeReport.Html(test.Notes)}</td><td>{(passed ? "PASS" : "FAIL")} — {ProbeReport.Status(info.Status)}</td>" +
                                $"<td>A {info.RawA} → {info.InputA} / {info.MergesA}; B {info.RawB} → {info.InputB} / {info.MergesB}; result {info.Result}</td>" +
                                $"<td>{fmt(test.ExpectedVolume)} / {fmt(info.Volume)}</td><td>{fmt(info.SizeX)} × {fmt(info.SizeY)} × {fmt(info.SizeZ)}</td>" +
                                $"<td>{fmt(median)} / {fmt(timings.Last())}</td><td>{image}</td></tr>");
                            Console.WriteLine($"{test.Name}: {(passed ? "PASS" : "FAIL")}; status={info.Status}; volume={fmt(info.Volume)}; median={fmt(median)} ms");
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
        private static bool ValidMesh(ProbeResult result)
        {
            if (result.Info.Status != 0) return result.Points.Length == 0 && result.Indices.Length == 0;
            if (result.Points.Length == 0 || result.Indices.Length == 0 ||
                !result.Points.All(p => !double.IsNaN(p) && !double.IsInfinity(p)) ||
                !result.Indices.All(i => i >= 0 && i < result.Info.Vertices)) return false;
            var edges = new HashSet<(int From, int To)>();
            for (int i = 0; i < result.Indices.Length; i += 3)
            {
                int a = result.Indices[i], b = result.Indices[i + 1], c = result.Indices[i + 2];
                if (a == b || a == c || b == c || !edges.Add((a, b)) || !edges.Add((b, c)) || !edges.Add((c, a))) return false;
            }
            return edges.All(edge => edges.Contains((edge.To, edge.From)));
        }
    }
}
