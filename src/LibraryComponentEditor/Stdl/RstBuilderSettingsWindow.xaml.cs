using System;
using System.ComponentModel;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using LibraryComponentEditor.Files;

namespace LibraryComponentEditor.Stdl
{
    public partial class RstBuilderSettingsWindow : Window
    {
        private readonly RstBuilderSettings _settings;
        private StdlBackgroundRun<RstBuilderCompatibility> _run;
        private bool _closed;
        internal string BuilderPath { get; private set; }

        internal RstBuilderSettingsWindow(RstBuilderSettings settings, string storedPath, string error)
        {
            _settings = settings;
            InitializeComponent();
            PathInput.Text = storedPath;
            RefreshCompatibilityMessage();
            if (!string.IsNullOrEmpty(error))
                ErrorText.Text = error;
            Closed += (sender, args) =>
            {
                _closed = true;
                _run?.Cancel();
            };
        }

        private string CompatibleMessage(string version) =>
            $"RstBuilder {version}. Совместимость с STDL {RstBuilderRunner.StdlVersion} подтверждена.";

        private void RefreshCompatibilityMessage()
        {
            if (ErrorText == null)
                return;
            try
            {
                string version = RstBuilderCompatibility.CachedVersion(PathInput.Text);
                ErrorText.Text = version == null
                    ? $"Укажите файл из официального комплекта STDL SDK. Требуется поддержка STDL {RstBuilderRunner.StdlVersion}. Путь сохраняется для текущего пользователя Windows."
                    : CompatibleMessage(version);
            }
            catch (Exception error) when (Expected(error))
            {
                ErrorText.Text = error.GetBaseException().Message;
            }
        }

        private void PathChanged(object sender, TextChangedEventArgs args) => RefreshCompatibilityMessage();

        private void Browse(object sender, RoutedEventArgs args)
        {
            var dialog = new OpenFileDialog
            {
                Title = "Выбрать RstBuilder.exe",
                Filter = "RstBuilder.exe|RstBuilder.exe",
                CheckFileExists = true,
                Multiselect = false
            };
            if (RstBuilderSettings.IsAvailable(PathInput.Text))
                dialog.InitialDirectory = Path.GetDirectoryName(PathInput.Text);
            if (dialog.ShowDialog(this) == true)
            {
                PathInput.Text = dialog.FileName;
                BeginCheck(save: false);
            }
        }

        private void CheckCompatibility(object sender, RoutedEventArgs args) => BeginCheck(save: false);
        private void Save(object sender, RoutedEventArgs args) => BeginCheck(save: true);

        private void SetBusy(bool busy)
        {
            PathInput.IsEnabled = BrowseButton.IsEnabled = CheckButton.IsEnabled = SaveButton.IsEnabled = !busy;
        }

        private void BeginCheck(bool save)
        {
            if (_run != null || _closed)
                return;
            string path = PathInput.Text.Trim();
            // Report trivial invalid paths synchronously without launching anything.
            if (!RstBuilderSettings.IsAvailable(path))
            {
                ErrorText.Text = "Выберите существующий файл RstBuilder.exe из комплекта STDL SDK.";
                return;
            }
            var run = _run = new StdlBackgroundRun<RstBuilderCompatibility>();
            SetBusy(true);
            ErrorText.Text = $"Проверка совместимости с STDL {RstBuilderRunner.StdlVersion}…";

            run.Start(Dispatcher, token => RstBuilderCompatibility.OpenVerified(path, token),
                (current, task) => CompleteCheck(current, task, save), verified => verified.Dispose());
        }

        private void CompleteCheck(StdlBackgroundRun<RstBuilderCompatibility> run, Task<RstBuilderCompatibility> task, bool save)
        {
            try
            {
                if (_closed || run.IsCancellationRequested)
                    return;
                var verified = task.GetAwaiter().GetResult();
                ErrorText.Text = CompatibleMessage(verified.Version);
                if (save)
                {
                    BuilderPath = _settings.SavePath(verified);
                    DialogResult = true;
                }
            }
            catch (Exception error) when (Expected(error))
            {
                ErrorText.Text = "Совместимость RstBuilder не подтверждена. " + error.GetBaseException().Message;
            }
            finally
            {
                _run = null;
                if (!_closed)
                    SetBusy(false);
            }
        }

        private static bool Expected(Exception error) => FileErrors.IsExpected(error.GetBaseException()) ||
            error is Win32Exception || error is TimeoutException || error is ArgumentException ||
            error is InvalidOperationException || error is NotSupportedException;
    }
}
