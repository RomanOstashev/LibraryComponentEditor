using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Xml.Linq;

namespace LibraryComponentEditor
{
    public partial class PortWindow : Window
    {
        private const string DefaultDirection = "InletAndOutlet";
        private readonly StyleEntry _original;
        private readonly HashSet<string> _usedNames;
        private readonly Action<XElement> _save;
        private readonly ObservableCollection<PortCategoryRow> _categories = new ObservableCollection<PortCategoryRow>();

        public ICollectionView CategoryOptions { get; }

        private string Direction => (FlowInput.SelectedItem as ComboBoxItem)?.Tag as string;
        private string Role => (RoleInput.SelectedItem as ComboBoxItem)?.Tag as string;

        internal PortWindow(StyleEntry original, HashSet<string> usedNames, Action<XElement> save)
        {
            _original = original;
            _usedNames = usedNames;
            _save = save;
            var options = PortCategory.All.ToList();
            var savedCategories = original?.Json.Element("systemCategories")?.Elements("item")
                .Select(item => item.Value).ToList() ?? new List<string>();
            foreach (string id in savedCategories.Distinct())
            {
                if (!options.Any(category => category.Id == id))
                    options.Add(new PortCategory(id, id, "Категории из шаблона"));
            }
            CategoryOptions = new ListCollectionView(options);
            CategoryOptions.GroupDescriptions.Add(new PropertyGroupDescription(nameof(PortCategory.Family)));

            InitializeComponent();
            MaxHeight = SystemParameters.WorkArea.Height;
            NameInput.Text = original?.Name ?? "";
            DisplayNameInput.Text = original?.Text ?? "";
            string direction = (string)original?.Json.Element("flowDirection") ?? DefaultDirection;
            if (!FlowInput.Items.OfType<ComboBoxItem>().Any(item => Equals(item.Tag, direction)))
                FlowInput.Items.Add(new ComboBoxItem { Tag = direction, Content = direction });
            FlowInput.SelectedValue = direction;
            string role = (string)original?.Json.Element("portRole");
            SetRole.IsChecked = !string.IsNullOrEmpty(role);
            RoleInput.SelectedValue = role;

            foreach (string id in savedCategories)
                AddCategory(options.First(category => category.Id == id));
            CategoryRows.ItemsSource = _categories;
            NameInput.TextChanged += (sender, args) => ValidateInputs();
            DisplayNameInput.TextChanged += (sender, args) => ValidateInputs();
            FlowInput.SelectionChanged += (sender, args) => ValidateInputs();
            SetRole.Checked += (sender, args) => ValidateInputs();
            SetRole.Unchecked += (sender, args) => ValidateInputs();
            RoleInput.SelectionChanged += (sender, args) => ValidateInputs();
            ValidateInputs();
        }

        private void AddCategory(object sender, RoutedEventArgs args)
        {
            var row = AddCategory((PortCategory)null);
            CategoryRows.SelectedItem = row;
            CategoryRows.ScrollIntoView(row);
            ValidateInputs();
        }

        private PortCategoryRow AddCategory(PortCategory category)
        {
            var row = new PortCategoryRow { Category = category };
            row.PropertyChanged += CategoryChanged;
            _categories.Add(row);
            return row;
        }

        private void RemoveCategory(object sender, RoutedEventArgs args)
        {
            if (!(CategoryRows.SelectedItem is PortCategoryRow row))
                return;
            row.PropertyChanged -= CategoryChanged;
            _categories.Remove(row);
            ValidateInputs();
        }

        private void SelectCategoryRow(object sender, RoutedEventArgs args)
        {
            CategoryRows.SelectedItem = ((ComboBox)sender).DataContext;
        }

        private void CategoryChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(PortCategoryRow.Category))
                ValidateInputs();
        }

        private void ValidateInputs()
        {
            string name = NameInput.Text;
            bool invalidName = name.Length != 0 && !StyleEntryCatalog.IsValidName(name);
            bool duplicateName = _usedNames.Contains(name);
            NameOutline.BorderBrush = invalidName || duplicateName ? Brushes.Firebrick : Brushes.Transparent;
            var duplicates = new HashSet<PortCategory>(_categories.Select(row => row.Category)
                .Where(category => category != null).GroupBy(category => category)
                .Where(group => group.Count() > 1).Select(group => group.Key));
            foreach (var row in _categories)
                row.Duplicate = duplicates.Contains(row.Category);

            if (invalidName)
                ErrorText.Text = "Начните имя с латинской буквы. Затем можно использовать латинские буквы, цифры и подчёркивание.";
            else if (duplicateName)
                ErrorText.Text = "Порт с таким именем уже используется в этом шаблоне.";
            else if (duplicates.Count != 0)
                ErrorText.Text = "Каждую категорию системы можно добавить только один раз.";
            else
                ErrorText.Text = "";

            SaveButton.IsEnabled = ErrorText.Text.Length == 0 && name.Length != 0 &&
                !string.IsNullOrWhiteSpace(DisplayNameInput.Text) && Direction != null &&
                (SetRole.IsChecked != true || Role != null) &&
                _categories.Count != 0 && _categories.All(row => row.Category != null);
        }

        private void Save(object sender, RoutedEventArgs args)
        {
            ValidateInputs();
            if (!SaveButton.IsEnabled)
                return;
            var port = _original == null ? new XElement("item", new XAttribute("type", "object")) : new XElement(_original.Json);
            StyleTemplateFiles.SetField(port, "name", NameInput.Text);
            StyleTemplateFiles.SetField(port, "text", DisplayNameInput.Text.Trim());
            StyleTemplateFiles.SetField(port, "flowDirection", Direction);
            StyleTemplateFiles.SetField(port, "portRole", SetRole.IsChecked == true ? Role : null);
            port.Element("systemCategories")?.Remove();
            port.Add(new XElement("systemCategories", new XAttribute("type", "array"), _categories.Select(row =>
                new XElement("item", new XAttribute("type", "string"), row.Category.Id))));
            try
            {
                _save(port);
                DialogResult = true;
            }
            catch (Exception error) when (ParametersView.IsFileError(error))
            {
                ErrorText.Text = "Не удалось сохранить. " + error.Message;
            }
        }
    }
}
