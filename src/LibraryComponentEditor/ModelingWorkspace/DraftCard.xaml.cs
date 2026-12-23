using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class DraftCard : TabControl
    {
        private bool _changingDraft;
        internal event Action PrimitiveEditFinished;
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
                bool port = draft?.IsPort == true;
                bool boolean = draft?.IsBoolean == true;
                ShowBooleanOperands(draft);
                BodyTab.ToolTip = draft != null && !port && !transform && !clone && !boolean && !draft.TargetId.HasValue
                    ? "Enter — создать тело, Esc — закрыть параметры" : null;
                RotationAxis.Visibility = draft?.IsRotation == true ? Visibility.Visible : Visibility.Collapsed;
                PortTarget.Visibility = port ? Visibility.Visible : Visibility.Collapsed;
                if (!port) PortChoice.ItemsSource = null;
                BodyTab.Header = port || boolean ? draft.Header : "Параметры тела";
                System.Windows.Automation.AutomationProperties.SetName(Fields, (string)BodyTab.Header);
                CancelButton.Visibility = ApplyButton.Visibility = transform || boolean ? Visibility.Visible : Visibility.Collapsed;
                PickPointButton.Visibility = draft != null && !transform && !clone && !boolean ? Visibility.Visible : Visibility.Collapsed;
                string pointAction = port ? "Указать точку порта в 3D" : "Указать систему координат";
                PickPointButton.ToolTip = pointAction;
                System.Windows.Automation.AutomationProperties.SetName(PickPointButton, pointAction);
                Fields.Visibility = clone || boolean ? Visibility.Collapsed : Visibility.Visible;
                Fields.IsEnabled = draft != null;
                if (draft?.IsRotation == true)
                    ShowAxisPreset();
                UpdateDraftTabs(draft, actions, hasPlacement, placementSelected);
                Visibility = draft == null ? Visibility.Collapsed : Visibility.Visible;
            });
        }

        private void ShowBooleanOperands(ConstructionDraft draft)
        {
            BooleanOperandsPanel.Visibility = draft?.IsBoolean == true ? Visibility.Visible : Visibility.Collapsed;
            BooleanSourceChoice.Items.Clear();
            BooleanCutterName.Text = "";
            bool ordered = draft?.Operation == LuaPrimitiveSignatures.SubtractOperation;
            BooleanSourceLabel.Visibility = BooleanSourceChoice.Visibility = BooleanCutterLabel.Visibility =
                BooleanCutterName.Visibility = ordered ? Visibility.Visible : Visibility.Collapsed;
            BooleanGroupNames.Visibility = draft?.IsBoolean == true && !ordered ? Visibility.Visible : Visibility.Collapsed;
            BooleanGroupNames.Text = draft?.IsBoolean == true && !ordered
                ? string.Join("\n", draft.BooleanChoices.Select(choice => choice.Name)) : "";
            if (!ordered)
                return;
            foreach (var choice in draft.BooleanChoices)
                BooleanSourceChoice.Items.Add(new ComboBoxItem { Content = choice.Name, Tag = choice.Id });
            BooleanSourceChoice.SelectedIndex = -1;
        }

        private void ChooseBooleanSource(object sender, SelectionChangedEventArgs args)
        {
            if (_changingDraft || Draft?.IsBoolean != true ||
                !(BooleanSourceChoice.SelectedItem is ComboBoxItem item) || !(item.Tag is Guid source))
                return;
            Draft.ChooseBooleanSource(source);
            BooleanCutterName.Text = Draft.BooleanChoices.Single(choice => choice.Id == Draft.BooleanOperands[1]).Name;
            DraftChanged?.Invoke();
        }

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
    }
}
