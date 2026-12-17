using System;
using System.Collections.Generic;
using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;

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

        internal static IEnumerable<ConstructionRow> CreateRoots(ConstructionModel model)
        {
            var declarations = model.Nodes.Where(node => node.DeclaredParameter != null)
                .Select(node => CreateConstruction(node, null)).ToArray();
            if (declarations.Length != 0)
                yield return new ConstructionRow(null, "Объявление параметра", "ParameterDeclaration", null, declarations);

            foreach (var node in model.Nodes.Where(node => node.DeclaredParameter == null && !ConstructionModel.IsSolidAction(node)))
                yield return CreateTree(model, node);
        }

        private static ConstructionRow CreateTree(ConstructionModel model, ConstructionNode node)
        {
            var actions = model.GetDependents(node.Id).Where(action =>
                ConstructionModel.IsSolidAction(action) && action.Inputs[0].NodeId == node.Id)
                .Select(action => CreateTree(model, action));
            return CreateConstruction(node, RoleLabel(model.GetRole(node.Id)), CreateInputs(model, node).Concat(actions).ToArray());
        }

        private static ConstructionRow CreateConstruction(ConstructionNode node, string role,
            IReadOnlyList<ConstructionRow> inputs = null)
        {
            if (node.Operation == "CreateBlock")
                return new ConstructionRow(node, "Параллелепипед", "Block", node.Name, inputs);
            if (node.Operation == "CreateRightCircularCylinder")
                return new ConstructionRow(node, "Цилиндр", "Cylinder", node.Name, inputs);
            if (node.Operation == "Shift")
                return new ConstructionRow(node, "Перемещение", "Shift", node.LuaName, inputs);
            if (node.Operation == "Rotate")
                return new ConstructionRow(node, "Поворот", "Rotate", node.LuaName, inputs);
            if (node.Operation == "Clone")
                return new ConstructionRow(node, "Копия тела", "Clone", node.Name, inputs);
            if (node.Operation == null && node.Name == "Фрагмент Lua")
                return new ConstructionRow(node, node.Name, "Code", null, inputs);
            if (node.DeclaredParameter != null)
                return new ConstructionRow(node, node.Name, "ParameterDeclaration",
                    node.DeclaredParameter, inputs);

            return new ConstructionRow(node, $"{node.Name} · {role}", null, null, inputs);
        }

        private static IReadOnlyList<ConstructionRow> CreateInputs(ConstructionModel model, ConstructionNode node)
        {
            bool action = ConstructionModel.IsSolidAction(node);
            if (node.Arguments.Count == 0 && !node.HasPlacement)
            {
                if (action)
                    return Array.Empty<ConstructionRow>();
                // Operand rows link to existing nodes without repeating the entire subgraph.
                return node.Inputs.Select(input => CreateConstruction(model.GetNode(input.NodeId),
                    input.ConsumesSolid ? "Операнд" : "Значение")).ToArray();
            }

            var rows = node.Inputs.Select(input => model.GetNode(input.NodeId)).Where(input => !action && input.Output == ConstructionOutput.Solid)
                .Select(input => CreateConstruction(input, "Исходное тело")).ToList();
            var arguments = CreateArguments(model, node, node.Arguments.Where(argument => !argument.InPlacement)).ToList();
            var placement = CreateArguments(model, node, node.Arguments.Where(argument => argument.InPlacement)).ToArray();
            if (node.HasPlacement)
                arguments.Add(new ConstructionRow(null, "Система координат", "Placement", "oPlacement · Placement3D", placement));
            if (LuaPrimitiveSignatures.HasEditablePlacement(node.Operation) && arguments.Count > 0)
                rows.Add(new ConstructionRow(null, "Назначение параметров", null, null, arguments));
            else
                rows.AddRange(arguments);
            return rows;
        }

        private static IEnumerable<ConstructionRow> CreateArguments(ConstructionModel model, ConstructionNode node,
            IEnumerable<ConstructionArgument> arguments)
        {
            foreach (var group in arguments.GroupBy(argument => argument.Name))
            {
                var inputs = group.Where(argument => argument.InputId.HasValue || argument.ParameterPath != null).Select(argument =>
                {
                    var target = argument.InputId.HasValue ? model.GetNode(argument.InputId.Value) : node;
                    string name = argument.InputId.HasValue ? target.Name : argument.ParameterPath;
                    string icon = argument.ParameterPath == null ? null : "ParameterUse";
                    return new ConstructionRow(target, name, icon, argument.ParameterPath);
                }).ToArray();
                yield return new ConstructionRow(null, group.Key, null, null, inputs);
            }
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
