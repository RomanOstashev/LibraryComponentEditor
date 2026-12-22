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
        private bool _exporting;
        internal bool CanRun => _hasTemplate && _run == null;

        internal event Action ValidationRequested;
        internal event Action<bool> OperationAvailabilityChanged;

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
            _exporting = false;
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
            $"STDL {RstBuilderRunner.StdlVersion}: проверяются сохранённые файлы с диска. RST не создаётся.";

        private void UpdateNotice() => SourceNotice.Text = _notice +
            (_sourcesChanged ? " Сохранённые исходники изменились. " +
                (_exporting ? "Повторите экспорт." : "Повторите проверку.") : "");

        internal void MarkSourcesChanged()
        {
            if (!_hasRun)
                return;
            _sourcesChanged = true;
            UpdateNotice();
        }

        internal void RequestValidation()
        {
            if (CanRun)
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
            OperationAvailabilityChanged?.Invoke(_hasTemplate && !busy);
        }

        internal void StartOperation(string builder, string parameters, string script, bool hasDraft,
            string outputPath = null, bool replaceExisting = false)
        {
            if (!CanRun)
                return;

            var run = new CancellationTokenSource();
            _run = run;
            _hasRun = true;
            _exporting = outputPath != null;
            _sourcesChanged = false;
            _notice = (_exporting
                ? $"STDL {RstBuilderRunner.StdlVersion}: экспортируются сохранённые файлы с диска в {outputPath}."
                : ScopeNotice) + $" Снимок на момент запуска ({DateTime.Now:HH:mm:ss})."
                + (hasDraft ? " Несохранённые изменения не учитываются." : "")
                + " Поведение стиля проверяется в Renga.";
            SourceNotice.ToolTip = builder;
            UpdateNotice();
            ExitCodeText.Text = "—";
            StatusText.Text = _exporting ? "Экспорт выполняется…" : "Выполняется…";
            ResultText.Text = "";
            SetBusy(true);

            // The plugin can be invoked from a host that does not install a WPF synchronization
            // context for the caller. Always dispatch completion to this view's owning STA.
            var dispatcher = Dispatcher;
            var token = run.Token;
            Task.Run(() => RstBuilderRunner.Execute(builder, parameters, script, token, outputPath, replaceExisting), token)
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
                // Publishing is the commit point: a completed export must not be reported
                // as cancelled merely because the user clicked Cancel before UI completion.
                bool published = task.Status == TaskStatus.RanToCompletion && task.Result.ExportedPath != null;
                if (!published && (run.IsCancellationRequested || task.IsCanceled))
                {
                    if (task.IsFaulted)
                        _ = task.Exception;
                    StatusText.Text = _exporting ? "Экспорт отменён" : "Проверка отменена";
                    return;
                }
                var result = task.GetAwaiter().GetResult();
                SourceNotice.ToolTip = $"{SourceNotice.ToolTip}\nRstBuilder {result.BuilderVersion}: STDL {RstBuilderRunner.StdlVersion} подтверждена.";
                ExitCodeText.Text = result.ExitCode.ToString();
                StatusText.Text = _exporting
                    ? (published ? "RST создан" : "Экспорт не выполнен")
                    : (result.ExitCode == 0 ? "Ошибок не обнаружено" : "Проверка не пройдена");
                if (result.GeometryWarning != null)
                    StatusText.Text = published ? "RST создан (есть предупреждение LCE)" : "Есть предупреждение LCE";
                string output = result.Output.Trim();
                string errors = result.Errors.Trim();
                ResultText.Text = output + (output.Length > 0 && errors.Length > 0 ? Environment.NewLine : "") + errors;
                if (ResultText.Text.Length == 0)
                    ResultText.Text = result.ExitCode == 0 ? "Сборщик не сообщил об ошибках." : "Сборщик не вернул сообщение.";
                if (_exporting)
                    ResultText.Text = (published ? $"Создан файл: {result.ExportedPath}" :
                        "Новый RST не создан. Предыдущий файл не изменён.") + Environment.NewLine + ResultText.Text;
                ResultText.Text += Environment.NewLine + Environment.NewLine +
                    $"RstBuilder {result.BuilderVersion}: совместимость с STDL {RstBuilderRunner.StdlVersion} подтверждена.";
                if (result.GeometryWarning != null)
                    ResultText.Text += Environment.NewLine + Environment.NewLine +
                        "Предупреждение LCE: " + result.GeometryWarning;
            }
            catch (Exception error) when (FileErrors.IsExpected(error) || error is Win32Exception ||
                error is InvalidOperationException || error is TimeoutException || error is ArgumentException ||
                error is NotSupportedException || error is AggregateException)
            {
                if (ReferenceEquals(_run, run))
                {
                    StatusText.Text = _exporting ? "Экспорт не выполнен" : "Проверку выполнить не удалось";
                    ResultText.Text = (_exporting ? "Новый RST не создан. " : "") + error.GetBaseException().Message;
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
