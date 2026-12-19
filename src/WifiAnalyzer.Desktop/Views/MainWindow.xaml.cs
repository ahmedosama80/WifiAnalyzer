using System.ComponentModel;
using System.Windows;
using WifiAnalyzer.Desktop.ViewModels;

namespace WifiAnalyzer.Desktop.Views
{
    /// <summary>View only: all state lives in the view model.</summary>
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
            DataContextChanged += (_, e) =>
            {
                if (e.NewValue is MainViewModel vm)
                {
                    vm.PropertyChanged += OnViewModelChanged;
                    UpdateCharts(vm);
                }
            };
        }

        private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(MainViewModel.Show24Chart) or nameof(MainViewModel.Show5Chart) &&
                sender is MainViewModel vm)
                UpdateCharts(vm);
        }

        /// <summary>Shows or hides each band's graph and gives the freed space to the other one.</summary>
        private void UpdateCharts(MainViewModel vm)
        {
            SetRow(Row24, Chart24, vm.Show24Chart);
            SetRow(Row5, Chart5, vm.Show5Chart);
            ChartSplitter.Visibility = vm.Show24Chart && vm.Show5Chart ? Visibility.Visible : Visibility.Collapsed;
            RowSplit.Height = vm.Show24Chart && vm.Show5Chart ? GridLength.Auto : new GridLength(0);
        }

        private static void SetRow(System.Windows.Controls.RowDefinition row, UIElement chart, bool visible)
        {
            chart.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            row.MinHeight = visible ? 130 : 0;
            row.Height = visible ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        }

        private void OnResetZoom(object sender, RoutedEventArgs e)
        {
            // Zoom is purely visual state, so it is handled here.
            Chart24.ResetView();
            Chart5.ResetView();
        }
    }
}
