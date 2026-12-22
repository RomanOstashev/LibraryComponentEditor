using System;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using LibraryComponentEditor.Files;

namespace LibraryComponentEditor.Stdl
{
    public partial class StdlValidationWindow : Window
    {
        private readonly string _builder;
        private readonly string _parameters;
        private readonly string _script;
        private CancellationTokenSource _cancellation = new CancellationTokenSource();
        private bool _started;
        private bool _closed;

        internal StdlValidationWindow(string builder, string parameters, string script, bool hasDraft)
        {
            _builder = builder;
            _parameters = parameters;
            _script = script;
            InitializeComponent();
            SourceNotice.Text = $"Проверяется сохранённая версия parameters.json и script.lua с диска (STDL {RstBuilderValidator.StdlVersion})."
                + (hasDraft ? " Несохранённые изменения не учитываются." : "")
                + " RST не создаётся. Поведение стиля проверяется в Renga.";
        }

        private async void StartValidation(object sender, RoutedEventArgs args)
        {
            if (_started || _closed)
                return;
            _started = true;
            var cancellation = _cancellation;
            try
            {
                var result = await Task.Run(() => RstBuilderValidator.Validate(_builder, _parameters, _script, cancellation.Token));
                if (_closed)
                    return;
                ExitCodeText.Text = result.ExitCode.ToString();
                StatusText.Text = result.ExitCode == 0 ? "Ошибок не обнаружено" : "Проверка не пройдена";
                string output = result.Output.Trim();
                string errors = result.Errors.Trim();
                ResultText.Text = (output.Length == 0 ? "" : output)
                    + (output.Length > 0 && errors.Length > 0 ? Environment.NewLine : "") + errors;
                if (ResultText.Text.Length == 0)
                    ResultText.Text = result.ExitCode == 0 ? "Сборщик не сообщил об ошибках." : "Сборщик не вернул сообщение.";
            }
            catch (OperationCanceledException) { }
            catch (Exception error) when (FileErrors.IsExpected(error) || error is Win32Exception ||
                error is InvalidOperationException || error is TimeoutException || error is ArgumentException ||
                error is NotSupportedException || error is AggregateException)
            {
                if (!_closed)
                {
                    StatusText.Text = "Проверку выполнить не удалось";
                    ResultText.Text = error.GetBaseException().Message;
                }
            }
            finally
            {
                _cancellation = null;
                cancellation.Dispose();
                if (!_closed)
                {
                    Progress.Visibility = Visibility.Collapsed;
                    CloseButton.Content = "Закрыть";
                }
            }
        }

        protected override void OnClosed(EventArgs args)
        {
            _closed = true;
            _cancellation?.Cancel();
            if (!_started)
            {
                _cancellation?.Dispose();
                _cancellation = null;
            }
            base.OnClosed(args);
        }
    }
}
