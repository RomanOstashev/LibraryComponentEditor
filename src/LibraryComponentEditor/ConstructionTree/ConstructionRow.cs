using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using LibraryComponentEditor.ConstructionTree.Lua;

namespace LibraryComponentEditor.ConstructionTree
{
    internal sealed class ConstructionRow : INotifyPropertyChanged
    {
        private ConstructionRow(ConstructionNode node, string caption, string icon, string hint,
            IReadOnlyList<ConstructionRow> inputs = null, Guid? editorTargetId = null, bool opensPlacement = false, string portName = null)
        {
            Node = node;
            PortName = portName;
            EditorTargetId = editorTargetId;
            OpensPlacement = opensPlacement;
            Caption = caption;
            Icon = icon;
            Hint = hint;
            Inputs = inputs ?? Array.Empty<ConstructionRow>();
        }

        public int Depth { get; internal set; }
        public ConstructionNode Node { get; }
        public string Caption { get; private set; }
        public string Icon { get; }
        public string Hint { get; }
        public IReadOnlyList<ConstructionRow> Inputs { get; }
        private string _visibilityState = "Unavailable";
        public string VisibilityState
        {
            get => _visibilityState;
            internal set { if (_visibilityState != value) { _visibilityState = value; Notify(nameof(VisibilityState)); } }
        }
        internal bool IsConstruction { get; private set; }
        internal bool IsOperandLink { get; private set; }
        private bool _isExpanded;
        private bool _isSelectedInSet;
        public bool IsExpanded
        {
            get => _isExpanded;
            set { if (_isExpanded != value) { _isExpanded = value; Notify(nameof(IsExpanded)); } }
        }
        public bool IsSelectedInSet
        {
            get => _isSelectedInSet;
            internal set { if (_isSelectedInSet != value) { _isSelectedInSet = value; Notify(nameof(IsSelectedInSet)); } }
        }
        public event PropertyChangedEventHandler PropertyChanged;
        private void Notify(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        internal Guid? EditorTargetId { get; }
        internal Guid? SceneSelectionNodeId => EditorTargetId ?? Node?.Id;
        internal bool OpensPlacement { get; }
        internal string PortName { get; }
        internal string PortRootName { get; private set; }

        internal static ConstructionRow CreatePort(string name, ConstructionModel model, IEnumerable<ConstructionArgument> arguments,
            IEnumerable<ConstructionArgument> pipeArguments)
        {
            var children = new List<ConstructionRow>();
            AddSection("Назначение параметров", arguments);
            AddSection("Трубопроводное подключение", pipeArguments);
            return new ConstructionRow(null, "Порт", "Port", name, children, portName: name) { PortRootName = name };

            void AddSection(string label, IEnumerable<ConstructionArgument> inputs)
            {
                var fields = CreateArguments(model, null, inputs, null, false, name).ToArray();
                if (fields.Length != 0)
                    children.Add(new ConstructionRow(null, label, null, null, fields, portName: name));
            }
        }

        internal (Guid? Node, string Caption, string Icon, string Hint, bool Construction) StateKey =>
            (Node?.Id, Node == null ? Caption : null, Icon, Node == null ? Hint : null, IsConstruction);

        internal static IEnumerable<ConstructionRow> CreateRoots(ConstructionModel model)
        {
            var declarations = model.Nodes.Where(node => node.DeclaredParameter != null)
                .Select(node => CreateConstruction(node, null)).ToArray();
            if (declarations.Length != 0)
                yield return new ConstructionRow(null, "Объявление параметра", "ParameterDeclaration", null, declarations);

            var projection = new ConstructionTreeProjection(model);
            foreach (var node in projection.Roots)
                yield return CreateTree(model, projection, node);
        }

        private static ConstructionRow CreateTree(ConstructionModel model, ConstructionTreeProjection projection,
            ConstructionNode node, string operandRole = null)
        {
            var actions = projection.Actions(node).Select(action => CreateTree(model, projection, action));
            var inputs = LuaPrimitiveSignatures.IsBoolean(node.Operation)
                ? CreateBooleanOperands(model, projection, node)
                : CreateInputs(model, node);
            if (projection.HasDetachedSource(node))
                inputs = new[] { CreateOperandLink(model.GetNode(node.Inputs[0].NodeId),
                    node.Output == ConstructionOutput.Auxiliary ? "Исходная система координат" : "Исходное тело") }
                    .Concat(inputs).ToArray();
            var row = CreateConstruction(node, RoleLabel(model.GetRole(node.Id)), inputs.Concat(actions).ToArray());
            if (operandRole != null)
                row.Caption += " · " + operandRole;
            row.IsConstruction = true;
            return row;
        }

        private static IReadOnlyList<ConstructionRow> CreateBooleanOperands(ConstructionModel model,
            ConstructionTreeProjection projection, ConstructionNode node)
        {
            return node.Inputs.Select((input, index) =>
            {
                string role = ConstructionLabels.BooleanOperand(node.Operation, index);
                return projection.OwnsOperand(node, index, out var root)
                    ? CreateTree(model, projection, root, role)
                    : CreateOperandLink(model.GetNode(input.NodeId), role);
            }).ToArray();
        }

        private static ConstructionRow CreateOperandLink(ConstructionNode target, string role) =>
            new ConstructionRow(target, role + ": " + target.Name, "OperandLink", target.Name) { IsOperandLink = true };

        private static ConstructionRow CreateConstruction(ConstructionNode node, string role,
            IReadOnlyList<ConstructionRow> inputs = null)
        {
            if (node.Operation == "CreateBlock")
                return new ConstructionRow(node, "Параллелепипед", "Block", node.Name, inputs);
            if (LuaPrimitiveSignatures.IsCylinder(node.Operation))
                return new ConstructionRow(node, "Цилиндр", "Cylinder", node.Name, inputs);
            switch (node.Operation)
            {
                case LuaPrimitiveSignatures.PlacementOperation:
                    return new ConstructionRow(node, "Система координат", "Placement", node.Name, inputs);
                case LuaPrimitiveSignatures.PrismOperation:
                    return CreatePrimitiveRow("Призма", "Prism");
                case LuaPrimitiveSignatures.PyramidOperation:
                    return CreatePrimitiveRow("Пирамида", "Pyramid");
                case LuaPrimitiveSignatures.ConeOperation:
                    return CreatePrimitiveRow("Конус", "Cone");
                case LuaPrimitiveSignatures.SphereOperation:
                    return CreatePrimitiveRow("Сфера", "Sphere");
            }
            if (node.TangentEdgesVisible is bool showTangentEdges)
                return new ConstructionRow(node, showTangentEdges ? "Показывать касательные рёбра" : "Скрывать касательные рёбра",
                    node.Operation, node.LuaName, inputs);
            if (ConstructionLabels.Action(node.Operation, node.Output) is string action)
                return new ConstructionRow(node, action, node.Operation,
                    LuaPrimitiveSignatures.IsTransform(node.Operation) ? node.LuaName : node.Name, inputs);
            if (node.Operation == null && node.Name == "Фрагмент Lua")
                return new ConstructionRow(node, node.Name, "Code", null, inputs);
            if (node.DeclaredParameter != null)
                return new ConstructionRow(node, node.Name, "ParameterDeclaration",
                    node.DeclaredParameter, inputs);

            return new ConstructionRow(node, $"{node.Name} · {role}", null, null, inputs);

            ConstructionRow CreatePrimitiveRow(string title, string icon) =>
                new ConstructionRow(node, role == "Вне геометрии" ? title + " · Вне геометрии" : title, icon, node.Name, inputs);
        }

        private static IReadOnlyList<ConstructionRow> CreateInputs(ConstructionModel model, ConstructionNode node)
        {
            if (node.Operation == LuaPrimitiveSignatures.TransformOperation)
                return node.Inputs.Skip(1).Select(input => CreateOperandLink(model.GetNode(input.NodeId), "Система координат")).ToArray();

            bool action = ConstructionModel.IsSolidAction(node);
            if (node.Arguments.Count == 0 && !node.HasPlacement)
            {
                if (action)
                    return Array.Empty<ConstructionRow>();
                return node.Inputs.Select(input => CreateConstruction(model.GetNode(input.NodeId),
                    input.ConsumesSolid ? "Операнд" : "Значение")).ToArray();
            }

            var rows = node.Inputs.Select(input => model.GetNode(input.NodeId)).Where(input => !action && input.Output == ConstructionOutput.Solid)
                .Select(input => CreateConstruction(input, "Исходное тело")).ToList();
            Guid? editorTarget = LuaPrimitiveSignatures.HasEditablePlacement(node.Operation) || node.Operation == LuaPrimitiveSignatures.PlacementOperation ? (Guid?)node.Id : null;
            var arguments = CreateArguments(model, node, node.Arguments.Where(argument => !argument.InPlacement), editorTarget, false).ToList();
            var placement = CreateArguments(model, node, node.Arguments.Where(argument => argument.InPlacement), editorTarget, true)
                .Concat(node.Inputs.Select(input => model.GetNode(input.NodeId))
                    .Where(input => input.Output == ConstructionOutput.Auxiliary && LuaPrimitiveSignatures.IsBasisOperation(input.Operation))
                    .Select(input => CreateOperandLink(input, "Локальный базис"))).ToArray();
            if (node.HasPlacement)
                arguments.Add(new ConstructionRow(null, ConstructionLabels.Placement(node.Operation), "Placement",
                    LuaPrimitiveSignatures.UsesCenterPoint(node.Operation) ? "oPoint · Point3D" : "oPlacement · Placement3D", placement, editorTarget, opensPlacement: true));
            if (editorTarget.HasValue && arguments.Count > 0)
                rows.Add(new ConstructionRow(null, "Назначение параметров", null, null, arguments, editorTarget));
            else
                rows.AddRange(arguments);
            return rows;
        }

        private static IEnumerable<ConstructionRow> CreateArguments(ConstructionModel model, ConstructionNode node,
            IEnumerable<ConstructionArgument> arguments, Guid? editorTarget, bool opensPlacement, string portName = null)
        {
            foreach (var group in arguments.GroupBy(argument => argument.Name))
            {
                var inputs = group.Where(argument => argument.InputId.HasValue || argument.ParameterPath != null).Select(argument =>
                {
                    var target = argument.InputId.HasValue ? model.GetNode(argument.InputId.Value) : node;
                    string name = argument.InputId.HasValue ? target.Name : argument.ParameterPath;
                    string icon = argument.ParameterPath == null ? null : "ParameterUse";
                    return new ConstructionRow(portName == null ? target : null, name, icon, argument.ParameterPath,
                        editorTargetId: editorTarget, opensPlacement: opensPlacement, portName: portName);
                }).ToArray();
                yield return new ConstructionRow(null, group.Key, null, null, inputs, editorTarget, opensPlacement, portName);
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
