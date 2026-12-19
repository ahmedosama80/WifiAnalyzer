using System.Windows;

namespace WifiAnalyzer.Desktop.Views
{
    /// <summary>View only: all state lives in the view model.</summary>
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
        }

        private void OnResetZoom(object sender, RoutedEventArgs e)
        {
            // Zoom is purely visual state, so it is handled here.
            Chart24.ResetView();
            Chart5.ResetView();
        }
    }
}
