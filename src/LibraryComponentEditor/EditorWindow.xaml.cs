using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using LibraryComponentEditor.ConstructionTree;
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
            SourcesPane.ParametersSaved += ReloadInspector;
            ModelingTools.BlockRequested += ShowBlockDraft;
            ModelingTools.FitRequested += Scene.FitModel;
            ModelingDraft.DraftChanged += UpdateDraftPreview;
            ModelingDraft.ApplyRequested += ApplyModelingDraft;
            ModelingDraft.CancelRequested += CancelModelingDraft;
            Constructions.EditRequested += EditBlock;
            Constructions.SelectedItemChanged += (sender, args) => RefreshConstructionSelection();
            SelectionProperties.EditRequested += EditSelectedBlock;
            Scene.SelectionRequested += id => Constructions.RestoreSelection(id, templateSelected: !id.HasValue);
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

            var dialog = new OpenStyleTemplateWindow(_parametersPath) { Owner = this };
            if (dialog.ShowDialog() == true)
                ShowTemplate(dialog.Template);
        }

        private void ShowTemplate(StyleTemplate template)
        {
            ShowModelingDraft(null);
            _parametersPath = template.ParametersPath;
            ShowInspector(template.Metadata);
            SourcesPane.OpenTemplate(template);
            Constructions.RestoreSelection(null, templateSelected: true);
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

        private void EditSelectedBlock()
        {
            if (Constructions.SelectedNodeId is Guid id)
                EditBlock(id);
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
            Constructions.RestoreSelection(id);
        }

        private void CancelModelingDraft()
        {
            if (ModelingDraft.Draft == null)
                return;
            ShowModelingDraft(null);
            Constructions.RestoreSelection(_selectionBeforeDraft, _templateSelectedBeforeDraft);
        }

        protected override void OnPreviewKeyDown(KeyEventArgs args)
        {
            base.OnPreviewKeyDown(args);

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
            RefreshConstructionSelection();
        }

        private void UpdateDraftPreview()
        {
            string error = "";
            var preview = ModelingDraft.Draft?.BuildPreview(out error);
            Scene.ShowDraft(preview);
            ModelingTools.SetCanFit(Scene.HasVisibleGeometry);
            ModelingDraft.SetCanApply(preview != null);
            ModelingDraft.ShowError(error);
        }

        private void ShowConstructionModel(ConstructionModel model, string status)
        {
            if (!ReferenceEquals(model, _shownConstructionModel))
            {
                _shownConstructionModel = model;
                Constructions.ShowModel(model);
                RefreshAcceptedGeometry();
                RefreshConstructionSelection();
            }

            ConstructionSourceStatus.Text = status;
            ConstructionSourceStatus.Visibility = string.IsNullOrEmpty(status) ? Visibility.Collapsed : Visibility.Visible;
        }

        private void RefreshAcceptedGeometry()
        {
            var editingId = ModelingDraft.Draft?.TargetId;
            Scene.ShowAccepted(SourcesPane.ResultBlocks.Where(block => block.Key != editingId)
                .Select(block => new KeyValuePair<Guid, MeshGeometry3D>(block.Key, BoxPreview.Build(block.Value))));
            ModelingTools.SetCanFit(Scene.HasVisibleGeometry);
        }

        private void RefreshConstructionSelection()
        {
            var node = Constructions.SelectedNode;
            Scene.SelectBody(node?.Id);
            InspectorTabs.Visibility = node == null ? Visibility.Visible : Visibility.Collapsed;
            SelectionProperties.ShowSelection(node, Constructions.SelectedCaption,
                node == null ? null : SourcesPane.GetBlockProperties(node.Id), ModelingDraft.Draft == null);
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
