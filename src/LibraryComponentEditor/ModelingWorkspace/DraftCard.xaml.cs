using System;
using System.Windows;
using System.Windows.Controls;

namespace LibraryComponentEditor.ModelingWorkspace
{
    public partial class DraftCard : UserControl
    {
        private bool _changingDraft;
        internal ConstructionDraft Draft { get; private set; }
        internal event Action DraftChanged;

        public DraftCard()
        {
            InitializeComponent();
        }

        internal void ShowDraft(ConstructionDraft draft)
        {
            _changingDraft = true;
            Draft = draft;
            DataContext = draft;
            Visibility = draft == null ? Visibility.Collapsed : Visibility.Visible;
            _changingDraft = false;
            DraftChanged?.Invoke();
        }

        internal void ShowError(string error)
        {
            DraftError.Text = error;
            DraftError.Visibility = string.IsNullOrEmpty(error) ? Visibility.Collapsed : Visibility.Visible;
        }

        private void FieldChanged(object sender, TextChangedEventArgs args)
        {
            if (!_changingDraft && Draft != null && ((TextBox)sender).DataContext is DraftField field)
            {
                // TextChanged may be raised before WPF updates the binding source.
                field.Text = ((TextBox)sender).Text;
                DraftChanged?.Invoke();
            }
        }
    }
}
