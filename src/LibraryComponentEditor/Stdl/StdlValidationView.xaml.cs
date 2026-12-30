using System;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using LibraryComponentEditor.Files;

namespace LibraryComponentEditor.Stdl
{
    public partial class StdlValidationView : UserControl
    {
        private StdlBackgroundRun<RstBuilderResult> _run;
        private bool _hasTemplate;
        private bool _hasRun;
        private bool _sourcesChanged;
        private string _notice;
        private bool _exporting;
        private StdlSourceStamp _stamp;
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
            _stamp = null;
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
            $"STDL {RstBuilderRunner.StdlVersion}: проверка сохранённых исходников с диска. RST не создаётся.";

        private void UpdateNotice() => SourceNotice.Text = _notice +
            (_sourcesChanged ? " Сохранённые исходники изменились. " +
                (_exporting ? "Повторите экспорт." : "Повторите проверку.") : "");

        internal void MarkSourcesChanged()
        {
            if (!_hasRun || _sourcesChanged || _stamp == null || _stamp.MatchesCurrent())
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
            StatusText.Text = _exporting ? "Отмена экспорта…" : "Отмена проверки…";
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
            RstExportTarget target = null)
        {
            if (!CanRun)
                return;

            _hasRun = true;
            _exporting = target != null;
            StdlSourceSnapshot snapshot;
            try
            {
                // Capture before the background compatibility probe or a later UI save.
                snapshot = new StdlSourceSnapshot(parameters, script);
                _stamp = snapshot.Stamp;
            }
            catch (Exception error) when (FileErrors.IsExpected(error) || error is ArgumentException || error is NotSupportedException)
            {
                ReportStartFailure(_exporting, error);
                return;
            }
            var run = _run = new StdlBackgroundRun<RstBuilderResult>();
            _sourcesChanged = false;
            _notice = (_exporting
                ? $"STDL {RstBuilderRunner.StdlVersion}: экспорт сохранённых исходников в {target.Path}."
                : ScopeNotice) + $" Снимок на момент запуска ({DateTime.Now:HH:mm:ss})."
                + (hasDraft ? " Несохранённые изменения не учитываются." : "")
                + " Поведение стиля проверяется в Renga.";
            SourceNotice.ToolTip = builder;
            UpdateNotice();
            ExitCodeText.Text = "—";
            StatusText.Text = _exporting ? "Экспорт выполняется…" : "Проверка выполняется…";
            ResultText.Text = "";
            SetBusy(true);

            run.Start(Dispatcher, token => RstBuilderRunner.Execute(builder, snapshot, token, target),
                CompleteValidation, disposeInput: snapshot.Dispose);
        }

        internal void ReportStartFailure(bool exporting, Exception error)
        {
            _hasRun = true;
            _stamp = null;
            _exporting = exporting;
            _sourcesChanged = false;
            _notice = exporting ? "Экспорт RST не запущен." : ScopeNotice;
            SourceNotice.ToolTip = null;
            UpdateNotice();
            ExitCodeText.Text = "—";
            ShowFailure(error);
            SetBusy(false);
        }

        private void ShowFailure(Exception error)
        {
            StatusText.Text = _exporting ? "Экспорт не выполнен" : "Проверка не выполнена";
            ResultText.Text = (_exporting ? "Новый RST не создан. " : "") +
                (error is System.IO.IOException ? error.Message : error.GetBaseException().Message);
        }

        private void CompleteValidation(StdlBackgroundRun<RstBuilderResult> run, Task<RstBuilderResult> task)
        {
            try
            {
                // A new template (or a new run) may have replaced this run.
                if (!ReferenceEquals(_run, run))
                    return;
                // Publishing is the commit point: a completed export must not be reported
                // as cancelled merely because the user clicked Cancel before UI completion.
                bool published = task.Status == TaskStatus.RanToCompletion && task.Result.ExportedPath != null;
                // A late Cancel must never hide a completed fault (in particular the
                // recovery path of a displaced RST). Cooperative cancellation has its own task state.
                if (task.IsCanceled || (!published && task.Status == TaskStatus.RanToCompletion && run.IsCancellationRequested))
                {
                    StatusText.Text = _exporting ? "Экспорт отменён" : "Проверка отменена";
                    return;
                }
                ShowResult(task.GetAwaiter().GetResult(), published);
                MarkSourcesChanged();
            }
            catch (Exception error) when (FileErrors.IsExpected(error) || error is Win32Exception ||
                error is InvalidOperationException || error is TimeoutException || error is ArgumentException ||
                error is NotSupportedException || error is AggregateException)
            {
                if (ReferenceEquals(_run, run))
                    ShowFailure(error);
            }
            finally
            {
                if (ReferenceEquals(_run, run))
                {
                    _run = null;
                    SetBusy(false);
                }
            }
        }

        private void ShowResult(RstBuilderResult result, bool published)
        {
            SourceNotice.ToolTip = $"{SourceNotice.ToolTip}\nRstBuilder {result.BuilderVersion}: STDL {RstBuilderRunner.StdlVersion} подтверждена.";
            ExitCodeText.Text = result.ExitCode.ToString();
            StatusText.Text = _exporting
                ? (published ? "RST создан" : "Экспорт не выполнен")
                : (result.ExitCode == 0 ? "Ошибок не обнаружено" : "Проверка не пройдена");
            if (result.GeometryWarning != null)
                StatusText.Text = published ? "RST создан. Предупреждение LCE" : "Проверка пройдена. Предупреждение LCE";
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
    }
}
