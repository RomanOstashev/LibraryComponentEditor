using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using LibraryComponentEditor.Files;
using LibraryComponentEditor.ConstructionTree.Lua;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private bool CanRunModelingAction => !_closing && !_closed && ModelingDraft.Draft?.HasChanges != true;
        private bool CanMoveHistory(bool redo) => !_closing && !_closed && SourcesPane.CanMoveHistory(redo)
            && (!SourcesPane.HistoryChangesGeometry(redo) || CanRunModelingAction);

        private void UpdateModelingActions()
        {
            var id = _pickedSolid ?? Constructions.SelectedEditorNodeId;
            var draft = ModelingDraft.Draft;
            var choices = draft?.SourceText == SourcesPane.LuaText ? SourcesPane.ParameterValues : null;
            ModelingDraft.SetParameterChoices(choices);
            bool canDerive = CanRunModelingAction && id.HasValue && draft?.TargetId.HasValue != false;
            ModelingTools.SetSolidActions(canDerive && SourcesPane.CanDerive(id.Value, LuaPrimitiveSignatures.ShiftOperation),
                canDerive && SourcesPane.CanDerive(id.Value, LuaPrimitiveSignatures.RotateOperation),
                canDerive && SourcesPane.CanDerive(id.Value, LuaPrimitiveSignatures.CloneOperation));
            var removal = Constructions.SelectedNodeId;
            RemoveConstructionButton.IsEnabled = CanRunModelingAction && removal.HasValue && SourcesPane.CanRemoveConstruction(removal.Value);
            UndoModelingButton.IsEnabled = CanMoveHistory(false);
            RedoModelingButton.IsEnabled = CanMoveHistory(true);
        }

        private void RequestSolidAction(string operation)
        {
            var selected = _pickedSolid ?? Constructions.SelectedEditorNodeId;
            if (!CanRunModelingAction || ModelingDraft.Draft?.TargetId.HasValue == false || !selected.HasValue
                || !SourcesPane.CanDerive(selected.Value, operation))
                return;

            if (operation != LuaPrimitiveSignatures.CloneOperation)
            {
                OpenModelingDraft(ModelingWorkspace.PrimitivePreview.CreateDraft(
                    SourcesPane.LuaText, operation, inputId: selected.Value));
                return;
            }

            if (!SourcesPane.TryApplyPrimitive(SourcesPane.LuaText, operation, null, Array.Empty<double>(),
                Array.Empty<StyleParameterOption>(), out var id, out string error, inputId: selected.Value))
            {
                ShowConstructionStatus(error);
                return;
            }
            ShowModelingDraft(null);
            RestoreConstructionSelection(id);
            if (id.HasValue)
                EditPrimitive(id.Value);
        }

        private void RequestConstructionRemoval(object sender, RoutedEventArgs args)
        {
            var id = Constructions.SelectedNodeId;
            if (!CanRunModelingAction || !id.HasValue)
                return;
            var dependents = SourcesPane.GetRemovalDependents(id.Value);
            bool cascade = dependents.Length > 0;
            if (cascade && !ConfirmationWindow.Confirm(this, "Удаление построения",
                $"При удалении выбранного построения будут также удалены зависимые построения ({dependents.Length}): "
                + string.Join(", ", dependents.Select(name => $"«{name}»")) + ". Продолжить?", "Удалить"))
                return;
            if (!SourcesPane.TryRemoveConstruction(id.Value, out string error, cascade))
            {
                ShowConstructionStatus(error);
                return;
            }

            ShowModelingDraft(null);
            RestoreConstructionSelection(null, templateSelected: true);
        }

        protected override void OnPreviewMouseDown(MouseButtonEventArgs args)
        {
            base.OnPreviewMouseDown(args);
            if (args.ChangedButton == MouseButton.Left && args.OriginalSource is DependencyObject target)
                ModelingDraft.FinishInputOnOutsideClick(target);
        }

        protected override void OnPreviewKeyDown(KeyEventArgs args)
        {
            base.OnPreviewKeyDown(args);
            if (args.Key == Key.LeftShift || args.Key == Key.RightShift)
                Scene.UpdateSnapModifier(true);

            var modifiers = Keyboard.Modifiers;
            if (!args.Handled && args.Key == Key.Tab
                && (modifiers == ModifierKeys.Control || modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
                && TrySwitchWorkspaceTab(args.OriginalSource, modifiers.HasFlag(ModifierKeys.Shift)))
            {
                args.Handled = true;
                return;
            }

            bool redo = args.Key == Key.Y;
            if (!args.Handled && (args.Key == Key.Z || redo) && Keyboard.Modifiers == ModifierKeys.Control
                && CanMoveHistoryFrom(args.OriginalSource, redo))
            {
                args.Handled = true;
                MoveHistory(redo);
                return;
            }

            if (!args.Handled && args.Key == Key.Delete && Keyboard.Modifiers == ModifierKeys.None
                && RemoveConstructionButton.IsEnabled && IsModelingShortcutSource(args.OriginalSource))
            {
                args.Handled = true;
                RequestConstructionRemoval(this, args);
                return;
            }

            if (args.Handled || ModelingDraft.Draft == null)
                return;

            if (args.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.Control
                && ModelingDraft.OpenCompletionAtCaret(args.OriginalSource))
            {
                args.Handled = true;
                return;
            }

            if (Keyboard.Modifiers != ModifierKeys.None)
            {
                if (args.Key == Key.Left || args.Key == Key.Right || args.Key == Key.Home || args.Key == Key.End)
                    ModelingDraft.DismissCompletionForCaretMove(args.OriginalSource);
                return;
            }

            if (ModelingDraft.HandleInlineKey(args))
            {
                args.Handled = true;
                return;
            }

            if (args.Key == Key.Escape)
            {
                args.Handled = true;
                if (Scene.IsPickingWorkPlanePoint)
                    StopWorkPlanePicking();
                else
                    CancelModelingDraft();
            }
            else if (args.Key == Key.Enter && IsModelingShortcutSource(args.OriginalSource, allowDraftField: true))
            {
                if (args.OriginalSource is Button button && !ModelingTools.IsAncestorOf(button))
                    return;
                args.Handled = true;
                ApplyModelingDraft();
            }
        }

        private bool TrySwitchWorkspaceTab(object source, bool backward)
        {
            if (!(source is Visual visual))
                return false;

            var tabs = IsInPane(ModelingDraft, visual) ? (TabControl)ModelingDraft
                : IsInPane(InspectorTabs, visual) ? InspectorTabs
                : IsInPane(SourcesPane, visual) ? SourcesPane : null;
            if (tabs == null)
                return false;

            var items = tabs.Items.OfType<TabItem>().Where(tab => tab.Visibility == Visibility.Visible && tab.IsEnabled).ToArray();
            if (items.Length == 0)
                return false;

            int index = Array.IndexOf(items, tabs.SelectedItem);
            int next = index < 0 ? (backward ? items.Length - 1 : 0)
                : (index + (backward ? -1 : 1) + items.Length) % items.Length;
            tabs.SelectedItem = items[next];
            (tabs.SelectedItem as TabItem)?.Focus();
            return true;
        }

        private bool IsModelingShortcutSource(object source, bool allowDraftField = false)
        {
            if (!(source is Visual visual) || SourcesPane.ContainsTextInput(source)
                || source is ComboBox || source is TextBoxBase && !(allowDraftField && ModelingDraft.IsAncestorOf(visual)))
                return false;

            return ReferenceEquals(this, visual) || IsInPane(Constructions, visual) || IsInPane(Scene, visual)
                || IsInPane(ModelingTools, visual) || IsInPane(ModelingDraft, visual);
        }

        private static bool IsInPane(Visual pane, Visual source) => ReferenceEquals(pane, source) || pane.IsAncestorOf(source);

        protected override void OnPreviewKeyUp(KeyEventArgs args)
        {
            base.OnPreviewKeyUp(args);
            if (args.Key == Key.LeftShift || args.Key == Key.RightShift)
                Scene.UpdateSnapModifier(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
        }

        private bool CanMoveHistoryFrom(object origin, bool redo) =>
            CanMoveHistory(redo) && !(origin is TextBoxBase)
            && !SourcesPane.ContainsTextInput(origin);

        private void RequestModelingUndo(object sender, RoutedEventArgs args) => MoveHistory(false);
        private void RequestModelingRedo(object sender, RoutedEventArgs args) => MoveHistory(true);

        private void MoveHistory(bool redo)
        {
            if (!CanMoveHistory(redo))
                return;
            bool geometryChanged = SourcesPane.HistoryChangesGeometry(redo);
            if (!SourcesPane.TryMoveHistory(redo, out var selection, out string error))
            {
                ShowConstructionStatus(error);
                return;
            }

            if (geometryChanged)
            {
                ShowModelingDraft(null);
                var id = selection.HasValue ? SourcesPane.FindConstruction(selection.Value.Name) : null;
                RestoreConstructionSelection(id, templateSelected: !id.HasValue);
            }
            else if (selection?.Kind == TemplateSelectionKind.Parameters)
                ParameterLists.RestoreSelection(selection.Value);
            else if (selection?.Kind == TemplateSelectionKind.Port)
                Ports.RestoreSelection(selection.Value);
        }

        private void ShowConstructionStatus(string status)
        {
            ConstructionSourceStatus.Text = status;
            ConstructionSourceStatus.Visibility = string.IsNullOrEmpty(status) ? Visibility.Collapsed : Visibility.Visible;
        }
    }
}
