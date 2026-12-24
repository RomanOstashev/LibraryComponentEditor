using System;
using System.Windows.Controls;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class DraftCard
    {
        private CylinderBaseRow _baseChoiceRow;
        internal Func<string, string> CommitCylinderBase { get; set; }

        internal void ChangeNewCylinderBase(string operation)
        {
            UpdateDraftAndNotify(() =>
            {
                if (Draft.ChangeNewCylinderBase(operation))
                    RefreshFields();
            });
        }

        private void ChooseCylinderBase(object sender, SelectionChangedEventArgs args)
        {
            var choice = (ComboBox)sender;
            if (_changingDraft || _baseChoiceRow == null || !ReferenceEquals(choice.DataContext, _baseChoiceRow) ||
                choice.SelectedIndex < 0 || !LuaPrimitiveSignatures.IsCylinder(Draft?.Operation) ||
                choice.SelectedIndex == _baseChoiceRow.SelectedIndex)
                return;

            var operation = choice.SelectedIndex == 1
                ? LuaPrimitiveSignatures.EllipticalCylinderOperation : LuaPrimitiveSignatures.CylinderOperation;
            string error = CommitCylinderBase?.Invoke(operation);
            if (error == null)
                return;
            ChangeDraftState(() => choice.SetCurrentValue(ComboBox.SelectedIndexProperty, _baseChoiceRow?.SelectedIndex ?? -1));
            ShowError(error);
        }

        // A presentation row only; it is not a number and cannot participate in
        // formulas, dimensions, parameter bindings or source argument indexes.
        private sealed class CylinderBaseRow
        {
            internal CylinderBaseRow(string operation) =>
                SelectedIndex = operation == LuaPrimitiveSignatures.EllipticalCylinderOperation ? 1 : 0;
            public string Label => "Основание";
            public bool IsBaseSelector => true;
            public bool WrapLabel => false;
            public bool IsInputReadOnly => true;
            public bool HasParameter => false;
            public string ParameterPath => null;
            public string ValueHint => "";
            public string Text => "";
            public int SelectedIndex { get; }
        }
    }
}
