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
        private readonly StyleEntry _original;
        private readonly HashSet<string> _usedNames;
        private readonly Action<XElement> _save;
        private readonly ObservableCollection<EnumOption> _options = new ObservableCollection<EnumOption>();

        private string TypeId => (TypeInput.SelectedItem as ComboBoxItem)?.Tag as string;
        private bool ChoiceDefault => TypeId == "CoreEnum" || TypeId == "UserEnum" || TypeId == "Boolean";
        private string DefaultValue => ChoiceDefault ? (DefaultChoice.SelectedItem as EnumOption)?.Key?.Trim() : DefaultInput.Text;

        internal ParameterEntryWindow(bool group, StyleEntry original, HashSet<string> usedNames, Action<XElement> save)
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
            if (TypeId == "UserEnum")
                DefaultChoice.SelectedItem = _options.FirstOrDefault(option => option.Key == DefaultInput.Text)
                    ?? _options.FirstOrDefault();
            else if (json?.Element("default") != null)
                DefaultChoice.SelectedValue = DefaultInput.Text;
            IdInput.Text = (string)json?.Element("entityTypeId") ?? "";
            MinInput.Text = (string)json?.Element("min") ?? "";
            MaxInput.Text = (string)json?.Element("max") ?? "";

            foreach (var input in new[] { NameInput, DisplayNameInput, IdInput, DefaultInput, MinInput, MaxInput })
                input.TextChanged += (sender, args) => ValidateInputs();
            TypeInput.SelectionChanged += (sender, args) => { ConfigureFields(); ValidateInputs(); };
            CoreInput.SelectionChanged += (sender, args) => { ConfigureChoices(); ValidateInputs(); };
            DefaultChoice.SelectionChanged += (sender, args) => ValidateInputs();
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
            {
                DefaultChoice.ItemsSource = _options;
                SelectFirstOptionIfNeeded();
            }
            else if (TypeId == "Boolean")
            {
                DefaultChoice.ItemsSource = new[] { new EnumOption("true", "Да"), new EnumOption("false", "Нет") };
                DefaultChoice.SelectedValue = "false";
            }
            else if (TypeId == "CoreEnum" && CoreInput.SelectedItem is string core)
                DefaultChoice.ItemsSource = ParameterValues.CoreEnums[core].Select(id => new EnumOption(id, id)).ToList();
            else
                DefaultChoice.ItemsSource = null;
        }

        private void AddOption(object sender, RoutedEventArgs args)
        {
            EnumItems.CommitEdit(DataGridEditingUnit.Row, true);
            var option = new EnumOption("", "");
            AddOption(option);
            EnumItems.SelectedItem = option;
            var column = EnumItems.Columns[0];
            EnumItems.ScrollIntoView(option, column);
            EnumItems.UpdateLayout();
            EnumItems.CurrentCell = new DataGridCellInfo(option, column);
            EnumItems.BeginEdit();
            SelectFirstOptionIfNeeded();
            ValidateInputs();
        }

        private void AddOption(EnumOption option)
        {
            option.PropertyChanged += OptionChanged;
            _options.Add(option);
        }

        private void RemoveOption(object sender, RoutedEventArgs args)
        {
            if (!(EnumItems.SelectedItem is EnumOption option))
                return;
            EnumItems.CommitEdit(DataGridEditingUnit.Row, true);
            option.PropertyChanged -= OptionChanged;
            _options.Remove(option);
            SelectFirstOptionIfNeeded();
            ValidateInputs();
        }

        private void SelectFirstOptionIfNeeded()
        {
            if (DefaultChoice.SelectedItem == null && _options.Count != 0)
                DefaultChoice.SelectedItem = _options[0];
        }

        private void OptionChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(EnumOption.Key) || args.PropertyName == nameof(EnumOption.Text))
                ValidateInputs();
        }

        private void ValidateInputs()
        {
            string name = NameInput.Text;
            bool invalidName = name.Length != 0 && !StyleEntryCatalog.IsValidName(name);
            bool duplicate = _usedNames.Contains(name);
            MarkInvalid(NameOutline, invalidName || duplicate);
            string error = null;
            if (invalidName)
                error = "Начните имя с латинской буквы. Затем можно использовать латинские буквы, цифры и подчёркивание.";
            else if (duplicate)
                error = "Такое имя уже используется в этом шаблоне.";
            else if (name.Length == 0 || string.IsNullOrWhiteSpace(DisplayNameInput.Text))
                error = "";
            if (!_group)
            {
                // Mark invalid item keys even while another required field is still empty.
                string fieldError = ParameterError();
                if (error == null || (error.Length == 0 && !string.IsNullOrEmpty(fieldError)))
                    error = fieldError;
            }
            ErrorText.Text = error ?? "";
            SaveButton.IsEnabled = error == null;
        }

        private string ParameterError()
        {
            string type = TypeId;
            MarkInvalid(IdOutline, false);
            MarkInvalid(DefaultOutline, false);
            MarkInvalid(MinOutline, false);
            MarkInvalid(MaxOutline, false);
            if (type == null)
                return "";
            if (type == "Id")
            {
                if (Guid.TryParse(IdInput.Text, out _))
                    return null;
                if (string.IsNullOrWhiteSpace(IdInput.Text))
                    return "";
                MarkInvalid(IdOutline, true);
                return "Введите идентификатор типа Renga в формате GUID.";
            }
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
                bool invalidKey = false;
                foreach (var option in _options)
                {
                    bool invalidIdentifier = !string.IsNullOrEmpty(option.Key) && !StyleEntryCatalog.IsValidIdentifier(option.Key);
                    invalidKey |= invalidIdentifier;
                    option.IsKeyInvalid = invalidIdentifier || duplicates.Contains(option.Key?.Trim());
                }
                if (invalidKey)
                    return "Начните имя варианта с латинской буквы. Затем можно использовать латинские буквы, цифры и подчёркивание.";
                if (duplicates.Count != 0)
                    return "Имена вариантов перечисления должны быть уникальными.";
                if (_options.Count == 0 || _options.Any(o => string.IsNullOrWhiteSpace(o.Key) || string.IsNullOrWhiteSpace(o.Text)))
                    return "";
            }
            string defaultValue = DefaultValue;
            bool missingDefault = string.IsNullOrWhiteSpace(defaultValue);
            if (!ParameterValues.IsNumeric(type))
                return missingDefault ? "" : null;

            string min = ParameterValues.Number(type, MinInput.Text);
            string max = ParameterValues.Number(type, MaxInput.Text);
            string value = ParameterValues.Number(type, defaultValue);
            bool invalidMin = min == null && !string.IsNullOrWhiteSpace(MinInput.Text);
            bool invalidMax = max == null && !string.IsNullOrWhiteSpace(MaxInput.Text);
            bool invalidDefault = value == null && !missingDefault;
            bool reversedRange = ParameterValues.Greater(type, min, max);
            bool outsideRange = !reversedRange &&
                (ParameterValues.Greater(type, min, value) || ParameterValues.Greater(type, value, max));
            MarkInvalid(MinOutline, invalidMin || reversedRange);
            MarkInvalid(MaxOutline, invalidMax || reversedRange);
            MarkInvalid(DefaultOutline, invalidDefault || outsideRange);
            if (invalidMin || invalidMax || invalidDefault)
                return type == "Integer" ? "Введите целое число." : "Введите число.";
            if (reversedRange)
                return "Минимальное значение превышает максимальное.";
            if (outsideRange)
                return "Значение по умолчанию выходит за заданные границы.";
            return missingDefault ? "" : null;
        }

        private static void MarkInvalid(Border outline, bool invalid)
        {
            outline.BorderBrush = invalid ? Brushes.Firebrick : Brushes.Transparent;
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
            string value = type == "Id" ? null : DefaultValue;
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
