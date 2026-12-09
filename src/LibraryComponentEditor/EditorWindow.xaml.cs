using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ModelingWorkspace;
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
        private ConstructionModel _shownConstructionModel;

        public EditorWindow()
        {
            InitializeComponent();
            SourcesPane.ConstructionsChanged += ShowConstructionModel;
            SourcesPane.ParametersSaved += ReloadInspector;
            ModelingTools.PreviewRequested += ShowPreviewDraft;
            ModelingDraft.DraftChanged += UpdateDraftPreview;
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

            _parametersPath = dialog.CreatedParametersPath;
            ShowInspector(dialog.CreatedMetadata);
            SourcesPane.OpenTemplate(_parametersPath);
            InspectorTabs.SelectedItem = MetadataTab;
            ShowModelingDraft(null);
            ModelingTools.Visibility = Visibility.Visible;
        }

        private void ShowPreviewDraft()
        {
            if (ModelingDraft.Draft == null)
                ShowModelingDraft(BoxPreview.CreateDraft());
            else
                ShowModelingDraft(null);
        }

        private void ShowModelingDraft(ConstructionDraft draft)
        {
            InspectorTabs.Visibility = draft == null ? Visibility.Visible : Visibility.Collapsed;
            ModelingDraft.ShowDraft(draft);
        }

        private void UpdateDraftPreview()
        {
            string error = "";
            var preview = ModelingDraft.Draft?.BuildPreview(out error);
            Scene.ShowDraft(preview);
            ModelingDraft.ShowError(error);
        }

        private void ShowConstructionModel(ConstructionModel model, string status)
        {
            if (!ReferenceEquals(model, _shownConstructionModel))
            {
                _shownConstructionModel = model;
                Constructions.ShowModel(model);
            }

            ConstructionSourceStatus.Text = status;
            ConstructionSourceStatus.Visibility = string.IsNullOrEmpty(status) ? Visibility.Collapsed : Visibility.Visible;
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
            SourcesPane.Refresh();
        }

        internal void CloseFromHost()
        {
            _closingFromHost = true;
            Close();
        }

        protected override void OnClosing(CancelEventArgs args)
        {
            base.OnClosing(args);
            if (!args.Cancel && !_closingFromHost)
                args.Cancel = !SourcesPane.ConfirmClose();
        }

        protected override void OnClosed(EventArgs args)
        {
            SourcesPane.Close();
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
