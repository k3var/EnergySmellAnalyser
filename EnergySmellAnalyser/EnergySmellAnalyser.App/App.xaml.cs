using System.Windows;
using System.Windows.Threading;

namespace EnergySmellAnalyser.App
{
    public partial class App : Application
    {
        public App()
        {
            // Show unexpected UI errors instead of letting the window vanish.
            DispatcherUnhandledException += OnDispatcherUnhandledException;
        }

        private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            MessageBox.Show(
                "Something went wrong:\n\n" + e.Exception.Message,
                "Energy Smell Analyser",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            e.Handled = true;
        }
    }
}
