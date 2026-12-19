using System.Windows;
using System.Windows.Input;

namespace WifiAnalyzer.Desktop.Views
{
    /// <summary>Small always-on-top signal meter for the connected network.</summary>
    public partial class MiniMeterWindow : Window
    {
        public MiniMeterWindow()
        {
            InitializeComponent();
        }

        private void OnDrag(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        }

        private void OnClose(object sender, RoutedEventArgs e) => Close();
    }
}
