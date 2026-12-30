using System.Windows;

namespace PortalDeck
{
    public partial class App : System.Windows.Application
    {
        private TrayManager? _trayManager;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            DispatcherUnhandledException += (_, args) =>
            {
                System.Windows.MessageBox.Show($"Ошибка: {args.Exception.Message}",
                    "PortalDeck", MessageBoxButton.OK, MessageBoxImage.Warning);
                args.Handled = true;
            };

            _trayManager = new TrayManager();
        }
    }
}
