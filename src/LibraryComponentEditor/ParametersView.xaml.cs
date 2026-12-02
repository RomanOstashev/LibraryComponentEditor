using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace LibraryComponentEditor
{
    public partial class ParametersView : UserControl
    {
        public const double ActionButtonWidth = 30;
        public const double MinimumColumnWidth = 4 * ActionButtonWidth;
        public static readonly Thickness PanePadding = new Thickness(8);
        public static readonly GridLength SplitterWidth = new GridLength(9);
        public static readonly double MinimumPaneWidth =
            2 * MinimumColumnWidth + SplitterWidth.Value + PanePadding.Left + PanePadding.Right;

        public ParametersView()
        {
            InitializeComponent();
            GroupList.ItemsSource = CreateSortedNames();
            ParameterList.ItemsSource = CreateSortedNames();
        }

        private static ListCollectionView CreateSortedNames()
        {
            var view = new ListCollectionView(new ObservableCollection<string>())
            {
                Culture = CultureInfo.GetCultureInfo("ru-RU")
            };
            view.SortDescriptions.Add(new SortDescription(string.Empty, ListSortDirection.Ascending));
            return view;
        }
    }
}
