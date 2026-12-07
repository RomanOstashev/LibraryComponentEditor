using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using LibraryComponentEditor.ParametersJson;
using LibraryComponentEditor.SourceEditor;

namespace LibraryComponentEditor
{
    public partial class EditorWindow : Window
    {
        private const uint NoZOrder = 0x0004;
        private const uint NoActivate = 0x0010;
        private WindowState _stateBeforeMinimize = WindowState.Normal;
        private string _parametersPath;
        private bool _closingFromHost;

        public EditorWindow()
        {
            InitializeComponent();
            ParametersSource.SourceSaved += ReloadInspector;
            ParametersDocument.Saved += ParametersFileSaved;
        }

        private void PaneTabHeadersSizeChanged(object sender, SizeChangedEventArgs args)
        {
            if (((FrameworkElement)sender).TemplatedParent != InspectorTabs)
                return;

            Thickness border = InspectorTabs.BorderThickness;
            double contentWidth = Math.Max(Math.Ceiling(args.NewSize.Width), ParameterLists.MinWidth);
            InspectorColumn.MinWidth = contentWidth + border.Left + border.Right;
        }

        private void OpenNewStyleDialog(object sender, RoutedEventArgs args)
        {
            if (!ConfirmDiscardSourceChanges())
                return;

            var dialog = new NewStyleTemplateWindow { Owner = this };
            if (dialog.ShowDialog() != true)
                return;

            _parametersPath = dialog.CreatedParametersPath;
            ShowInspector(dialog.CreatedMetadata);
            ParametersSource.SetFile(_parametersPath, isLua: false);
            LuaSource.SetFile(StyleTemplateFiles.GetScriptPath(_parametersPath), isLua: true);
            InspectorTabs.SelectedItem = MetadataTab;
        }

        private void ShowInspector(StyleMetadata metadata)
        {
            StyleMetadataEditor.SetTemplate(_parametersPath, metadata);
            ParameterLists.SetTemplate(_parametersPath);
            Ports.SetTemplate(_parametersPath);
        }

        private void ReloadInspector()
        {
            ShowInspector(StyleTemplateFiles.ReadMetadata(_parametersPath));
        }

        private void ParametersFileSaved(string path)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => ParametersSource.Refresh(path)));
        }

        private void SourceTabChanged(object sender, SelectionChangedEventArgs args)
        {
            if (!ReferenceEquals(sender, args.OriginalSource))
                return;

            (SourcesPane?.SelectedContent as SourceTextEditor)?.Refresh();
            CommandManager.InvalidateRequerySuggested();
        }

        protected override void OnActivated(EventArgs args)
        {
            base.OnActivated(args);
            ParametersSource.Refresh();
            LuaSource.Refresh();
        }

        private bool ConfirmDiscardSourceChanges()
        {
            return (!ParametersSource.HasChanges && !LuaSource.HasChanges)
                || ConfirmationWindow.Confirm(this, "Несохранённые изменения",
                    "Есть несохранённые правки исходного кода. Отбросить их?", "Отбросить");
        }

        internal void CloseFromHost()
        {
            _closingFromHost = true;
            Close();
        }

        protected override void OnClosing(CancelEventArgs args)
        {
            base.OnClosing(args);
            if (args.Cancel || _closingFromHost || (!ParametersSource.HasChanges && !LuaSource.HasChanges))
                return;

            var choice = ConfirmationWindow.Choose(this, "Несохранённые изменения",
                "Вы хотите сохранить изменения исходного кода?", "Сохранить", "Не сохранять");
            args.Cancel = choice == ConfirmationChoice.Cancel
                || (choice == ConfirmationChoice.Confirm && !TrySaveSources());
        }

        private bool TrySaveSources()
        {
            foreach (TabItem tab in SourcesPane.Items)
            {
                if (((SourceTextEditor)tab.Content).TrySave())
                    continue;

                SourcesPane.SelectedItem = tab;
                return false;
            }

            return true;
        }

        protected override void OnClosed(EventArgs args)
        {
            ParametersDocument.Saved -= ParametersFileSaved;
            LuaSource.Close();
            base.OnClosed(args);
        }

        internal void ShowOnHostMonitor(IntPtr hostWindow)
        {
            var area = System.Windows.Forms.Screen.FromHandle(hostWindow).WorkingArea;
            var handle = new WindowInteropHelper(this).EnsureHandle();

            // Set the restore bounds in screen pixels before maximizing the unowned window.
            // This also works for monitors left of the primary display or with different DPI.
            if (!SetWindowPos(handle, IntPtr.Zero, area.Left + area.Width / 8, area.Top + area.Height / 8,
                area.Width * 3 / 4, area.Height * 3 / 4, NoZOrder | NoActivate))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            WindowState = WindowState.Maximized;
            Show();
        }

        protected override void OnStateChanged(EventArgs args)
        {
            base.OnStateChanged(args);
            if (WindowState != WindowState.Minimized)
                _stateBeforeMinimize = WindowState;
        }

        internal void BringToFront()
        {
            if (WindowState == WindowState.Minimized)
                WindowState = _stateBeforeMinimize;
            Activate();
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y,
            int width, int height, uint flags);
    }
}
