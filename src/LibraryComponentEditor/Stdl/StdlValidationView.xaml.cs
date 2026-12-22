using System;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using LibraryComponentEditor.Files;

namespace LibraryComponentEditor.Stdl
{
    public partial class StdlValidationView : UserControl
    {
        private CancellationTokenSource _run;
        private bool _hasTemplate;
        private bool _hasRun;
        private bool _sourcesChanged;
        private string _notice;

        internal event Action ValidationRequested;
        internal event Action<bool> ValidationAvailabilityChanged;

        public StdlValidationView()
        {
            InitializeComponent();
            Reset(false);
        }

        internal void Reset(bool hasTemplate)
        {
            var previous = _run;
            _run = null;
            previous?.Cancel();
            _hasTemplate = hasTemplate;
            _hasRun = false;
            _sourcesChanged = false;
            ExitCodeText.Text = "—";
            StatusText.Text = hasTemplate ? "Проверка ещё не выполнялась" : "Откройте шаблон стиля";
            ResultText.Text = "";
            SourceNotice.ToolTip = null;
            _notice = ScopeNotice;
            UpdateNotice();
            SetBusy(false);
        }

        private static string ScopeNotice =>
            $"STDL {RstBuilderValidator.StdlVersion}: проверяются сохранённые файлы с диска. RST не создаётся.";

        private void UpdateNotice() => SourceNotice.Text = _notice +
            (_sourcesChanged ? " Сохранённые исходники изменились. Повторите проверку." : "");

        internal void MarkSourcesChanged()
        {
            if (!_hasRun)
                return;
            _sourcesChanged = true;
            UpdateNotice();
        }

        internal void RequestValidation()
        {
            if (_hasTemplate && _run == null)
                ValidationRequested?.Invoke();
        }

        internal bool CancelRun()
        {
            if (_run == null)
                return false;
            _run.Cancel();
            CancelButton.IsEnabled = false;
            StatusText.Text = "Отменяется…";
            return true;
        }

        private void CancelValidation(object sender, RoutedEventArgs args) => CancelRun();

        private void SetBusy(bool busy)
        {
            Progress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            CancelButton.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            CancelButton.IsEnabled = busy;
            ValidationAvailabilityChanged?.Invoke(_hasTemplate && !busy);
        }

        internal void StartValidation(string builder, string parameters, string script, bool hasDraft)
        {
            if (!_hasTemplate || _run != null)
                return;

            var run = new CancellationTokenSource();
            _run = run;
            _hasRun = true;
            _sourcesChanged = false;
            _notice = ScopeNotice + $" Снимок на момент запуска ({DateTime.Now:HH:mm:ss})."
                + (hasDraft ? " Несохранённые изменения не учитываются." : "")
                + " Поведение стиля проверяется в Renga.";
            SourceNotice.ToolTip = builder;
            UpdateNotice();
            ExitCodeText.Text = "—";
            StatusText.Text = "Выполняется…";
            ResultText.Text = "";
            SetBusy(true);

            // The plugin can be invoked from a host that does not install a WPF synchronization
            // context for the caller. Always dispatch completion to this view's owning STA.
            var dispatcher = Dispatcher;
            var token = run.Token;
            Task.Run(() => RstBuilderValidator.Validate(builder, parameters, script, token), token)
                .ContinueWith(task => PostCompletion(dispatcher, run, task), TaskScheduler.Default);
        }

        private void PostCompletion(Dispatcher dispatcher, CancellationTokenSource run, Task<RstBuilderResult> task)
        {
            if (!dispatcher.HasShutdownStarted && !dispatcher.HasShutdownFinished)
            {
                try
                {
                    var operation = dispatcher.BeginInvoke(DispatcherPriority.Normal,
                        new Action(() => CompleteValidation(run, task)));
                    if (operation.Status != DispatcherOperationStatus.Aborted)
                        return;
                }
                catch (InvalidOperationException) { }
            }

            // The owner has closed. Observe any failure and release the run without touching WPF.
            if (task.IsFaulted)
                _ = task.Exception;
            run.Dispose();
        }

        private void CompleteValidation(CancellationTokenSource run, Task<RstBuilderResult> task)
        {
            try
            {
                // A new template (or a new run) may have replaced this run.
                if (!ReferenceEquals(_run, run))
                {
                    if (task.IsFaulted)
                        _ = task.Exception;
                    return;
                }
                if (run.IsCancellationRequested || task.IsCanceled)
                {
                    if (task.IsFaulted)
                        _ = task.Exception;
                    StatusText.Text = "Проверка отменена";
                    return;
                }
                var result = task.GetAwaiter().GetResult();
                ExitCodeText.Text = result.ExitCode.ToString();
                StatusText.Text = result.ExitCode == 0 ? "Ошибок не обнаружено" : "Проверка не пройдена";
                string output = result.Output.Trim();
                string errors = result.Errors.Trim();
                ResultText.Text = output + (output.Length > 0 && errors.Length > 0 ? Environment.NewLine : "") + errors;
                if (ResultText.Text.Length == 0)
                    ResultText.Text = result.ExitCode == 0 ? "Сборщик не сообщил об ошибках." : "Сборщик не вернул сообщение.";
            }
            catch (Exception error) when (FileErrors.IsExpected(error) || error is Win32Exception ||
                error is InvalidOperationException || error is TimeoutException || error is ArgumentException ||
                error is NotSupportedException || error is AggregateException)
            {
                if (ReferenceEquals(_run, run))
                {
                    StatusText.Text = "Проверку выполнить не удалось";
                    ResultText.Text = error.GetBaseException().Message;
                }
            }
            finally
            {
                if (ReferenceEquals(_run, run))
                {
                    _run = null;
                    SetBusy(false);
                }
                run.Dispose();
            }
        }
    }
}
