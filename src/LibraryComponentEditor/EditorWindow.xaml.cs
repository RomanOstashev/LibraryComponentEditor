using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor
{
    public partial class EditorWindow : Window
    {
        private const uint NoZOrder = 0x0004;
        private const uint NoActivate = 0x0010;
        private WindowState _stateBeforeMinimize = WindowState.Normal;
        private string _parametersPath;
        private bool _closingFromHost;
        private bool _closing;
        private bool _closed;

        public EditorWindow()
        {
            InitializeComponent();
            SourcesPane.ConstructionsChanged += ShowConstructionModel;
            SourcesPane.ModelingAvailabilityChanged += UpdateModelingActions;
            SourcesPane.ParametersSaved += ReloadInspector;
            StyleMetadataEditor.ChangeSaved += SourcesPane.RecordParametersChange;
            ParameterLists.ChangeSaved += SourcesPane.RecordParametersChange;
            Ports.ChangeSaved += SourcesPane.RecordParametersChange;
            ModelingTools.BlockRequested += ShowBlockDraft;
            ModelingDraft.DraftChanged += UpdateDraftPreview;
            ModelingDraft.ApplyRequested += ApplyModelingDraft;
            ModelingDraft.CancelRequested += CancelModelingDraft;
            Constructions.SelectionRequested += ActivateConstructionSelection;
            Scene.SelectionRequested += SelectSceneBody;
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
            if (!SourcesPane.ConfirmTemplateChange())
                return;

            var dialog = new NewStyleTemplateWindow { Owner = this };
            if (dialog.ShowDialog() != true)
                return;

            ShowTemplate(dialog.Template);
        }

        private void OpenExistingStyleDialog(object sender, RoutedEventArgs args)
        {
            if (!SourcesPane.ConfirmTemplateChange())
                return;

            string folder;
            try
            {
                string initialFolder = _parametersPath == null ? null : Path.GetDirectoryName(_parametersPath);
                folder = FolderPicker.Show(new WindowInteropHelper(this).Handle, initialFolder);
            }
            catch (Exception error) when (error is COMException || FileErrors.IsExpected(error))
            {
                ShowTemplateOpenError("Не удалось выбрать папку. " + error.Message);
                return;
            }

            if (folder != null && !TryOpenTemplate(folder, out string message))
                ShowTemplateOpenError(message);
        }

        private void ShowTemplateOpenError(string message)
        {
            MessageBox.Show(this, message, "Открытие шаблона стиля", MessageBoxButton.OK, MessageBoxImage.Error);
        }

        internal bool TryOpenTemplate(string folder, out string message)
        {
            StyleTemplate template;
            try
            {
                template = StyleTemplateFiles.Load(folder);
            }
            catch (Exception error) when (FileErrors.IsExpected(error) || error is ArgumentException || error is NotSupportedException)
            {
                message = "Не удалось открыть шаблон. " + error.Message;
                return false;
            }
            ShowTemplate(template);
            message = "";
            return true;
        }

        private void ShowTemplate(StyleTemplate template)
        {
            ShowModelingDraft(null);
            _parametersPath = template.ParametersPath;
            ShowInspector(template.Metadata);
            SourcesPane.OpenTemplate(template);
            RestoreConstructionSelection(null, templateSelected: true);
            InspectorTabs.SelectedItem = MetadataTab;
            ModelingTools.Visibility = Visibility.Visible;
        }

        protected override void OnPreviewKeyDown(KeyEventArgs args)
        {
            base.OnPreviewKeyDown(args);

            bool redo = args.Key == Key.Y;
            if (!args.Handled && (args.Key == Key.Z || redo) && Keyboard.Modifiers == ModifierKeys.Control
                && CanMoveHistoryFrom(args.OriginalSource, redo))
            {
                args.Handled = true;
                MoveHistory(redo);
                return;
            }

            if (args.Handled || ModelingDraft.Draft == null || Keyboard.Modifiers != ModifierKeys.None)
                return;

            if (args.Key == Key.Escape)
            {
                args.Handled = true;
                CancelModelingDraft();
            }
            else if (args.Key == Key.Enter && args.OriginalSource is Visual origin && ModelingDraft.IsAncestorOf(origin))
            {
                // A focused button handles Enter according to its label.
                if (origin is Button)
                    return;
                args.Handled = true;
                ApplyModelingDraft();
            }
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

        protected override void OnActivated(EventArgs args)
        {
            base.OnActivated(args);
            if (!_closing && !_closed)
                SourcesPane.Refresh();
        }

        internal void CloseFromHost()
        {
            if (!Dispatcher.CheckAccess())
            {
                if (!Dispatcher.HasShutdownStarted)
                    Dispatcher.BeginInvoke(DispatcherPriority.Send, new Action(CloseFromHost));
                return;
            }

            _closingFromHost = true;
            if (!_closing && !_closed && !Dispatcher.HasShutdownStarted)
                Close();
        }

        protected override void OnClosing(CancelEventArgs args)
        {
            _closing = true;
            try
            {
                base.OnClosing(args);
                if (!args.Cancel && !_closingFromHost)
                {
                    bool canClose = SourcesPane.ConfirmClose();
                    args.Cancel = !_closingFromHost && !canClose;
                }
            }
            finally
            {
                _closing = false;
            }
        }

        protected override void OnClosed(EventArgs args)
        {
            _closed = true;
            try
            {
                SourcesPane.Close();
            }
            finally
            {
                base.OnClosed(args);
            }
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
