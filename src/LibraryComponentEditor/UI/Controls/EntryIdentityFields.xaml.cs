using System;
using System.Collections.Generic;
using System.Windows.Controls;
using LibraryComponentEditor.ParametersJson;

namespace LibraryComponentEditor
{
    // One identity editor for groups, parameters and ports. Their identifier
    // policies and duplicate messages remain with the corresponding dialog.
    public partial class EntryIdentityFields : StackPanel
    {
        public TextBox NameEditor => NameInput;
        internal string EntryName => NameInput.Text;
        internal string DisplayName => DisplayNameInput.Text;
        internal bool IsComplete => EntryName.Length != 0 && !string.IsNullOrWhiteSpace(DisplayName);
        internal event Action Changed;

        public EntryIdentityFields()
        {
            InitializeComponent();
            NameInput.TextChanged += (sender, args) => Changed?.Invoke();
            DisplayNameInput.TextChanged += (sender, args) => Changed?.Invoke();
        }

        internal void LoadEntry(StyleEntry original)
        {
            NameInput.Text = original?.Name ?? "";
            DisplayNameInput.Text = original?.Text ?? "";
        }

        internal string ValidateName(Func<string, bool> isValid, HashSet<string> usedNames, string duplicateMessage)
        {
            bool invalid = EntryName.Length != 0 && !isValid(EntryName);
            bool duplicate = usedNames.Contains(EntryName);
            FormFieldFeedback.MarkInvalid(NameOutline, invalid || duplicate);
            if (invalid)
                return StyleEntryNames.InvalidNameMessage;
            return duplicate ? duplicateMessage : null;
        }
    }
}
