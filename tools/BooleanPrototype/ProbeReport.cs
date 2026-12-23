using LibraryComponentEditor.ModelingWorkspace;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

namespace LceBooleanPrototype
{
    internal static class ProbeReport
    {
        private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
        internal static string Number(double n) => n.ToString("0.######", Culture);
        internal static string Html(string s) => WebUtility.HtmlEncode(s ?? "");
        internal static void WriteFixture(string path, ProbeCase test)
        {
            if (test.Lua == null) return;
            File.WriteAllText(Path.Combine(path, "parameters.json"),
                "{\"metadata\":{\"defaultName\":\"LCE D01 " + test.Name + "\",\"description\":\"Boolean prototype comparison\",\"version\":\"1.0.0\",\"author\":\"LCE\"},\"styleParameters\":[],\"ports\":[]}", new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(path, "script.lua"), test.Lua, new UTF8Encoding(false));
        }
        internal static void WriteMesh(string path, NativeBooleanResult mesh)
        {
            using (var file = new StreamWriter(Path.Combine(path, "preview.obj"), false, new UTF8Encoding(false)))
            {
                for (int i = 0; i < mesh.Points.Length; i += 3)
                    file.WriteLine(FormattableString.Invariant($"v {mesh.Points[i]:R} {mesh.Points[i + 1]:R} {mesh.Points[i + 2]:R}"));
                for (int i = 0; i < mesh.Indices.Length; i += 3)
                    file.WriteLine(FormattableString.Invariant($"f {mesh.Indices[i] + 1} {mesh.Indices[i + 1] + 1} {mesh.Indices[i + 2] + 1}"));
            }
            // Top and isometric diagnostic projections. OBJ retains the actual mesh for interactive inspection.
            File.WriteAllText(Path.Combine(path, "top.svg"), Projection(mesh, false));
            File.WriteAllText(Path.Combine(path, "iso.svg"), Projection(mesh, true));
        }
        private static string Projection(NativeBooleanResult mesh, bool isometric)
        {
            var vertices = Enumerable.Range(0, mesh.Info.Vertices).Select(i =>
            {
                double x = mesh.Points[3 * i], y = mesh.Points[3 * i + 1], z = mesh.Points[3 * i + 2];
                return isometric ? (X: (x - y) * 0.8660254037844386, Y: (x + y) * 0.5 - z, Depth: x + y + z) : (X: x, Y: -y, Depth: z);
            }).ToArray();
            double minX = vertices.Min(v => v.X), maxX = vertices.Max(v => v.X), minY = vertices.Min(v => v.Y), maxY = vertices.Max(v => v.Y);
            double scale = 200 / Math.Max(maxX - minX, Math.Max(maxY - minY, 1));
            string Point(int index) => Number(10 + (vertices[index].X - minX) * scale) + "," + Number(10 + (vertices[index].Y - minY) * scale);
            var svg = new StringBuilder("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 220 220\" width=\"220\" height=\"220\"><rect width=\"220\" height=\"220\" fill=\"#f0f3f5\"/>");
            var triangles = Enumerable.Range(0, mesh.Info.Triangles).Select(i => new[] { mesh.Indices[3 * i], mesh.Indices[3 * i + 1], mesh.Indices[3 * i + 2] })
                .OrderBy(t => vertices[t[0]].Depth + vertices[t[1]].Depth + vertices[t[2]].Depth);
            foreach (var t in triangles)
                svg.Append("<polygon points=\"").Append(string.Join(" ", t.Select(Point))).Append("\" fill=\"#8cb0c4\" stroke=\"#617c8a\" stroke-width=\"0.35\"/>");
            return svg.Append("</svg>").ToString();
        }
        internal static string CaseRow(ProbeCase test, NativeBooleanInfo info, bool passed, bool meshValid, double median, double maximum)
        {
            string link = test.Lua == null ? "" : $"<br><a href=\"{test.Name}/script.lua\">script.lua</a> · <a href=\"{test.Name}/parameters.json\">parameters.json</a>";
            string image = info.Status == 0 && meshValid ? $"<a href=\"{test.Name}/preview.obj\">OBJ</a><br><img src=\"{test.Name}/top.svg\"><img src=\"{test.Name}/iso.svg\">" : "—";
            return $"<tr><td>{test.Name}{link}<br>{Html(test.Notes)}</td><td>{(passed ? "PASS" : "FAIL")} — {Status(info.Status)}</td>" +
                $"<td>A {info.RawA} → {info.InputA} / {info.MergesA}; B {info.RawB} → {info.InputB} / {info.MergesB}; result {info.Result}</td>" +
                $"<td>{Number(test.ExpectedVolume)} / {Number(info.Volume)}</td><td>{Number(info.SizeX)} × {Number(info.SizeY)} × {Number(info.SizeZ)}</td>" +
                $"<td>{Number(median)} / {Number(maximum)}</td><td>{image}</td></tr>";
        }
        internal static string Status(int status) => status == 0 ? "solid" : status == 1 ? "empty" : status == 2 ? "invalid input" : "error " + status;
        internal static void Write(string folder, string header, IList<string> rows, bool success)
        {
            var html = "<!doctype html><meta charset=\"utf-8\"><title>LCE D01 prototype</title>" +
                "<style>body{font:15px system-ui;margin:28px;color:#19232c}table{border-collapse:collapse}td,th{padding:10px;border:1px solid #ccc;vertical-align:top}img{width:180px}pre{white-space:pre-wrap}</style>" +
                "<h1>LCE D01 — Manifold 3.3.2</h1><p>" + (success ? "All checks passed" : "Not all checks passed") + "</p><pre>" + Html(header) + "</pre>" +
                "<table><thead><tr><th>Case</th><th>Result</th><th>Input status raw → repaired / merges</th><th>Expected / actual volume (mm³)</th><th>Bounds (mm)</th><th>Warm repeat ms median / max</th><th>Geometry</th></tr></thead><tbody>" +
                string.Join("\n", rows) + "</tbody></table><p>Projections are approximate diagnostics; OBJ contains the native output mesh. Empty and invalid are distinct results. The matching STDL fixtures use Renga's own geometry functions; successful probe results do not prove Renga equivalence.</p>";
            File.WriteAllText(Path.Combine(folder, "report.html"), html, new UTF8Encoding(false));
        }
    }
}
