using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using LibraryComponentEditor.ConstructionTree;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class DraftCard
    {
        private sealed class OperandChoice
        {
            internal OperandChoice(Guid id, string name) { Id = id; Name = name; }
            public Guid Id { get; }
            public string Name { get; }
        }

        private sealed class OperandRow : INotifyPropertyChanged
        {
            private Guid? _selected;
            internal OperandRow(int index, string label, IReadOnlyList<OperandChoice> choices, bool canChoose)
            { Index = index; Label = label; Choices = choices; CanChoose = canChoose; }
            internal int Index { get; }
            public string Label { get; }
            public IReadOnlyList<OperandChoice> Choices { get; }
            public bool CanChoose { get; }
            public Guid? Selected
            {
                get => _selected;
                set
                {
                    if (_selected == value) return;
                    _selected = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Selected)));
                }
            }
            public event PropertyChangedEventHandler PropertyChanged;
        }

        private OperandRow[] _operandRows = Array.Empty<OperandRow>();

        private void ShowBooleanOperands(ConstructionDraft draft)
        {
            BooleanOperandsPanel.Visibility = draft?.IsBoolean == true ? Visibility.Visible : Visibility.Collapsed;
            _operandRows = Array.Empty<OperandRow>();
            if (draft?.IsBoolean == true)
            {
                var choices = draft.BooleanChoices.Select(choice => new OperandChoice(choice.Id, choice.Name)).ToArray();
                bool ordered = draft.Operation == LuaPrimitiveSignatures.SubtractOperation;
                _operandRows = Enumerable.Range(0, ordered ? 2 : draft.BooleanOperands.Length)
                    .Select(index => new OperandRow(index, ConstructionLabels.BooleanOperand(draft.Operation, index),
                        choices, ordered)).ToArray();
                UpdateBooleanRowValues();
            }
            BooleanOperandsPanel.ItemsSource = _operandRows;
        }

        private void UpdateBooleanRowValues()
        {
            foreach (var row in _operandRows)
                row.Selected = Draft.BooleanOperands.Length > row.Index ? (Guid?)Draft.BooleanOperands[row.Index] : null;
        }

        private void ChooseBooleanOperand(object sender, SelectionChangedEventArgs args)
        {
            if (_changingDraft || Draft?.IsBoolean != true || !(sender is ComboBox choice)
                || !(choice.DataContext is OperandRow row) || !row.CanChoose || !_operandRows.Contains(row)
                || !(choice.SelectedItem is OperandChoice selected) || row.Selected == selected.Id)
                return;
            UpdateDraftAndNotify(() =>
            {
                Draft.ChooseBooleanOperand(row.Index, selected.Id);
                UpdateBooleanRowValues();
            });
        }
    }
}
