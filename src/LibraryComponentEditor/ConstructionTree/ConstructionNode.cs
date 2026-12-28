using System;
using System.Collections.Generic;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree
{
    internal sealed class ConstructionInput
    {
        public ConstructionInput(Guid nodeId, bool consumesSolid)
        {
            if (nodeId == Guid.Empty)
                throw new ArgumentException("Ожидался идентификатор входного построения.", nameof(nodeId));

            NodeId = nodeId;
            ConsumesSolid = consumesSolid;
        }

        public Guid NodeId { get; }
        public bool ConsumesSolid { get; }
    }

    internal sealed class ConstructionArgument
    {
        internal ConstructionArgument(string name, Guid? inputId, string parameterPath, bool inPlacement)
        {
            Name = name;
            InputId = inputId;
            ParameterPath = parameterPath;
            InPlacement = inPlacement;
        }

        internal string Name { get; }
        internal Guid? InputId { get; }
        internal string ParameterPath { get; }
        internal bool InPlacement { get; }
    }

    // Offsets are measured in UTF-16 code units within the current script.lua snapshot.
    internal sealed class LuaSourceRange
    {
        public LuaSourceRange(int start, int length)
        {
            if (start < 0)
                throw new ArgumentOutOfRangeException(nameof(start));
            if (length <= 0 || length > int.MaxValue - start)
                throw new ArgumentOutOfRangeException(nameof(length));

            Start = start;
            Length = length;
        }

        public int Start { get; }
        public int Length { get; }
    }

    internal sealed class ConstructionNode
    {
        public ConstructionNode(Guid id, string name, ConstructionOutput output, LuaSourceRange source,
            params ConstructionInput[] inputs)
            : this(id, name, null, output, source, null, Array.Empty<ConstructionArgument>(), inputs) { }

        internal ConstructionNode(Guid id, string name, string operation, ConstructionOutput output, LuaSourceRange source,
            string declaredParameter, ConstructionArgument[] arguments, ConstructionInput[] inputs, bool hasPlacement = false, string luaName = null, bool? tangentEdgesVisible = null)
        {
            if (id == Guid.Empty)
                throw new ArgumentException("Ожидался идентификатор построения.", nameof(id));
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Ожидалось имя построения.", nameof(name));
            if (output != ConstructionOutput.Auxiliary && output != ConstructionOutput.Solid)
                throw new ArgumentOutOfRangeException(nameof(output));
            if (inputs == null)
                throw new ArgumentNullException(nameof(inputs));
            if (inputs.Any(input => input == null))
                throw new ArgumentException("Вход построения не задан.", nameof(inputs));

            Id = id;
            Name = name;
            LuaName = luaName ?? name;
            Operation = operation;
            Output = output;
            Source = source;
            DeclaredParameter = declaredParameter;
            HasPlacement = hasPlacement;
            TangentEdgesVisible = tangentEdgesVisible;
            Arguments = Array.AsReadOnly(arguments);
            Inputs = Array.AsReadOnly((ConstructionInput[])inputs.Clone());
        }

        public Guid Id { get; }
        public string Name { get; }
        public string Operation { get; }
        public ConstructionOutput Output { get; }
        public LuaSourceRange Source { get; }
        public IReadOnlyList<ConstructionInput> Inputs { get; }
        internal string LuaName { get; }
        internal bool HasPlacement { get; }
        internal bool? TangentEdgesVisible { get; }
        internal string DeclaredParameter { get; }
        internal IReadOnlyList<ConstructionArgument> Arguments { get; }
    }
}
