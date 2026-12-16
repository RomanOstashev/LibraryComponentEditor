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
        internal event Action<Guid?> DraftTabRequested;
        internal event Action PrimitiveEditFinished;
        internal bool ShowsCustomAxis => Draft?.IsRotation == true && AxisPreset.SelectedIndex == 3;
        private IReadOnlyList<StyleParameterOption> _parameterChoices;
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

        internal void ShowDraft(ConstructionDraft draft, Guid? bodyId, IReadOnlyList<ConstructionNode> actions)
        {
            _changingDraft = true;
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
            RefreshFields();

            bool sameTabs = _actions.Select(node => node.Id).SequenceEqual(actions.Select(node => node.Id))
                && Items.Count == actions.Count + 1 + (transform && !draft.TargetId.HasValue ? 1 : 0);
            _actions = actions;
            if (!sameTabs || transform && !draft.TargetId.HasValue)
            {
                if (SelectedItem is TabItem selectedTab)
                    selectedTab.Content = null;
                while (Items.Count > 1)
                    Items.RemoveAt(Items.Count - 1);
                foreach (var action in actions)
                    Items.Add(new TabItem { Header = ConstructionDraft.ActionHeader(action.Operation), Tag = action.Id, ToolTip = action.Name });
                if (transform && !draft.TargetId.HasValue)
                    Items.Add(new TabItem { Header = draft.Header });
            }
            int actionIndex = draft?.TargetId == null ? -1 : Array.FindIndex(actions.ToArray(), action => action.Id == draft.TargetId);
            SelectEditorTab(actionIndex >= 0 ? actionIndex + 1 : transform && !draft.TargetId.HasValue ? Items.Count - 1 : 0);
            Visibility = draft == null ? Visibility.Collapsed : Visibility.Visible;
            _changingDraft = false;
            DraftChanged?.Invoke();
        }

        private void SelectEditorTab(int index)
        {
            var target = (TabItem)Items[index];
            if (!ReferenceEquals(target.Content, EditorContent))
            {
                foreach (TabItem tab in Items)
                    if (ReferenceEquals(tab.Content, EditorContent))
                        tab.Content = null;
                target.Content = EditorContent;
            }
            SelectedItem = target;
            target.BringIntoView();
        }

        protected override void OnSelectionChanged(SelectionChangedEventArgs args)
        {
            base.OnSelectionChanged(args);
            if (_changingDraft || Draft == null || !ReferenceEquals(args.Source, this)
                || !(SelectedItem is TabItem selected))
                return;
            var targetId = ReferenceEquals(selected, BodyTab) ? _bodyId : selected.Tag as Guid?;
            if (!targetId.HasValue || targetId == Draft.TargetId
                || !(args.RemovedItems.OfType<TabItem>().FirstOrDefault() is TabItem previous))
                return;

            // Keep the current editor alive until the window accepts the switch.
            _changingDraft = true;
            SelectedItem = previous;
            _changingDraft = false;
            DraftTabRequested?.Invoke(targetId.Value);
        }

        private void RefreshFields() => Fields.ItemsSource = Draft?.IsRotation == true && !ShowsCustomAxis
            ? Draft.Fields.Skip(6) : Draft?.Fields;

        internal void SetParameterChoices(IReadOnlyList<StyleParameterOption> choices)
        {
            if (Draft == null || ReferenceEquals(choices, _parameterChoices))
                return;
            _parameterChoices = choices;
            foreach (var field in Draft.Fields)
                field.SetParameterChoices(choices);
        }

        internal void RefreshReadOnlyValues(StyleParameterValues parameters, double[] values, StyleParameterOption[] savedParameters, string[] savedFormulas)
        {
            _changingDraft = true;
            for (int i = 0; i < Draft.Fields.Count; i++)
                Draft.Fields[i].RefreshReadOnlyValue(parameters, values?[i], savedParameters?[i], savedFormulas?[i]);
            _changingDraft = false;
            DraftChanged?.Invoke();
        }

        internal void ChooseDraftParameter(int index, StyleParameterOption option)
        {
            _changingDraft = true;
            Draft.Fields[index].ChooseParameter(option);
            _changingDraft = false;
            DraftChanged?.Invoke();
        }

        internal void ChangeDraftExpression(Action change)
        {
            _changingDraft = true;
            change();
            _changingDraft = false;
            DraftChanged?.Invoke();
        }

        private void ChooseAxis(object sender, SelectionChangedEventArgs args)
        {
            if (_changingDraft || Draft?.IsRotation != true || AxisPreset.SelectedIndex < 0)
                return;

            ChangeDraftExpression(() =>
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
            AxisPreset.SelectedIndex = direction >= 0 && axis.Count(value => value == 0) == 5 ? direction : 3;
            AxisPreset.IsEnabled = Draft.Fields.Take(6).All(field => !field.IsReadOnly);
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

        private void NormalizeField(object sender, RoutedEventArgs args)
        {
            var input = (TextBox)sender;
            if (_changingDraft || Draft == null || !(input.DataContext is DraftField field)
                || !Draft.Fields.Contains(field))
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
            if (_changingDraft || Draft == null || !(input.DataContext is DraftField field)
                || !Draft.Fields.Contains(field) || field.IsInputReadOnly)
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
