using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using LibraryComponentEditor.ParametersJson;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class DraftCard : TabControl
    {
        private bool _changingDraft;
        private IReadOnlyList<ConstructionNode> _actions = Array.Empty<ConstructionNode>();
        private Guid? _bodyId;
        private readonly TabItem _placementTab = new TabItem { Header = "Система координат" };
        internal event Action<Guid, bool> DraftTabRequested;
        internal event Action PlacementTabLeft;
        internal bool IsPlacementSelected => ReferenceEquals(SelectedItem, _placementTab);
        internal event Action PrimitiveEditFinished;
        internal bool ShowsCustomAxis => Draft?.IsRotation == true && AxisPreset.SelectedIndex == 3;
        private StyleParameterValues _parameterChoices;
        internal ConstructionDraft Draft { get; private set; }
        internal event Action DraftChanged;
        internal Func<int, string, string> CommitFieldInput { get; set; }
        internal event Action WorkPlanePointRequested;
        internal event Action ApplyRequested;
        internal event Action CancelRequested;

        public DraftCard()
        {
            InitializeComponent();
        }

        internal void ShowDraft(ConstructionDraft draft, Guid? bodyId, bool hasPlacement,
            IReadOnlyList<ConstructionNode> actions, bool placementSelected)
        {
            UpdateDraftAndNotify(() =>
            {
                CloseCompletion();
                _editingInput = null;
                Draft = draft;
                _bodyId = bodyId;
                _parameterChoices = null;
                bool transform = draft?.IsTransform == true;
                bool clone = draft?.IsClone == true;
                BodyTab.ToolTip = draft != null && !transform && !clone && !draft.TargetId.HasValue
                    ? "Enter — создать тело, Esc — закрыть параметры" : null;
                RotationAxis.Visibility = draft?.IsRotation == true ? Visibility.Visible : Visibility.Collapsed;
                CancelButton.Visibility = ApplyButton.Visibility = transform ? Visibility.Visible : Visibility.Collapsed;
                PickPointButton.Visibility = draft != null && !transform && !clone ? Visibility.Visible : Visibility.Collapsed;
                Fields.Visibility = clone ? Visibility.Collapsed : Visibility.Visible;
                Fields.IsEnabled = draft != null;
                if (draft?.IsRotation == true)
                    ShowAxisPreset();
                bool showPlacement = hasPlacement || placementSelected && draft?.IsPrimitive == true;
                bool pendingAction = transform && !draft.TargetId.HasValue;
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
                Visibility = draft == null ? Visibility.Collapsed : Visibility.Visible;
            });
        }

        internal void ShowBodyParameters()
        {
            if (Draft?.IsPrimitive != true || SelectedItem == BodyTab)
                return;
            ChangeDraftState(() => SelectEditorTab(BodyTab));
            PlacementTabLeft?.Invoke();
            DraftChanged?.Invoke();
        }

        internal void ShowPlacement()
        {
            if (Draft?.IsPrimitive != true || IsPlacementSelected)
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
            bool placement = ReferenceEquals(selected, _placementTab);
            bool body = placement || ReferenceEquals(selected, BodyTab);
            if (body && Draft.IsPrimitive)
            {
                ChangeDraftState(() => SelectEditorTab(selected));
                if (!placement)
                    PlacementTabLeft?.Invoke();
                DraftChanged?.Invoke();
                return;
            }

            var targetId = body ? _bodyId : selected.Tag as Guid?;
            ChangeDraftState(() => SelectedItem = previous);
            if (targetId.HasValue && targetId != Draft.TargetId)
                DraftTabRequested?.Invoke(targetId.Value, placement);
        }

        private void RefreshFields()
        {
            var draft = Draft;
            if (draft?.IsPrimitive == true)
                Fields.ItemsSource = IsPlacementSelected ? draft.Fields.Skip(draft.OriginIndex) : draft.Fields.Take(draft.OriginIndex);
            else if (draft?.IsRotation == true && !ShowsCustomAxis)
                Fields.ItemsSource = draft.Fields.Skip(6);
            else
                Fields.ItemsSource = draft?.Fields;
        }

        internal void SetParameterChoices(StyleParameterValues choices)
        {
            if (Draft == null || ReferenceEquals(choices, _parameterChoices))
                return;
            _parameterChoices = choices;
            foreach (var field in Draft.Fields)
                field.SetParameterChoices(choices);
        }

        internal void RefreshReadOnlyValues(StyleParameterValues parameters, double[] values, StyleParameterOption[] savedParameters, string[] savedFormulas)
        {
            UpdateDraftAndNotify(() =>
            {
                for (int i = 0; i < Draft.Fields.Count; i++)
                    Draft.Fields[i].RefreshReadOnlyValue(parameters, values?[i], savedParameters?[i], savedFormulas?[i]);
            });
        }

        internal void ChooseDraftParameter(int index, StyleParameterOption option) =>
            UpdateDraftAndNotify(() => Draft.Fields[index].ChooseParameter(option));

        internal void UpdateDraftAndNotify(Action change)
        {
            ChangeDraftState(change);
            DraftChanged?.Invoke();
        }

        private void ChangeDraftState(Action change)
        {
            bool previous = _changingDraft;
            _changingDraft = true;
            try
            {
                change();
            }
            finally
            {
                _changingDraft = previous;
            }
        }

        private void ChooseAxis(object sender, SelectionChangedEventArgs args)
        {
            if (_changingDraft || Draft?.IsRotation != true || AxisPreset.SelectedIndex < 0)
                return;

            UpdateDraftAndNotify(() =>
            {
                if (!ShowsCustomAxis)
                {
                    for (int i = 0; i < 3; i++)
                    {
                        Draft.Fields[i].SetLiteral(0);
                        Draft.Fields[i + 3].SetLiteral(i == AxisPreset.SelectedIndex ? 1 : 0);
                    }
                }
                RefreshFields();
            });
        }

        private void ShowAxisPreset()
        {
            var axis = Draft.Fields.Take(6)
                .Select(field => field.TryRead(null, out double value) ? value : double.NaN).ToArray();
            int direction = Array.IndexOf(axis, 1d, 3) - 3;
            bool literal = Draft.Fields.Take(6).All(field => !field.IsReadOnly);
            AxisPreset.SelectedIndex = literal && direction >= 0 && axis.Count(value => value == 0) == 5 ? direction : 3;
            AxisPreset.IsEnabled = literal;
        }

        internal void SetCanApply(bool canApply) => ApplyButton.IsEnabled = canApply;

        internal void SetCanPickPoint(bool canPick) => PickPointButton.IsEnabled = canPick;

        private void RequestWorkPlanePoint(object sender, RoutedEventArgs args) => WorkPlanePointRequested?.Invoke();

        private void RequestApply(object sender, RoutedEventArgs args) => ApplyRequested?.Invoke();
        private void RequestCancel(object sender, RoutedEventArgs args) => CancelRequested?.Invoke();

        internal void ShowError(string error)
        {
            DraftError.Text = error;
            DraftError.Visibility = string.IsNullOrEmpty(error) ? Visibility.Collapsed : Visibility.Visible;
        }

        private void SelectFieldRow(object sender, KeyboardFocusChangedEventArgs args) =>
            Fields.SelectedItem = ((TextBox)sender).DataContext;

        private bool TryGetActiveField(TextBox input, out DraftField field)
        {
            field = input.DataContext as DraftField;
            return !_changingDraft && Draft != null && field != null && Draft.Fields.Contains(field);
        }

        private void NormalizeField(object sender, RoutedEventArgs args)
        {
            var input = (TextBox)sender;
            if (!TryGetActiveField(input, out var field))
                return;

            if (input == _completionInput)
                CloseCompletion();
            if (input == _editingInput)
            {
                FinishInlineInput();
                return;
            }
            if (!field.IsReadOnly && input.Text.IndexOf(',') >= 0 && field.TryRead(null, out _))
            {
                field.Text = NumberInput.NormalizeDecimalSeparator(input.Text);
                input.SetCurrentValue(TextBox.TextProperty, field.Text);
            }
            if (Draft?.TargetId.HasValue == true && !Draft.IsTransform)
                PrimitiveEditFinished?.Invoke();
        }

        private void FieldChanged(object sender, TextChangedEventArgs args)
        {
            var input = (TextBox)sender;
            if (!TryGetActiveField(input, out var field) || field.IsInputReadOnly)
                return;

            if (input.Text == field.Text)
            {
                if (_editingInput == input)
                {
                    _editingInput = null;
                    CloseCompletion();
                    DraftChanged?.Invoke();
                }
                return;
            }

            if (_editingInput != null && _editingInput != input)
            {
                var previous = _editingInput;
                _editingInput = null;
                previous.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
                CloseCompletion();
            }

            string text = input.Text.TrimStart();
            if (field.CanEditExpression && (text.StartsWith("=", StringComparison.Ordinal)
                || text.Length == 0 || field.IsReadOnly))
            {
                _editingInput = input;
                UpdateCompletion(input, field, args);
                return;
            }

            _editingInput = null;
            CloseCompletion();
            field.Text = input.Text;
            DraftChanged?.Invoke();
        }
    }
}
