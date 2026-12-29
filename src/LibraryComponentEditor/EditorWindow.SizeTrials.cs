using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace LibraryComponentEditor
{
    public partial class EditorWindow
    {
        private void RefreshTrialOptions()
        {
            var options = SourcesPane.TrialOptions.ToArray();
            if (options.Length == 0 && InspectorTabs.SelectedItem == SizeTrialTab)
                InspectorTabs.SelectedItem = MetadataTab;
            SizeTrialTab.Visibility = options.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            SizeTrials.SetOptions(options);
            if (SourcesPane.TrialRevalidationError is string error)
                SizeTrials.ShowError(error);
        }

        private void ApplyTrials(IReadOnlyDictionary<(string Group, string Name), double> values)
        {
            if (!SourcesPane.TrySetTrials(values, out string error))
            {
                SizeTrials.ShowError(SourcesPane.TrialRevalidationError == null ? error : error + " Показаны значения по умолчанию.");
                return;
            }
            SizeTrials.ShowError(null);
            if (SourcesPane.TrialActive && (ModelingDraft.Draft?.IsPort == true || ModelingDraft.Draft?.IsPlacementBasis == true))
                Scene.SetWorkPlanePicking(false);
            RefreshVisibilityRows();
            RefreshAcceptedGeometry();
            RefreshPortMarker();
            UpdateDraftPreview();
        }
    }
}
