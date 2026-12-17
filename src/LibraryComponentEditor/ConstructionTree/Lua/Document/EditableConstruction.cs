using System;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor.ConstructionTree.Lua
{
    internal readonly struct EditableConstruction
    {
        internal EditableConstruction(double[] values, bool[] readOnly, bool[] bindable,
            StyleParameterOption[] boundParameters, string[] formulas, string operation, Guid? inputId)
        {
            Values = values;
            ReadOnly = readOnly;
            Bindable = bindable;
            BoundParameters = boundParameters;
            Formulas = formulas;
            Operation = operation;
            InputId = inputId;
        }

        internal double[] Values { get; }
        internal bool[] ReadOnly { get; }
        internal bool[] Bindable { get; }
        internal StyleParameterOption[] BoundParameters { get; }
        internal string[] Formulas { get; }
        internal string Operation { get; }
        internal Guid? InputId { get; }
    }
}
