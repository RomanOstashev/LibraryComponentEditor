using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.Serialization;
using System.Text;
using System.Threading.Tasks;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal sealed class LuaDiagnostics : IDisposable
    {
        private static readonly string WorkerPath = Path.Combine(
            Path.GetDirectoryName(typeof(LuaDiagnostics).Assembly.Location),
            "LuaParser", "LibraryComponentEditor.LuaParser.exe");

        private Process _worker;
        private string _lastText;
        private LuaAnalysis _lastAnalysis;

        internal string Check(string text) => Analyze(text).Diagnostic;

        internal LuaAnalysis Analyze(string text)
        {
            if (_lastAnalysis != null && text == _lastText)
                return _lastAnalysis;

            try
            {
                if (_worker?.HasExited == true)
                    StopWorker(force: false);
                var worker = _worker ?? (_worker = StartWorker());
                var request = Task.Run(() => Exchange(worker, text));
                if (!request.Wait(TimeSpan.FromSeconds(15)))
                    throw new TimeoutException("Парсер Lua не ответил за 15 секунд.");

                _lastAnalysis = LuaAnalysis.Deserialize(request.GetAwaiter().GetResult());
                _lastText = text;
                return _lastAnalysis;
            }
            catch (Exception error) when (IsWorkerFailure(error.GetBaseException()))
            {
                StopWorker(force: true);
                _lastText = null;
                _lastAnalysis = null;
                return LuaAnalysis.FromError("Не удалось проверить синтаксис Lua. " + error.GetBaseException().Message);
            }
        }

        private static Process StartWorker()
        {
            // Renga's CLR and WPF stay in the host process. The parser loads its own dependencies.
            return Process.Start(new ProcessStartInfo(WorkerPath)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.ASCII
            });
        }

        private static byte[] Exchange(Process worker, string text)
        {
            worker.StandardInput.WriteLine(Convert.ToBase64String(Encoding.UTF8.GetBytes(text)));
            string response = worker.StandardOutput.ReadLine();
            if (response == null)
                throw new EndOfStreamException("Процесс парсера Lua завершился до ответа.");
            return Convert.FromBase64String(response);
        }

        private static bool IsWorkerFailure(Exception error) =>
            error is IOException || error is Win32Exception || error is InvalidOperationException
            || error is TimeoutException || error is FormatException || error is SerializationException;

        private void StopWorker(bool force)
        {
            var worker = _worker;
            _worker = null;
            if (worker == null)
                return;

            try
            {
                using (worker)
                using (var input = worker.StandardInput)
                using (worker.StandardOutput)
                {
                    if (worker.HasExited)
                        return;
                    if (!force)
                    {
                        input.Close();
                        if (worker.WaitForExit(1000))
                            return;
                    }
                    worker.Kill();
                    worker.WaitForExit(1000);
                }
            }
            catch (Exception error) when (IsWorkerFailure(error))
            {
                // The process can exit between the status check and the close.
            }
        }

        public void Dispose()
        {
            StopWorker(force: false);
            _lastText = null;
            _lastAnalysis = null;
        }
    }
}
