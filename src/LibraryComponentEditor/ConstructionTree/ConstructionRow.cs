using System;
using System.Collections.Generic;
using System.Linq;

namespace LibraryComponentEditor.ConstructionTree
{
    internal sealed class ConstructionRow
    {
        private ConstructionRow(ConstructionNode node, string caption, string icon, string hint,
            IReadOnlyList<ConstructionRow> inputs = null)
        {
            Node = node;
            Caption = caption;
            Icon = icon;
            Hint = hint;
            Inputs = inputs ?? Array.Empty<ConstructionRow>();
        }

        public ConstructionNode Node { get; }
        public string Caption { get; }
        public string Icon { get; }
        public string Hint { get; }
        public IReadOnlyList<ConstructionRow> Inputs { get; }

        internal static ConstructionRow Create(ConstructionModel model, ConstructionNode node) =>
            CreateConstruction(node, RoleLabel(model.GetRole(node.Id)), CreateInputs(model, node));

        private static ConstructionRow CreateConstruction(ConstructionNode node, string role,
            IReadOnlyList<ConstructionRow> inputs = null)
        {
            if (node.Operation == "CreateBlock")
                return new ConstructionRow(node, "Параллелепипед", "Block", node.Name, inputs);
            if (node.Operation == null && node.Name == "Фрагмент Lua")
                return new ConstructionRow(node, node.Name, "Code", null, inputs);
            if (node.DeclaredParameter != null)
                return new ConstructionRow(node, $"{node.Name} · Объявление параметра", "ParameterDeclaration",
                    node.DeclaredParameter, inputs);

            return new ConstructionRow(node, $"{node.Name} · {role}", null, null, inputs);
        }

        private static IReadOnlyList<ConstructionRow> CreateInputs(ConstructionModel model, ConstructionNode node)
        {
            if (node.Arguments.Count == 0)
            {
                // Operand rows link to existing nodes without repeating the entire subgraph.
                return node.Inputs.Select(input => CreateConstruction(model.GetNode(input.NodeId),
                    input.ConsumesSolid ? "Операнд" : "Значение")).ToArray();
            }

            var rows = new List<ConstructionRow>();
            var placement = new List<ConstructionRow>();
            foreach (var argument in node.Arguments)
            {
                var target = argument.InputId.HasValue ? model.GetNode(argument.InputId.Value) : node;
                string name = argument.InputId.HasValue ? target.Name : argument.ParameterPath;
                string icon = argument.ParameterPath == null ? null : "ParameterUse";
                var row = new ConstructionRow(target, $"{name} · {argument.Name}", icon, argument.ParameterPath);
                (argument.InPlacement ? placement : rows).Add(row);
            }

            if (placement.Count > 0)
                rows.Add(new ConstructionRow(node, "Система координат", "Placement", "oPlacement · Placement3D", placement));
            return rows;
        }

        private static string RoleLabel(ConstructionRole role)
        {
            switch (role)
            {
                case ConstructionRole.Auxiliary: return "Вспомогательное";
                case ConstructionRole.Operand: return "Операнд";
                case ConstructionRole.Unpublished: return "Вне геометрии";
                default: return "Результат";
            }
        }
    }
}
