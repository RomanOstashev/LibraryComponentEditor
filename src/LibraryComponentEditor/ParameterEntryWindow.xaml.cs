using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml.Linq;
using static LibraryComponentEditor.StyleTemplateFiles;

namespace LibraryComponentEditor
{
    public partial class ParameterEntryWindow : Window
    {
        private readonly bool _group;
        private readonly ParameterEntry _original;
        private readonly HashSet<string> _usedNames;
        private readonly Action<XElement> _save;
        private readonly ObservableCollection<EnumOption> _options = new ObservableCollection<EnumOption>();

        private string TypeId => (TypeInput.SelectedItem as ComboBoxItem)?.Tag as string;
        private bool HasDefault => TypeId != "Id" && UseDefault.IsChecked == true;
        private bool ChoiceDefault => TypeId == "CoreEnum" || TypeId == "UserEnum" || TypeId == "Boolean";
        private string DefaultValue => ChoiceDefault ? (DefaultChoice.SelectedItem as EnumOption)?.Key?.Trim() : DefaultInput.Text;

        internal ParameterEntryWindow(bool group, ParameterEntry original, HashSet<string> usedNames, Action<XElement> save)
        {
            _group = group;
            _original = original;
            _usedNames = usedNames;
            _save = save;
            InitializeComponent();
            MaxHeight = SystemParameters.WorkArea.Height;
            Title = group ? "Группа параметров" : "Параметр";
            ParameterFields.Visibility = Visible(!group);
            var json = original?.Json;
            NameInput.Text = original?.Name ?? "";
            DisplayNameInput.Text = original?.Text ?? "";

            CoreInput.ItemsSource = ParameterValues.CoreEnums.Keys;
            EnumItems.ItemsSource = _options;
            foreach (var item in json?.Element("items")?.Elements("item") ?? Enumerable.Empty<XElement>())
                AddOption(new EnumOption((string)item.Element("key"), (string)item.Element("text"), item));
            TypeInput.SelectedValue = (string)json?.Element("type");
            CoreInput.SelectedItem = (string)(json?.Element("coreEnumType") ?? json?.Element("CoreEnumType"));
            ConfigureFields();
            DefaultInput.Text = (string)json?.Element("default") ?? "";
            DefaultChoice.SelectedValue = DefaultInput.Text;
            UseDefault.IsChecked = original == null || json.Element("default") != null;
            IdInput.Text = (string)json?.Element("entityTypeId") ?? "";
            MinInput.Text = (string)json?.Element("min") ?? "";
            MaxInput.Text = (string)json?.Element("max") ?? "";

            foreach (var input in new[] { NameInput, DisplayNameInput, IdInput, DefaultInput, MinInput, MaxInput })
                input.TextChanged += (sender, args) => ValidateInputs();
            TypeInput.SelectionChanged += (sender, args) => { ConfigureFields(); ValidateInputs(); };
            CoreInput.SelectionChanged += (sender, args) => { ConfigureChoices(); ValidateInputs(); };
            DefaultChoice.SelectionChanged += (sender, args) => ValidateInputs();
            UseDefault.Checked += (sender, args) => ValidateInputs();
            UseDefault.Unchecked += (sender, args) => ValidateInputs();
            ValidateInputs();
        }

        private static Visibility Visible(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

        private void ConfigureFields()
        {
            string type = TypeId;
            CoreRow.Visibility = Visible(type == "CoreEnum");
            ItemsRow.Visibility = Visible(type == "UserEnum");
            IdRow.Visibility = Visible(type == "Id");
            DefaultRow.Visibility = Visible(type != null && type != "Id");
            RangeRows.Visibility = Visible(ParameterValues.IsNumeric(type));
            MinUnit.Text = type == "Length" ? "мм" : type == "Angle" ? "°" : "";
            DefaultChoice.Visibility = Visible(ChoiceDefault);
            DefaultInput.Visibility = Visible(!ChoiceDefault);
            ConfigureChoices();
        }

        private void ConfigureChoices()
        {
            if (TypeId == "UserEnum")
                DefaultChoice.ItemsSource = _options;
            else if (TypeId == "Boolean")
                DefaultChoice.ItemsSource = new[] { new EnumOption("true", "Да"), new EnumOption("false", "Нет") };
            else if (TypeId == "CoreEnum" && CoreInput.SelectedItem is string core)
                DefaultChoice.ItemsSource = ParameterValues.CoreEnums[core].Select(id => new EnumOption(id, id)).ToList();
            else
                DefaultChoice.ItemsSource = null;
        }

        private void AddOption(object sender, RoutedEventArgs args)
        {
            AddOption(new EnumOption("", ""));
            ValidateInputs();
        }

        private void AddOption(EnumOption option)
        {
            option.PropertyChanged += OptionChanged;
            _options.Add(option);
        }

        private void RemoveOption(object sender, RoutedEventArgs args)
        {
            var option = (EnumOption)((Button)sender).DataContext;
            option.PropertyChanged -= OptionChanged;
            _options.Remove(option);
            ValidateInputs();
        }

        private void OptionChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(EnumOption.Key) || args.PropertyName == nameof(EnumOption.Text))
                ValidateInputs();
        }

        private void ValidateInputs()
        {
            string name = NameInput.Text;
            bool invalidName = name.Length != 0 && !ParameterCatalog.IsValidName(name);
            bool duplicate = _usedNames.Contains(name);
            NameOutline.BorderBrush = invalidName || duplicate ? Brushes.Firebrick : Brushes.Transparent;
            string error = null;
            if (invalidName)
                error = "Начните имя с латинской буквы. Затем можно использовать латинские буквы, цифры и подчёркивание.";
            else if (duplicate)
                error = "Такое имя уже используется в этом шаблоне.";
            else if (name.Length == 0 || string.IsNullOrWhiteSpace(DisplayNameInput.Text))
                error = "";
            if (!_group)
            {
                // Mark duplicate item keys even while another required field is still empty.
                string fieldError = ParameterError();
                error = error ?? fieldError;
            }
            ErrorText.Text = error ?? "";
            SaveButton.IsEnabled = error == null;
        }

        private string ParameterError()
        {
            string type = TypeId;
            if (type == null)
                return "";
            if (type == "Id")
                return Guid.TryParse(IdInput.Text, out _) ? null
                    : string.IsNullOrWhiteSpace(IdInput.Text) ? "" : "Введите идентификатор типа Renga в формате GUID.";
            if (type == "CoreEnum" && CoreInput.SelectedItem == null)
                return "";
            if (type == "UserEnum")
            {
                var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var duplicates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var option in _options)
                {
                    string key = option.Key?.Trim();
                    if (!string.IsNullOrEmpty(key) && !keys.Add(key))
                        duplicates.Add(key);
                }
                foreach (var option in _options)
                    option.DuplicateKey = duplicates.Contains(option.Key?.Trim());
                if (duplicates.Count != 0)
                    return "Имена вариантов перечисления должны быть уникальными.";
                if (_options.Count == 0 || _options.Any(o => string.IsNullOrWhiteSpace(o.Key) || string.IsNullOrWhiteSpace(o.Text)))
                    return "";
            }
            if (HasDefault && string.IsNullOrWhiteSpace(DefaultValue))
                return "";
            if (!ParameterValues.IsNumeric(type))
                return null;

            string min = ParameterValues.Number(type, MinInput.Text);
            string max = ParameterValues.Number(type, MaxInput.Text);
            string value = HasDefault ? ParameterValues.Number(type, DefaultValue) : null;
            if ((HasDefault && value == null) || (min == null && !string.IsNullOrWhiteSpace(MinInput.Text))
                || (max == null && !string.IsNullOrWhiteSpace(MaxInput.Text)))
                return type == "Integer" ? "Введите целое число." : "Введите число.";
            if (ParameterValues.Greater(type, min, max))
                return "Минимальное значение превышает максимальное.";
            if (ParameterValues.Greater(type, min, value) || ParameterValues.Greater(type, value, max))
                return "Значение по умолчанию выходит за заданные границы.";
            return null;
        }

        private XElement CreateEntry()
        {
            var item = _original == null ? new XElement("item", new XAttribute("type", "object")) : new XElement(_original.Json);
            SetField(item, "name", NameInput.Text);
            SetField(item, "text", DisplayNameInput.Text.Trim());
            if (_group)
            {
                if (item.Element("params") == null)
                    item.Add(new XElement("params", new XAttribute("type", "array")));
                return item;
            }

            string type = TypeId;
            bool numeric = ParameterValues.IsNumeric(type);
            string value = HasDefault ? DefaultValue : null;
            SetField(item, "type", type);
            SetField(item, "default", numeric && value != null ? ParameterValues.Number(type, value) : value,
                numeric ? "number" : type == "Boolean" ? "boolean" : "string");
            SetField(item, "min", numeric ? ParameterValues.Number(type, MinInput.Text) : null, "number");
            SetField(item, "max", numeric ? ParameterValues.Number(type, MaxInput.Text) : null, "number");
            SetField(item, "entityTypeId", type == "Id" ? Guid.Parse(IdInput.Text).ToString("D") : null);
            SetField(item, "CoreEnumType", null);
            SetField(item, "coreEnumType", type == "CoreEnum" ? (string)CoreInput.SelectedItem : null);
            item.Element("items")?.Remove();
            if (type == "UserEnum")
                item.Add(new XElement("items", new XAttribute("type", "array"), _options.Select(option => option.ToJson())));
            return item;
        }

        private void Save(object sender, RoutedEventArgs args)
        {
            ValidateInputs();
            if (!SaveButton.IsEnabled)
                return;
            try
            {
                _save(CreateEntry());
                DialogResult = true;
            }
            catch (Exception error) when (ParametersView.IsFileError(error))
            {
                ErrorText.Text = "Не удалось сохранить. " + error.Message;
            }
        }
    }
}
