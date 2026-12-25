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

        internal void ShowDraft(ConstructionDraft draft, ConstructionNode root,
            IReadOnlyList<ConstructionNode> actions, bool placementSelected)
        {
            UpdateDraftAndNotify(() =>
            {
                CloseCompletion();
                _editingInput = null;
                Draft = draft;
                _bodyId = root?.Id;
                _parameterChoices = null;
                bool transform = draft?.IsTransform == true;
                bool clone = draft?.IsClone == true;
                bool port = draft?.IsPort == true;
                bool boolean = draft?.IsBoolean == true;
                ShowBooleanOperands(draft);
                BodyTab.ToolTip = boolean || draft?.UsesDeferredEdits == true ? "Enter или щелчок в 3D-виде — применить, Esc — отменить"
                    : draft != null && !port && !transform && !clone && !draft.TargetId.HasValue
                    ? "Enter — создать тело, Esc — закрыть параметры" : null;
                RotationAxis.Visibility = draft?.IsRotation == true ? Visibility.Visible : Visibility.Collapsed;
                PortTarget.Visibility = port ? Visibility.Visible : Visibility.Collapsed;
                if (!port) PortChoice.ItemsSource = null;
                BodyTab.Header = port || boolean || draft?.IsPlacementBasis == true ? draft.Header
                    : root?.Output == ConstructionOutput.Auxiliary ? ConstructionLabels.Action(root.Operation, root.Output) ?? ConstructionLabels.Placement(root.Operation)
                    : "Параметры тела";
                System.Windows.Automation.AutomationProperties.SetName(Fields, (string)BodyTab.Header);
                CancelButton.Visibility = ApplyButton.Visibility = transform ? Visibility.Visible : Visibility.Collapsed;
                PickPointButton.Visibility = draft != null && !transform && !clone && !boolean && !draft.IsPlacementBasis ? Visibility.Visible : Visibility.Collapsed;
                string pointAction = port ? "Указать точку порта в 3D"
                    : draft?.IsPlacementBasis == true ? "Указать начало системы координат в 3D"
                    : LuaPrimitiveSignatures.UsesCenterPoint(draft?.Operation) ? "Указать центр" : "Указать систему координат";
                PickPointButton.ToolTip = pointAction;
                System.Windows.Automation.AutomationProperties.SetName(PickPointButton, pointAction);
                Fields.Visibility = clone || boolean ? Visibility.Collapsed : Visibility.Visible;
                Fields.IsEnabled = draft != null;
                if (draft?.IsRotation == true)
                    ShowAxisPreset();
                UpdateDraftTabs(draft, root, actions, placementSelected);
                Visibility = draft == null ? Visibility.Collapsed : Visibility.Visible;
            });
        }

        internal void UpdateDraftAndNotify(Action change)
        {
            ChangeDraftState(change);
            NotifyDraftChanged();
        }

        private void NotifyDraftChanged()
        {
            DraftChanged?.Invoke();
            RefreshBasisPreset();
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
