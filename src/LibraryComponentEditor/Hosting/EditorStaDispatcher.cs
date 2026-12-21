using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace LibraryComponentEditor.Hosting
{
    // Do not install a WPF dispatcher/message hook on Renga's native UI thread.
    // The editor owns this dispatcher and drains its shutdown before Renga unloads the plugin.
    internal sealed class EditorStaDispatcher
    {
        private readonly Thread _thread;
        private readonly TaskCompletionSource<Dispatcher> _ready =
            new TaskCompletionSource<Dispatcher>(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _stopRequested;

        internal EditorStaDispatcher()
        {
            _thread = new Thread(Run) { IsBackground = true, Name = "LCE editor UI" };
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();
        }

        private void Run()
        {
            try
            {
                _ready.SetResult(Dispatcher.CurrentDispatcher);
            }
            catch (Exception error)
            {
                _ready.TrySetException(error);
                return;
            }

            Dispatcher.Run();
        }

        internal void Invoke(Action action)
        {
            if (Volatile.Read(ref _stopRequested) != 0)
                return;
            var dispatcher = _ready.Task.GetAwaiter().GetResult();
            try
            {
                dispatcher.Invoke(() =>
                {
                    if (Volatile.Read(ref _stopRequested) == 0)
                        action();
                });
            }
            catch (OperationCanceledException) when (Volatile.Read(ref _stopRequested) != 0)
            {
                // A concurrent Stop cancelled a queued activation.
            }
        }

        internal void Stop(Action close)
        {
            if (Interlocked.Exchange(ref _stopRequested, 1) != 0)
                return;
            var dispatcher = _ready.Task.GetAwaiter().GetResult();
            void Shutdown()
            {
                try
                {
                    close();
                }
                finally
                {
                    dispatcher.InvokeShutdown();
                }
            }

            if (dispatcher.CheckAccess())
            {
                Shutdown();
                return;
            }

            try
            {
                dispatcher.Invoke(Shutdown);
            }
            finally
            {
                _thread.Join();
            }
        }
    }
}
