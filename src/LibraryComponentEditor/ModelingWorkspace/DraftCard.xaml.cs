using System;
using System.Collections.Generic;
using System.Linq;
using LibraryComponentEditor.ParametersJson;
using System.Windows;
using System.Windows.Controls;
using LibraryComponentEditor.ConstructionTree;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class DraftCard : TabControl
    {
        private bool _changingDraft;
        internal event Action PrimitiveEditFinished;
        internal event Action PortEditFinished;
        internal Func<string, string> ReassignPort { get; set; }
        internal ConstructionDraft Draft { get; private set; }
        internal event Action DraftChanged;
        internal bool HasPendingPortInput => Draft?.IsPort == true && _editingInput != null;
        internal Func<int, string, string> CommitFieldInput { get; set; }
        internal event Action WorkPlanePointRequested;
        internal event Action PortFaceRequested;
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
                BodyTab.ToolTip = draft != null && !port && !transform && !clone && !draft.TargetId.HasValue
                    ? "Enter — создать тело, Esc — закрыть параметры" : null;
                RotationAxis.Visibility = draft?.IsRotation == true ? Visibility.Visible : Visibility.Collapsed;
                PortTarget.Visibility = port ? Visibility.Visible : Visibility.Collapsed;
                if (!port) PortChoice.ItemsSource = null;
                BindPortFaceButton.Visibility = port ? Visibility.Visible : Visibility.Collapsed;
                BodyTab.Header = port ? draft.Header : "Параметры тела";
                System.Windows.Automation.AutomationProperties.SetName(Fields, (string)BodyTab.Header);
                CancelButton.Visibility = ApplyButton.Visibility = transform ? Visibility.Visible : Visibility.Collapsed;
                PickPointButton.Visibility = draft != null && !transform && !clone ? Visibility.Visible : Visibility.Collapsed;
                string pointAction = port ? "Указать точку порта в 3D" : "Указать систему координат";
                PickPointButton.ToolTip = pointAction;
                System.Windows.Automation.AutomationProperties.SetName(PickPointButton, pointAction);
                Fields.Visibility = clone ? Visibility.Collapsed : Visibility.Visible;
                Fields.IsEnabled = draft != null;
                if (draft?.IsRotation == true)
                    ShowAxisPreset();
                UpdateDraftTabs(draft, actions, hasPlacement, placementSelected);
                Visibility = draft == null ? Visibility.Collapsed : Visibility.Visible;
            });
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

        internal void SetPortChoices(IEnumerable<StyleEntry> ports)
        {
            ChangeDraftState(() =>
            {
                var entries = ports.OrderBy(port => port.Text).ThenBy(port => port.Name, StringComparer.Ordinal).ToArray();
                PortChoice.ItemsSource = entries;
                PortChoice.SelectedValue = Draft?.PortName;
                PortChoice.IsEnabled = Draft?.IsPlacedPort == true && entries.Length > 1;
            });
        }

        private void ChoosePort(object sender, SelectionChangedEventArgs args)
        {
            if (_changingDraft || Draft?.IsPlacedPort != true
                || !(args.AddedItems.OfType<StyleEntry>().FirstOrDefault() is StyleEntry selected)
                || selected.Name == Draft.PortName)
                return;
            var draft = Draft;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
            {
                if (Draft != draft || !ReferenceEquals(PortChoice.SelectedItem, selected))
                    return;
                string error = ReassignPort?.Invoke(selected.Name);
                if (error == null)
                    return;
                ChangeDraftState(() => PortChoice.SelectedValue = draft.PortName);
                ShowError(error);
            }));
        }

        internal void SetCanBindPortFace(bool enabled) => BindPortFaceButton.IsEnabled = enabled;

        private void RequestPortFace(object sender, RoutedEventArgs args) => PortFaceRequested?.Invoke();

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
