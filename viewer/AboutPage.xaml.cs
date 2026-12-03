using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.ApplicationModel.DataTransfer;

namespace KeepAwake.Viewer
{
    public sealed partial class AboutPage : Page
    {
        private const string RegistryPath = @"HKEY_CURRENT_USER\Software\ScreenStay";

        public AboutPage()
        {
            this.InitializeComponent();
            this.Loaded += (s, e) => LoadInfo();
        }

        private void LoadInfo()
        {
            string pngPath = Path.Combine(AppContext.BaseDirectory, "app-icon.png");
            if (File.Exists(pngPath))
            {
                try
                {
                    AppIconImage.Source = new BitmapImage(new Uri(pngPath));
                    FallbackAppIcon.Visibility = Visibility.Collapsed;
                }
                catch
                {
                    FallbackAppIcon.Visibility = Visibility.Visible;
                }
            }
            else
            {
                FallbackAppIcon.Visibility = Visibility.Visible;
            }

            Version viewerVersion = typeof(App).GetTypeInfo().Assembly.GetName().Version;
            string viewerShort = viewerVersion == null
                ? "1.5.4"
                : string.Format("{0}.{1}.{2}", viewerVersion.Major, viewerVersion.Minor, viewerVersion.Build);
            VersionBadgeText.Text = "v" + viewerShort;

            string dir = CorePaths.InstallDirectory;
            InstallDirText.Text = string.IsNullOrEmpty(dir) ? "未知" : dir;
            OpenDirButton.IsEnabled = !string.IsNullOrEmpty(dir) && Directory.Exists(dir);
        }

        private void OpenDir_Click(object sender, RoutedEventArgs e)
        {
            string dir = CorePaths.InstallDirectory;
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + dir + "\"") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                ShowHint(InfoBarSeverity.Error, "打开失败", ex.Message);
            }
        }

        private void CopyRegistry_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                DataPackage package = new DataPackage();
                package.SetText(RegistryPath);
                Clipboard.SetContent(package);
                ShowHint(InfoBarSeverity.Success, "已复制", RegistryPath);
            }
            catch (Exception ex)
            {
                ShowHint(InfoBarSeverity.Error, "复制失败", ex.Message);
            }
        }

        private void ShowHint(InfoBarSeverity severity, string title, string message)
        {
            HintBar.Severity = severity;
            HintBar.Title = title;
            HintBar.Message = message;
            HintBar.IsOpen = true;
        }
    }
}
