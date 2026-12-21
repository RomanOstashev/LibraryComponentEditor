using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace LibraryComponentEditor
{
    public partial class EditorWindow : Window
    {
        private const uint NoZOrder = 0x0004;
        private const uint NoActivate = 0x0010;
        private WindowState _stateBeforeMinimize = WindowState.Normal;
        private bool _closingFromHost;
        private bool _closing;
        private bool _closed;

        public EditorWindow()
        {
            InitializeComponent();
            SourcesPane.ConstructionsChanged += ShowConstructionModel;
            SourcesPane.ModelingAvailabilityChanged += UpdateModelingActions;
            SourcesPane.ParametersSaved += ReloadInspector;
            SourcesPane.ObjectContextSourceChanged += StyleMetadataEditor.RefreshObjectContext;
            SourcesPane.ParametersDraftChanged += StyleMetadataEditor.ClearDraftCompatibilityWarning;
            StyleMetadataEditor.ChangeSaved += SourcesPane.RecordParametersChange;
            ParameterLists.ChangeSaved += SourcesPane.RecordParametersChange;
            ParameterLists.PrepareReferenceEdit = SourcesPane.PrepareParameterReferenceEdit;
            ParameterLists.LinkedChangeSaved += SourcesPane.RecordLinkedParameterChange;
            Ports.ChangeSaved += (before, after, undo, redo) =>
            {
                SourcesPane.RecordParametersChange(before, after, undo, redo);
                ConfigurePipeTab(ModelingDraft.Draft);
            };
            Ports.PrepareScriptEdit = SourcesPane.PreparePortScriptEdit;
            Ports.RequireCleanPortDraft = () =>
            {
                if (ModelingDraft.Draft?.IsPort == true && HasDraftChanges)
                    throw new IOException("Сначала завершите или отмените правку в карточке порта.");
            };
            Ports.LinkedChangeSaved += (before, after, undo, redo, script) =>
            {
                if (ModelingDraft.Draft?.IsPort == true)
                    ShowModelingDraft(null);
                SourcesPane.RecordLinkedParameterChange(before, after, undo, redo, script);
                Constructions.RestorePortSelection(redo?.Name);
                RefreshPortMarker();
                UpdateModelingActions();
            };
            Ports.RequireUnplacedPort = SourcesPane.RequirePortWithoutLuaReferences;
            Ports.PortSelectionChanged += () =>
            {
                RefreshPortMarker();
                UpdatePortTool();
            };
            ModelingTools.PortRequested += RequestPortPlacement;
            ModelingTools.PrimitiveRequested += ShowPrimitiveDraft;
            ModelingTools.SolidActionRequested += RequestSolidAction;
            ModelingDraft.DraftChanged += UpdateDraftPreview;
            ModelingDraft.DraftTabRequested += SelectModelingTab;
            ModelingDraft.PlacementTabLeft += () =>
            {
                if (Scene.IsPickingWorkPlanePoint)
                    StopWorkPlanePicking();
            };
            ModelingDraft.PrimitiveEditFinished += ApplyPrimitiveEdit;
            ModelingDraft.PortEditFinished += QueuePortEdit;
            ModelingDraft.InitialPortApplyRequested += ApplyModelingDraft;
            ModelingDraft.CommitFieldInput = CommitFieldInput;
            ModelingDraft.ReassignPort = ReassignPortPlacement;
            SizeTrials.Changed += ApplyTrials;
            ModelingDraft.WorkPlanePointRequested += ToggleWorkPlanePoint;
            Scene.WorkPlanePointRequested += ApplyWorkPlanePoint;
            Scene.PortPointRequested += ApplyPortPoint;
            Scene.ResolvePortSurface = ResolvePortSurface;
            ModelingDraft.ApplyRequested += ApplyModelingDraft;
            ModelingDraft.CancelRequested += CancelModelingDraft;
            Constructions.SelectionRequested += ActivateConstructionSelection;
            Scene.SelectionRequested += SelectSceneBody;
            Scene.PortSelectionRequested += SelectScenePort;
        }

        private void InspectorTabsLoaded(object sender, RoutedEventArgs args)
        {
            InspectorTabs.ApplyTemplate();
            if (!(InspectorTabs.Template.FindName("TabHeaders", InspectorTabs) is FrameworkElement headers))
                return;

            headers.SizeChanged -= InspectorHeadersSizeChanged;
            headers.SizeChanged += InspectorHeadersSizeChanged;
            FitInspectorColumn(headers.ActualWidth);
        }

        private void InspectorHeadersSizeChanged(object sender, SizeChangedEventArgs args) =>
            FitInspectorColumn(args.NewSize.Width);

        private void FitInspectorColumn(double headerWidth)
        {
            Thickness border = InspectorTabs.BorderThickness;
            double contentWidth = Math.Max(Math.Ceiling(headerWidth), ParameterLists.MinWidth);
            InspectorColumn.MinWidth = contentWidth + border.Left + border.Right;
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
                    bool canClose = ConfirmPortDraftDiscard() && SourcesPane.ConfirmClose();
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
