using System;
using System.IO;
using System.Threading;
using Renga;

namespace LceBooleanPrototype
{
    // Deliberately separate, opt-in experimental plug-in. No Modeling commands or user template mutations.
    public sealed class ProbePlugin : IPlugin
    {
        private CancellationTokenSource _cancellation;
        private Thread _thread;
        public bool Initialize(string pluginFolder)
        {
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LibraryComponentEditor", "BooleanPrototype");
            string folder = Path.Combine(root, DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            _cancellation = new CancellationTokenSource();
            var token = _cancellation.Token;
            _thread = new Thread(() =>
            {
                try { ProbeRunner.Run(folder, token); }
                catch (Exception error)
                {
                    try { Directory.CreateDirectory(folder); File.WriteAllText(Path.Combine(folder, "error.txt"), error.ToString()); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }) { IsBackground = true, Name = "LCE D01 probe" };
            _thread.SetApartmentState(ApartmentState.STA);
            try { _thread.Start(); return true; }
            catch { _thread = null; _cancellation.Dispose(); _cancellation = null; return false; }
        }
        public void Stop()
        {
            _cancellation?.Cancel();
            // Only small bounded fixture operations are performed. Finish the current native call before unloading.
            _thread?.Join();
            _thread = null;
            _cancellation?.Dispose();
            _cancellation = null;
        }
    }
}
