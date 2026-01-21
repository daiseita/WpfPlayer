using System.Configuration;
using System.Data;
using System.Windows;

namespace WpfPlayer
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        private void Application_Startup(object sender, StartupEventArgs e)
        {
            // 在應用程式啟動時，初始化 C++ 核心的 VideoManager
            if (!ManagedPlayer.InitializeManager())
            {
                MessageBox.Show("Failed to initialize native video manager.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                // 初始化失敗，直接關閉程式
                Application.Current.Shutdown();
            }
        }

        private void Application_Exit(object sender, ExitEventArgs e)
        {
            // 在應用程式退出時，清理 VideoManager 佔用的全域資源
            ManagedPlayer.CleanupManager();
        }
    }

}
