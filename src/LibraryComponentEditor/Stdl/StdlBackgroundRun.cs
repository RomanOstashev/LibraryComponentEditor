using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace LibraryComponentEditor.Stdl
{
    internal sealed class StdlBackgroundRun<T>
    {
        private readonly CancellationTokenSource _source = new CancellationTokenSource();
        private readonly CancellationToken _token;

        internal StdlBackgroundRun() => _token = _source.Token;
        internal bool IsCancellationRequested => _token.IsCancellationRequested;

        internal void Cancel()
        {
            try { _source.Cancel(); }
            catch (ObjectDisposedException) { } // The dispatcher may already have abandoned this run.
        }

        // A Renga host may not install a WPF synchronization context. Completion always goes
        // through the owning dispatcher, with cleanup even if shutdown aborts the callback.
        internal void Start(Dispatcher dispatcher, Func<CancellationToken, T> work,
            Action<StdlBackgroundRun<T>, Task<T>> complete, Action<T> disposeResult = null, Action disposeInput = null)
        {
            Task.Run(() => work(_token), _token).ContinueWith(task =>
            {
                int released = 0;
                Action release = () =>
                {
                    if (Interlocked.Exchange(ref released, 1) != 0)
                        return;
                    try
                    {
                        if (task.Status == TaskStatus.RanToCompletion)
                            disposeResult?.Invoke(task.Result);
                        else if (task.IsFaulted)
                            _ = task.Exception;
                    }
                    finally
                    {
                        try { disposeInput?.Invoke(); }
                        finally { _source.Dispose(); }
                    }
                };
                if (!dispatcher.HasShutdownStarted && !dispatcher.HasShutdownFinished)
                {
                    try
                    {
                        var operation = dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
                        {
                            try { complete(this, task); }
                            finally { release(); }
                        }));
                        operation.Aborted += (sender, args) => release();
                        if (operation.Status != DispatcherOperationStatus.Aborted)
                            return;
                    }
                    catch (InvalidOperationException) { }
                }
                release();
            }, TaskScheduler.Default);
        }
    }
}
