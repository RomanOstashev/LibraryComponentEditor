using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class DraftCard
    {
        private PlacementChoiceRow _placementChoiceRow;
        // Remember the last explicit creation preset, not a basis inferred
        // from selecting an existing node or from picking a solid face.
        internal int LastBasisPreset { get; private set; }

        private void RefreshPlacementControls()
        {
            BasisPresetPanel.Visibility = Draft?.IsPlacementBasis == true ? Visibility.Visible : Visibility.Collapsed;
            RefreshBasisPreset();
        }

        private sealed class PlacementChoiceRow : ChoiceRow
        {
            internal PlacementChoiceRow(ConstructionDraft draft)
            {
                Choices = draft.PlacementChoices;
                Selected = draft.CurrentPlacementChoice;
            }
            public override string Label => "Система координат";
            public override bool IsPlacementSelector => true;
            public PlacementChoice[] Choices { get; }
            public PlacementChoice Selected { get; }
        }

        private void ChoosePlacementReference(object sender, SelectionChangedEventArgs args)
        {
            var selector = (ComboBox)sender;
            if (_changingDraft || Draft?.CanChoosePlacementReference != true ||
                _placementChoiceRow == null || !ReferenceEquals(selector.DataContext, _placementChoiceRow) ||
                !(selector.SelectedItem is PlacementChoice choice) || choice == Draft.CurrentPlacementChoice)
                return;
            var originalDraft = Draft;
            if (!FinishInlineInput())
            {
                ChangeDraftState(() => selector.SetCurrentValue(ComboBox.SelectedItemProperty, Draft.CurrentPlacementChoice));
                return;
            }

            // Committing a neighboring formula can reload the saved card.
            // Resolve the selection by its semantic identity in the new
            // choice list, not by a stale ComboBox item from the old draft.
            var draft = Draft;
            if (draft?.CanChoosePlacementReference != true || draft.TargetId != originalDraft.TargetId
                || draft.Operation != originalDraft.Operation)
                return;
            var currentChoice = draft.PlacementChoices.FirstOrDefault(candidate =>
                candidate.Id == choice.Id && candidate.IsLegacy == choice.IsLegacy);
            if (currentChoice == null)
                return;
            UpdateDraftAndNotify(() =>
            {
                if (draft.ChoosePlacement(currentChoice))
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
            if (!Draft.TargetId.HasValue)
                LastBasisPreset = index;
            UpdateDraftAndNotify(() => Draft.SetBasisPreset(index));
        }
    }
}
