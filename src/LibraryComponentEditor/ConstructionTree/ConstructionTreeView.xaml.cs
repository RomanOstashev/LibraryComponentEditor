using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace LibraryComponentEditor.ConstructionTree
{
    public partial class ConstructionTreeView : TreeView
    {
        public ConstructionTreeView()
        {
            InitializeComponent();
        }

        internal void ShowModel(ConstructionModel model)
        {
            if (model == null)
                throw new ArgumentNullException(nameof(model));

            TemplateRoot.ItemsSource = model.EvaluationOrder.Select(node => CreateRow(model, node)).ToArray();
            TemplateRoot.Visibility = Visibility.Visible;
            TemplateRoot.IsExpanded = true;
        }

        private static ConstructionRow CreateRow(ConstructionModel model, ConstructionNode node)
        {
            // Input rows link to existing nodes. Expanding one operation never duplicates an entire subgraph.
            var inputs = node.Inputs.Select(input =>
                new ConstructionRow(model.GetNode(input.NodeId), input.ConsumesSolid ? "Операнд" : "Вход",
                    Array.Empty<ConstructionRow>())).ToArray();

            var role = model.GetRole(node.Id);
            string label;
            switch (role)
            {
                case ConstructionRole.Auxiliary: label = "Вспомогательное"; break;
                case ConstructionRole.Operand: label = "Операнд"; break;
                case ConstructionRole.Unpublished: label = "Вне геометрии"; break;
                default: label = "Результат"; break;
            }

            return new ConstructionRow(node, label, inputs);
        }

        private sealed class ConstructionRow
        {
            internal ConstructionRow(ConstructionNode node, string role, IReadOnlyList<ConstructionRow> inputs)
            {
                Node = node;
                Caption = node.Name == "Фрагмент Lua" ? node.Name : $"{node.Name} · {role}";
                Inputs = inputs;
            }

            public ConstructionNode Node { get; }
            public string Caption { get; }
            public IReadOnlyList<ConstructionRow> Inputs { get; }
        }
    }
}
