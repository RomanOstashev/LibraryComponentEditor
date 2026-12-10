using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.ModelingWorkspace;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor
{
    public partial class EditorWindow : Window
    {
        private const double DraftPaneMinimumWidth = 190;
        private const double DraftPaneMinimumHeight = 150;
        private const uint NoZOrder = 0x0004;
        private const uint NoActivate = 0x0010;
        private WindowState _stateBeforeMinimize = WindowState.Normal;
        private string _parametersPath;
        private bool _closingFromHost;
        private bool _closing;
        private bool _closed;
        private ConstructionModel _shownConstructionModel;
        private Guid? _selectionBeforeDraft;
        private bool _templateSelectedBeforeDraft;
        private readonly double _constructionMinWidth;
        private GridLength _draftRowHeight = new GridLength(1, GridUnitType.Star);

        public EditorWindow()
        {
            InitializeComponent();
            _constructionMinWidth = ConstructionColumn.MinWidth;
            SourcesPane.ConstructionsChanged += ShowConstructionModel;
            SourcesPane.ModelingAvailabilityChanged += UpdateModelingActions;
            SourcesPane.ParametersSaved += ReloadInspector;
            ModelingTools.BlockRequested += ShowBlockDraft;
            ModelingTools.RemovalRequested += RemoveSelectedConstruction;
            ModelingTools.UndoRequested += UndoModeling;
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

        private void ShowBlockDraft()
        {
            if (ModelingDraft.Draft == null)
                OpenModelingDraft(BoxPreview.CreateDraft(SourcesPane.LuaText));
            else
                CancelModelingDraft();
        }

        private void EditBlock(Guid id)
        {
            if (ModelingDraft.Draft != null)
                return;
            var values = SourcesPane.GetEditableBlock(id);
            if (values != null)
                OpenModelingDraft(BoxPreview.CreateDraft(SourcesPane.LuaText, id, values));
        }

        private void SelectSceneBody(Guid? id)
        {
            Constructions.RestoreSelection(id, templateSelected: !id.HasValue);
            ActivateConstructionSelection();
        }

        private void ActivateConstructionSelection()
        {
            if (_closing || _closed)
                return;

            var id = Constructions.SelectedNodeId;
            var draft = ModelingDraft.Draft;
            if (draft != null)
            {
                if (draft.TargetId == id)
                    return;
                if (draft.HasChanges && !ConfirmationWindow.Confirm(this, "Несохранённое построение",
                    "Отбросить изменения в параметрах тела и сменить выбор?", "Отбросить"))
                {
                    RestoreConstructionSelection(_selectionBeforeDraft, _templateSelectedBeforeDraft);
                    return;
                }
                ShowModelingDraft(null);
            }
            Scene.SelectBody(id);
            if (id.HasValue)
                EditBlock(id.Value);
            UpdateModelingActions();
        }

        private void RestoreConstructionSelection(Guid? id, bool templateSelected = false)
        {
            Constructions.RestoreSelection(id, templateSelected);
            Scene.SelectBody(Constructions.SelectedNodeId);
            UpdateModelingActions();
        }

        private void OpenModelingDraft(ConstructionDraft draft)
        {
            _selectionBeforeDraft = Constructions.SelectedNodeId;
            _templateSelectedBeforeDraft = Constructions.IsTemplateSelected;
            ShowModelingDraft(draft);
        }

        private void ApplyModelingDraft()
        {
            var draft = ModelingDraft.Draft;
            if (draft == null)
                return;

            if (draft.BuildPreview(out var values, out var error) == null)
            {
                ModelingDraft.ShowError(error);
                return;
            }

            if (!SourcesPane.TryApplyBlock(draft.SourceText, draft.TargetId, values, out var id, out error))
            {
                ModelingDraft.ShowError(error);
                return;
            }

            ShowModelingDraft(null);
            RestoreConstructionSelection(id);
        }

        private void CancelModelingDraft()
        {
            if (ModelingDraft.Draft == null)
                return;
            ShowModelingDraft(null);
            RestoreConstructionSelection(_selectionBeforeDraft, _templateSelectedBeforeDraft);
        }

        protected override void OnPreviewKeyDown(KeyEventArgs args)
        {
            base.OnPreviewKeyDown(args);

            if (!args.Handled && args.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control
                && CanUndoModelingFrom(args.OriginalSource))
            {
                args.Handled = true;
                UndoModeling();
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

        private void ShowModelingDraft(ConstructionDraft draft)
        {
            var previousTarget = ModelingDraft.Draft?.TargetId;
            bool wasOpen = ModelingDraft.Draft != null;
            bool open = draft != null;
            if (open != wasOpen)
            {
                if (open)
                {
                    ModelingDraftRow.Height = _draftRowHeight;
                    ModelingDraftRow.MinHeight = DraftPaneMinimumHeight;
                }
                else
                {
                    _draftRowHeight = ModelingDraftRow.Height;
                    ModelingDraftRow.MinHeight = 0;
                    ModelingDraftRow.Height = new GridLength(0);
                }
                ConstructionColumn.MinWidth = open ? Math.Max(DraftPaneMinimumWidth, _constructionMinWidth) : _constructionMinWidth;
                ModelingDraftSplitter.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            }
            ModelingDraft.ShowDraft(draft);
            if (previousTarget != draft?.TargetId)
                RefreshAcceptedGeometry();
        }

        private void UpdateDraftPreview()
        {
            string error = "";
            var preview = ModelingDraft.Draft?.BuildPreview(out error);
            Scene.ShowDraft(preview);
            ModelingDraft.SetCanApply(preview != null);
            ModelingDraft.ShowError(error);
            UpdateModelingActions();
        }

        private void ShowConstructionModel(ConstructionModel model, string status)
        {
            if (!ReferenceEquals(model, _shownConstructionModel))
            {
                _shownConstructionModel = model;
                Constructions.ShowModel(model);
                RefreshAcceptedGeometry();
                Scene.SelectBody(Constructions.SelectedNodeId);
            }

            ShowConstructionStatus(status);
            UpdateModelingActions();
        }

        private void RefreshAcceptedGeometry()
        {
            var editingId = ModelingDraft.Draft?.TargetId;
            Scene.ShowAccepted(SourcesPane.ResultBlocks.Where(block => block.Key != editingId)
                .Select(block => new KeyValuePair<Guid, MeshGeometry3D>(block.Key, BoxPreview.Build(block.Value))));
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
