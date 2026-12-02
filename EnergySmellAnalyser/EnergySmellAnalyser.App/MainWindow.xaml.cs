using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Data;
using System.Windows.Interop;

namespace EnergySmellAnalyser.App
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
            SourceInitialized += (_, _) => UseDarkTitleBar();
        }

        // Ask Windows 10 (20H1+) / 11 for a dark title bar to match the theme. Harmless if unsupported.
        private void UseDarkTitleBar()
        {
            const int DwmwaUseImmersiveDarkMode = 20;
            var handle = new WindowInteropHelper(this).Handle;
            int enabled = 1;
            try
            {
                DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref enabled, sizeof(int));
            }
            catch (Exception)
            {
                // Older Windows: keep the default title bar.
            }
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    }

    /// <summary>true → Collapsed, false → Visible.</summary>
    public sealed class InverseBoolToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is true ? Visibility.Collapsed : Visibility.Visible;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
