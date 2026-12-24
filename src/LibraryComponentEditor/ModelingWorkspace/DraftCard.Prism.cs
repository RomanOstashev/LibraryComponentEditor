using System;
using System.Windows;
using System.Windows.Controls;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class DraftCard
    {
        internal bool HasPendingPrismInput => Draft?.IsPrism == true && _editingInput != null;
        private void RefreshPrismTools()
        {
            if (PrismVertexTools == null)
                return;
            bool show = Draft?.IsPrism == true && !IsPlacementSelected;
            PrismVertexTools.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (!show)
                return;
            PrismVertexCountText.Text = $"Вершин: {Draft.PrismVertexCount} · контур замкнут";
            AddPrismVertexButton.IsEnabled = Draft.PrismVertexCount < LuaPrimitiveSignatures.MaxPrismVertices;
            RemovePrismVertexButton.IsEnabled = Draft.PrismVertexCount > 3 && Draft.PrismVertexIndex(Fields.SelectedItem as DraftField) >= 0;
        }

        private void PrismFieldSelectionChanged(object sender, SelectionChangedEventArgs args)
        {
            if (!_changingDraft)
                RefreshPrismTools();
        }

        private void AddPrismVertex(object sender, RoutedEventArgs args) => ChangePrismVertices(add: true);
        private void RemovePrismVertex(object sender, RoutedEventArgs args) => ChangePrismVertices(add: false);

        private void ChangePrismVertices(bool add)
        {
            if (Draft?.IsPrism != true || IsPlacementSelected || !FinishInlineInput())
                return;
            var draft = Draft;
            int selected = draft.PrismVertexIndex(Fields.SelectedItem as DraftField);
            if (add && selected < 0)
                selected = draft.PrismVertexCount - 1;
            if (!add && selected < 0)
                return;
            var choices = _parameterChoices;
            UpdateDraftAndNotify(() =>
            {
                if (!(add ? draft.AddPrismVertex(selected, choices) : draft.RemovePrismVertex(selected)))
                    return;
                _parameterChoices = null;
                SetParameterChoices(choices);
                RefreshFields();
                int vertex = Math.Min(add ? selected + 1 : selected, draft.PrismVertexCount - 1);
                Fields.SelectedItem = draft.Fields[1 + 2 * vertex];
                Fields.ScrollIntoView(Fields.SelectedItem);
                RefreshPrismTools();
            });
        }
    }
}
