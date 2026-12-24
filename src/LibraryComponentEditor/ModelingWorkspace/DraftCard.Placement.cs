using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using LibraryComponentEditor.ConstructionTree.Lua;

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
            int preset = PlacementBasis.PresetIndex(axes);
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
                index >= PlacementBasis.PresetCount)
                return;
            if (!FinishInlineInput())
            {
                RefreshBasisPreset();
                return;
            }
            UpdateDraftAndNotify(() => Draft.SetBasisPreset(index));
        }
    }
}
