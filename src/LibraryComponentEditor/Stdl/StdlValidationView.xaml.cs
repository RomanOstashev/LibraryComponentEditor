using System;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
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

        private void RequestValidation(object sender, RoutedEventArgs args)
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
            CheckStdlButton.IsEnabled = _hasTemplate && !busy;
        }

        internal async void StartValidation(string builder, string parameters, string script, bool hasDraft)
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

            try
            {
                var result = await Task.Run(() => RstBuilderValidator.Validate(builder, parameters, script, run.Token));
                if (!ReferenceEquals(_run, run))
                    return;
                if (run.IsCancellationRequested)
                {
                    StatusText.Text = "Проверка отменена";
                    return;
                }
                ExitCodeText.Text = result.ExitCode.ToString();
                StatusText.Text = result.ExitCode == 0 ? "Ошибок не обнаружено" : "Проверка не пройдена";
                string output = result.Output.Trim();
                string errors = result.Errors.Trim();
                ResultText.Text = output + (output.Length > 0 && errors.Length > 0 ? Environment.NewLine : "") + errors;
                if (ResultText.Text.Length == 0)
                    ResultText.Text = result.ExitCode == 0 ? "Сборщик не сообщил об ошибках." : "Сборщик не вернул сообщение.";
            }
            catch (OperationCanceledException)
            {
                if (ReferenceEquals(_run, run))
                    StatusText.Text = "Проверка отменена";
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
