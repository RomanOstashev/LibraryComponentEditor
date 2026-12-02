using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Xml;
using Microsoft.Win32.SafeHandles;

namespace LibraryComponentEditor
{
    public partial class EditorWindow : Window
    {
        private const uint NoZOrder = 0x0004;
        private const uint NoActivate = 0x0010;
        private static readonly System.Windows.Input.Cursor VerticalSplitterCursor =
            CursorInteropHelper.Create(new SharedCursorHandle(Cursors.VSplit.Handle));
        private static readonly System.Windows.Input.Cursor HorizontalSplitterCursor =
            CursorInteropHelper.Create(new SharedCursorHandle(Cursors.HSplit.Handle));

        private WindowState _stateBeforeMinimize = WindowState.Normal;
        private string _parametersPath;

        public EditorWindow()
        {
            InitializeComponent();
            ConstructionSplitter.Cursor = VerticalSplitterCursor;
            InspectorSplitter.Cursor = VerticalSplitterCursor;
            SourcesSplitter.Cursor = HorizontalSplitterCursor;
        }

        private void PaneTabHeadersSizeChanged(object sender, SizeChangedEventArgs args)
        {
            if (((FrameworkElement)sender).TemplatedParent != InspectorTabs)
                return;

            Thickness border = InspectorTabs.BorderThickness;
            InspectorColumn.MinWidth = Math.Ceiling(args.NewSize.Width) + border.Left + border.Right;
        }

        private void OpenNewStyleDialog(object sender, RoutedEventArgs args)
        {
            var dialog = new NewStyleTemplateWindow { Owner = this };
            if (dialog.ShowDialog() != true)
                return;

            _parametersPath = null;
            StyleMetadata metadata = dialog.CreatedMetadata;
            MetadataNameInput.Text = metadata.DefaultName;
            MetadataDescriptionInput.Text = metadata.Description;
            MetadataVersionInput.Text = metadata.Version;
            MetadataAuthorInput.Text = metadata.Author;
            _parametersPath = dialog.CreatedParametersPath;

            MetadataFields.IsEnabled = true;
            MetadataStatus.Text = "";
            InspectorTabs.SelectedItem = MetadataTab;
        }

        private void MetadataChanged(object sender, TextChangedEventArgs args)
        {
            if (_parametersPath == null)
                return;

            var metadata = new StyleMetadata
            {
                DefaultName = MetadataNameInput.Text,
                Description = MetadataDescriptionInput.Text,
                Version = MetadataVersionInput.Text,
                Author = MetadataAuthorInput.Text
            };
            try
            {
                StyleTemplateFiles.UpdateMetadata(_parametersPath, metadata);
                MetadataStatus.Text = "";
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is XmlException)
            {
                MetadataStatus.Text = "Не удалось сохранить метаданные. " + error.Message;
            }
        }

        internal void ShowOnHostMonitor(IntPtr hostWindow)
        {
            var area = Screen.FromHandle(hostWindow).WorkingArea;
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

        private sealed class SharedCursorHandle : SafeHandleZeroOrMinusOneIsInvalid
        {
            public SharedCursorHandle(IntPtr handle) : base(ownsHandle: false)
            {
                SetHandle(handle);
            }

            protected override bool ReleaseHandle() => true;
        }
    }
}
