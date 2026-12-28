using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class DraftCard
    {
        private IReadOnlyList<ConstructionNode> _actions = Array.Empty<ConstructionNode>();
        private Guid? _bodyId;
        private readonly TabItem _placementTab = new TabItem { Header = "Система координат" };
        private readonly TabItem _pipeConnectionTab = new TabItem { Header = "Трубопроводное подключение" };
        private Func<UIElement> _createPipeContent;
        internal bool IsPipeConnectionSelected => ReferenceEquals(SelectedItem, _pipeConnectionTab);

        internal void SetPipeConnectionTab(Func<UIElement> createContent)
        {
            _createPipeContent = createContent;
            if (createContent != null && !Items.Contains(_pipeConnectionTab))
                Items.Add(_pipeConnectionTab);
            else if (createContent == null && Items.Contains(_pipeConnectionTab))
                ChangeDraftState(() =>
                {
                    if (IsPipeConnectionSelected)
                        SelectEditorTab(BodyTab);
                    _pipeConnectionTab.Content = null;
                    Items.Remove(_pipeConnectionTab);
                });
        }

        internal void SelectPipeConnectionTab()
        {
            if (Items.Contains(_pipeConnectionTab))
                SelectedItem = _pipeConnectionTab;
        }

        internal event Action<Guid, bool> DraftTabRequested;
        internal event Action PlacementTabLeft;
        internal bool IsPlacementSelected => ReferenceEquals(SelectedItem, _placementTab);

        private void UpdateDraftTabs(ConstructionDraft draft, ConstructionNode root,
            IReadOnlyList<ConstructionNode> actions, bool placementSelected)
        {
            _placementTab.Header = ConstructionLabels.Placement(root?.Operation ?? draft?.Operation);
            // Only a sphere's Point3D center retains its separate tab. Named
            // Placement3D is part of the ordinary primitive parameters.
            bool showPlacement = LuaPrimitiveSignatures.UsesCenterPoint(root?.Operation ?? draft?.Operation)
                && (root?.HasPlacement == true || placementSelected && draft?.IsPrimitive == true);
            bool pendingAction = draft?.IsTransform == true && !draft.TargetId.HasValue;
            if (!_actions.Select(node => node.Id).SequenceEqual(actions.Select(node => node.Id))
                || Items.Contains(_placementTab) != showPlacement
                || Items.Count != actions.Count + (showPlacement ? 2 : 1) + (pendingAction ? 1 : 0)
                || pendingAction)
            {
                foreach (TabItem tab in Items)
                    tab.Content = null;
                while (Items.Count > 1)
                    Items.RemoveAt(Items.Count - 1);
                if (showPlacement)
                    Items.Add(_placementTab);
                foreach (var action in actions)
                    Items.Add(new TabItem { Header = ConstructionDraft.ActionHeader(action.Operation), Tag = action.Id, ToolTip = action.LuaName });
                if (pendingAction)
                    Items.Add(new TabItem { Header = draft.Header });
            }
            _actions = actions;
            var target = Items.OfType<TabItem>().FirstOrDefault(tab => tab.Tag is Guid id && id == draft?.TargetId)
                ?? (pendingAction ? (TabItem)Items[Items.Count - 1]
                    : placementSelected && showPlacement ? _placementTab : BodyTab);
            SelectEditorTab(target);
        }

        internal void ShowBodyParameters()
        {
            if (Draft?.IsPrimitive != true || SelectedItem == BodyTab)
                return;
            ChangeDraftState(() => SelectEditorTab(BodyTab));
            PlacementTabLeft?.Invoke();
            NotifyDraftChanged();
        }

        internal void ShowPlacement()
        {
            if (Draft?.IsPrimitive != true)
                return;
            if (Draft.SupportsNamedPlacement)
            {
                ShowBodyParameters();
                if (_placementChoiceRow != null)
                {
                    Fields.SelectedItem = _placementChoiceRow;
                    Fields.ScrollIntoView(_placementChoiceRow);
                }
                return;
            }
            if (IsPlacementSelected)
                return;
            UpdateDraftAndNotify(() =>
            {
                if (!Items.Contains(_placementTab))
                    Items.Insert(1, _placementTab);
                SelectEditorTab(_placementTab);
            });
        }

        private void SelectEditorTab(TabItem target)
        {
            if (!ReferenceEquals(target.Content, EditorContent))
            {
                foreach (TabItem tab in Items)
                    if (ReferenceEquals(tab.Content, EditorContent))
                        tab.Content = null;
                target.Content = EditorContent;
            }
            SelectedItem = target;
            RefreshFields();
            target.BringIntoView();
        }

        protected override void OnSelectionChanged(SelectionChangedEventArgs args)
        {
            base.OnSelectionChanged(args);
            if (_changingDraft || Draft == null || !ReferenceEquals(args.Source, this)
                || !(SelectedItem is TabItem selected))
                return;
            if (!(args.RemovedItems.OfType<TabItem>().FirstOrDefault() is TabItem previous))
                return;
            if (Draft.IsPort && (ReferenceEquals(selected, BodyTab) || ReferenceEquals(selected, _pipeConnectionTab)))
            {
                if (ReferenceEquals(selected, _pipeConnectionTab))
                {
                    if (!FinishInlineInput())
                    {
                        ChangeDraftState(() => SelectedItem = previous);
                        return;
                    }
                    PlacementTabLeft?.Invoke();
                    _pipeConnectionTab.Content = _createPipeContent?.Invoke();
                }
                else
                    _pipeConnectionTab.Content = null;
                return;
            }
            bool placement = ReferenceEquals(selected, _placementTab);
            bool body = placement || ReferenceEquals(selected, BodyTab);
            if (body && Draft.IsPrimitive)
            {
                ChangeDraftState(() => SelectEditorTab(selected));
                if (!placement)
                    PlacementTabLeft?.Invoke();
                NotifyDraftChanged();
                return;
            }

            var targetId = body ? _bodyId : selected.Tag as Guid?;
            ChangeDraftState(() => SelectedItem = previous);
            if (targetId.HasValue && targetId != Draft.TargetId)
                DraftTabRequested?.Invoke(targetId.Value, placement);
        }
    }
}
