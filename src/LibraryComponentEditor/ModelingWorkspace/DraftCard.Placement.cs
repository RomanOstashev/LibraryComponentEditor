using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class DraftCard
    {
        private void RefreshPlacementControls()
        {
            if (PlacementReferencePanel == null)
                return;
            var draft = Draft;
            PlacementReferencePanel.Visibility = draft?.SupportsNamedPlacement == true && draft.PlacementChoices.Length > 1
                ? Visibility.Visible : Visibility.Collapsed;
            PlacementReferenceChoice.ItemsSource = draft?.PlacementChoices;
            PlacementReferenceChoice.SelectedItem = draft?.PlacementChoices.FirstOrDefault(choice => choice.Id == draft.PlacementId);
            BasisPresetPanel.Visibility = draft?.IsPlacementBasis == true ? Visibility.Visible : Visibility.Collapsed;
            RefreshBasisPreset();
        }

        private void ChoosePlacementReference(object sender, SelectionChangedEventArgs args)
        {
            if (_changingDraft || Draft?.SupportsNamedPlacement != true ||
                !(PlacementReferenceChoice.SelectedItem is PlacementChoice choice) || choice.Id == Draft.PlacementId)
                return;
            if (!FinishInlineInput())
            {
                ChangeDraftState(RefreshPlacementControls);
                return;
            }
            UpdateDraftAndNotify(() =>
            {
                if (Draft.ChoosePlacement(choice))
                {
                    var choices = _parameterChoices;
                    _parameterChoices = null;
                    SetParameterChoices(choices);
                    RefreshFields();
                }
            });
        }

        private void RefreshBasisPreset()
        {
            if (Draft?.IsPlacementBasis != true)
                return;
            var axes = Draft.Fields.Skip(3).Select(field => field.TryRead(_parameterChoices, out double value) ? value : double.NaN).ToArray();
            int preset = axes.SequenceEqual(new[] { 0d, 0, 1, 1, 0, 0 }) ? 0
                : axes.SequenceEqual(new[] { 0d, -1, 0, 1, 0, 0 }) ? 1
                : axes.SequenceEqual(new[] { 1d, 0, 0, 0, 1, 0 }) ? 2 : 3;
            ChangeDraftState(() =>
            {
                BasisPreset.SelectedIndex = preset;
                BasisPreset.IsEnabled = Draft.Fields.Skip(3).All(field => !field.IsInputReadOnly);
            });
        }

        private void ChooseBasisPreset(object sender, SelectionChangedEventArgs args)
        {
            int index = BasisPreset.SelectedIndex;
            if (_changingDraft || Draft?.IsPlacementBasis != true || index < 0 ||
                index > 2 || !FinishInlineInput())
                return;
            UpdateDraftAndNotify(() =>
            {
                Draft.SetBasisPreset(index);
                RefreshBasisPreset();
            });
        }
    }
}
