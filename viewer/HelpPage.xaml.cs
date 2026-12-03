using System;
using System.Diagnostics;
using System.IO;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace KeepAwake.Viewer
{
    public sealed partial class HelpPage : Page
    {
        public HelpPage()
        {
            this.InitializeComponent();
            this.Loaded += (s, e) => RefreshDocButton();
        }

        private void RefreshDocButton()
        {
            string path = CorePaths.HelpFilePath;
            OpenDocButton.Visibility = (!string.IsNullOrEmpty(path) && File.Exists(path))
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void OpenDoc_Click(object sender, RoutedEventArgs e)
        {
            string path = CorePaths.HelpFilePath;
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(path);
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch
            {
            }
        }
    }
}
