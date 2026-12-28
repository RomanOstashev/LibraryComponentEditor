using System;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal readonly struct EditableConstruction
    {
        internal EditableConstruction(double[] values, bool[] readOnly, bool[] bindable,
            StyleParameterOption[] boundParameters, string[] formulas, string operation, Guid? inputId, Guid? placementId = null)
        {
            Values = values;
            ReadOnly = readOnly;
            Bindable = bindable;
            BoundParameters = boundParameters;
            Formulas = formulas;
            Operation = operation;
            InputId = inputId;
            PlacementId = placementId;
        }

        internal double[] Values { get; }
        internal bool[] ReadOnly { get; }
        internal bool[] Bindable { get; }
        internal StyleParameterOption[] BoundParameters { get; }
        internal string[] Formulas { get; }
        internal string Operation { get; }
        internal Guid? InputId { get; }
        internal Guid? PlacementId { get; }
    }
}
