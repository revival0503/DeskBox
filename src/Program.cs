using System;
using System.Threading;
using System.Windows;

namespace DeskBox
{
    public class DeskBoxApp : Application
    {
        private FenceManager _manager;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            ShutdownMode = ShutdownMode.OnExplicitShutdown;

            _manager = new FenceManager();
            _manager.Start();
        }

        protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
        {
            if (_manager != null)
            {
                _manager.PrepareForSessionEnding();
            }
            base.OnSessionEnding(e);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            if (_manager != null)
            {
                _manager.Dispose();
            }
            base.OnExit(e);
        }
    }

    internal static class Program
    {
        private const string MutexName = "Local\\DeskBox_Win10_DesktopFences_SingleInstance";

        [STAThread]
        public static void Main(string[] args)
        {
            bool createdNew;
            using (Mutex mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show(
                        Loc.T("DeskBox 已在后台运行，请点击任务栏右下角托盘图标打开菜单。",
                              "DeskBox is already running in the background. Right-click its tray icon to open the menu."),
                        "DeskBox",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    return;
                }

                DeskBoxApp app = new DeskBoxApp();
                app.Run();
            }
        }
    }
}
