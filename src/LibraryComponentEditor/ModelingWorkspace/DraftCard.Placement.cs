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

        private sealed class PlacementChoiceRow
        {
            internal PlacementChoiceRow(ConstructionDraft draft)
            {
                Choices = draft.PlacementChoices;
                Selected = draft.CurrentPlacementChoice;
            }
            public string Label => "Система координат";
            public bool IsPlacementSelector => true;
            public bool IsBaseSelector => false;
            public bool WrapLabel => false;
            public bool IsInputReadOnly => true;
            public bool HasParameter => false;
            public string ParameterPath => null;
            public string ValueHint => "";
            public string Text => "";
            public int SelectedIndex => -1;
            public PlacementChoice[] Choices { get; }
            public PlacementChoice Selected { get; }
        }

        private void ChoosePlacementReference(object sender, SelectionChangedEventArgs args)
        {
            var selector = (ComboBox)sender;
            if (_changingDraft || Draft?.SupportsNamedPlacement != true ||
                _placementChoiceRow == null || !ReferenceEquals(selector.DataContext, _placementChoiceRow) ||
                !(selector.SelectedItem is PlacementChoice choice) || choice == Draft.CurrentPlacementChoice)
                return;
            if (!FinishInlineInput())
            {
                ChangeDraftState(() => selector.SetCurrentValue(ComboBox.SelectedItemProperty, Draft.CurrentPlacementChoice));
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
            if (!Draft.TargetId.HasValue)
                LastBasisPreset = index;
            UpdateDraftAndNotify(() => Draft.SetBasisPreset(index));
        }
    }
}
