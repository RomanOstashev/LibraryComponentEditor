using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using LibraryComponentEditor.ModelingWorkspace;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private bool _preserveDraftFocusForVisibility;

        protected override void OnPreviewMouseDown(MouseButtonEventArgs args)
        {
            base.OnPreviewMouseDown(args);
            if (!(args.OriginalSource is DependencyObject target))
                return;
            if (args.ChangedButton == MouseButton.Right && Constructions.IsOperationMenuInputSurface(target))
            {
                BeginScenePresentationInput(tree: true);
                return;
            }
            if (args.ChangedButton == MouseButton.Right && Scene.IsVisibilityInputSurface(target))
            {
                BeginScenePresentationInput();
                return;
            }
            if (args.ChangedButton != MouseButton.Left || Constructions.IsOperationMenuHit(target))
                return;
            FinishScenePresentationInput(restoreFocus: false);
            if (target is Visual boundsInput && IsInPane(BodyBoundsButton, boundsInput))
                return;
            if (!Constructions.IsVisibilityControl(target))
            {
                _preserveDraftFocusForVisibility = false;
                ModelingDraft.FinishInputOnOutsideClick(target);
                return;
            }

            // TreeViewItem can focus its native selected container even after a non-focusable eye handles MouseDown.
            // Cancel that focus transfer for this gesture so LostFocus cannot commit draft input as a side effect.
            _preserveDraftFocusForVisibility = Keyboard.FocusedElement is Visual focus && IsInPane(ModelingDraft, focus);
            if (_preserveDraftFocusForVisibility)
                Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => _preserveDraftFocusForVisibility = false));
        }

        protected override void OnPreviewGotKeyboardFocus(KeyboardFocusChangedEventArgs args)
        {
            base.OnPreviewGotKeyboardFocus(args);
            if (_preserveDraftFocusForVisibility && args.OldFocus is Visual oldFocus && IsInPane(ModelingDraft, oldFocus)
                && args.NewFocus is Visual newFocus && IsInPane(Constructions, newFocus))
                args.Handled = true;
        }

        protected override void OnPreviewKeyDown(KeyEventArgs args)
        {
            base.OnPreviewKeyDown(args);
            if (_scenePresentationInput != null && Mouse.RightButton == MouseButtonState.Released
                && !Scene.IsVisibilityMenuOpeningOrOpen && !Constructions.IsOperationMenuOpeningOrOpen)
                FinishScenePresentationInput(restoreFocus: false);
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

            if (args.OriginalSource is Visual validationInput && IsInPane(SourcesPane.Validation, validationInput))
            {
                if (!args.Handled && args.Key == Key.Escape && modifiers == ModifierKeys.None)
                    args.Handled = SourcesPane.Validation.CancelRun();
                return;
            }

            if (!args.Handled && args.Key == Key.A && modifiers == ModifierKeys.Control
                && TrySelectAllConstructions(args.OriginalSource))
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

            if (!args.Handled && args.Key == Key.H && (modifiers == ModifierKeys.Control || modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
                && IsModelingShortcutSource(args.OriginalSource))
            {
                args.Handled = true;
                bool show = modifiers.HasFlag(ModifierKeys.Shift);
                if (args.OriginalSource is Visual origin && IsInPane(Scene, origin))
                    ChangeSceneSelectedVisibility(show);
                else
                    ChangeSelectedVisibility(show);
                return;
            }

            bool treeExpansionShortcut = modifiers == ModifierKeys.Control
                || modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && args.Key == Key.OemPlus;
            if (!args.Handled && treeExpansionShortcut && IsModelingShortcutSource(args.OriginalSource)
                && (args.Key == Key.Add || args.Key == Key.OemPlus || args.Key == Key.Subtract || args.Key == Key.OemMinus))
            {
                args.Handled = true;
                Constructions.SetExpansion(args.Key == Key.Add || args.Key == Key.OemPlus);
                return;
            }

            if (!args.Handled && args.Key == Key.Delete && Keyboard.Modifiers == ModifierKeys.None
                && CanRemoveSelectedConstruction && IsModelingShortcutSource(args.OriginalSource))
            {
                args.Handled = true;
                RequestConstructionRemoval(this, args);
                return;
            }

            if (args.Handled || ModelingDraft.Draft == null || IsPipeInput(args.OriginalSource))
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

            if (args.OriginalSource is ComboBox operand && operand.IsDropDownOpen &&
                (ModelingDraft.Draft.IsBoolean || operand.Name == "CylinderBaseChoice" || operand.Name == "PlacementReferenceChoice"))
                return;

            if (args.Key == Key.Escape)
            {
                args.Handled = true;
                if (Scene.IsPickingWorkPlanePoint)
                    StopWorkPlanePicking();
                else
                    CancelModelingDraft();
            }
            else if (args.Key == Key.Enter && (IsModelingShortcutSource(args.OriginalSource, allowDraftField: true)
                || (ModelingDraft.Draft.IsBoolean || ModelingDraft.Draft.IsNamedTransform) && args.OriginalSource is ComboBox choice
                    && ModelingDraft.IsAncestorOf(choice) && !choice.IsDropDownOpen))
            {
                if (args.OriginalSource is Button button && !ModelingTools.IsAncestorOf(button))
                    return;
                args.Handled = true;
                ApplyModelingDraft();
            }
        }

        private bool TrySelectAllConstructions(object source)
        {
            if (!(source is Visual visual) || !IsModelingShortcutSource(source))
                return false;
            if (IsInPane(Constructions, visual))
            {
                Constructions.SelectAllRows();
                return true;
            }
            if (!IsInPane(Scene, visual) || Scene.IsPickingWorkPlanePoint)
                return false;
            SelectAllVisibleSceneObjects();
            return true;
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
                || IsPipeInput(visual)
                || source is ComboBox || source is TextBoxBase && !(allowDraftField && ModelingDraft.IsAncestorOf(visual)))
                return false;

            return ReferenceEquals(this, visual) || IsInPane(Constructions, visual) || IsInPane(Scene, visual)
                || IsInPane(ModelingTools, visual) || IsInPane(ModelingDraft, visual);
        }

        private bool IsPipeInput(object source) => ModelingDraft.IsPipeConnectionSelected
            && source is Visual visual && IsInPane(ModelingDraft, visual);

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
    }
}
