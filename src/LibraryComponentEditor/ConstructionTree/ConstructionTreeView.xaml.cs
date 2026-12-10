using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace LibraryComponentEditor.ConstructionTree
{
    public partial class ConstructionTreeView : TreeView
    {
        internal ConstructionNode SelectedNode => (SelectedItem as ConstructionRow)?.Node;
        internal string SelectedCaption => (SelectedItem as ConstructionRow)?.Caption;
        internal Guid? SelectedNodeId => SelectedNode?.Id;
        internal bool IsTemplateSelected => ReferenceEquals(SelectedItem, TemplateRoot);
        internal event Action<Guid> EditRequested;

        public ConstructionTreeView()
        {
            InitializeComponent();
            PreviewMouseDoubleClick += OpenConstruction;
        }

        internal void ShowModel(ConstructionModel model)
        {
            if (model == null)
                throw new ArgumentNullException(nameof(model));

            Guid? selection = SelectedNodeId;
            bool templateSelected = IsTemplateSelected;
            TemplateRoot.ItemsSource = model.EvaluationOrder.Select(node => CreateRow(model, node)).ToArray();
            TemplateRoot.Visibility = Visibility.Visible;
            TemplateRoot.IsExpanded = true;
            RestoreSelection(selection, templateSelected);
        }

        internal void RestoreSelection(Guid? id, bool templateSelected = false)
        {
            if (id.HasValue)
            {
                if (SelectedNodeId == id)
                    return;
                int index = 0;
                foreach (ConstructionRow row in TemplateRoot.Items)
                {
                    if (row.Node.Id == id)
                    {
                        UpdateLayout();
                        if (TemplateRoot.ItemContainerGenerator.ContainerFromIndex(index) is TreeViewItem item)
                            item.IsSelected = true;
                        return;
                    }
                    index++;
                }
            }
            else if (templateSelected && TemplateRoot.Visibility == Visibility.Visible)
            {
                TemplateRoot.IsSelected = true;
            }
        }

        private void OpenConstruction(object sender, MouseButtonEventArgs args)
        {
            if (args.ChangedButton == MouseButton.Left && args.OriginalSource is DependencyObject origin
                && ItemsControl.ContainerFromElement(null, origin) is TreeViewItem item
                && item.DataContext is ConstructionRow row)
                EditRequested?.Invoke(row.Node.Id);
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
                Caption = node.Operation == "CreateBlock" ? "Параллелепипед"
                    : node.Name == "Фрагмент Lua" ? node.Name : $"{node.Name} · {role}";
                Inputs = inputs;
            }

            public ConstructionNode Node { get; }
            public string Caption { get; }
            public IReadOnlyList<ConstructionRow> Inputs { get; }
        }
    }
}
