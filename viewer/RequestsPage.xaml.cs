using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Windows.ApplicationModel.DataTransfer;

namespace KeepAwake.Viewer
{
    public sealed partial class RequestsPage : Page
    {
        private const string ReportFileName = "KeepAwake-powerrequests.txt";

        private string _rawReport = string.Empty;
        private bool _detailsVisible;
        private List<string> _displayNames = new List<string>();
        private List<string> _systemNames = new List<string>();

        public RequestsPage()
        {
            this.InitializeComponent();
            ApplyFriendlySummary(string.Empty);
            this.ActualThemeChanged += (s, e) => RenderAllChips();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            string path = e.Parameter as string;
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                LoadReportFromFile(path);
                return;
            }

            string cached = Path.Combine(Path.GetTempPath(), ReportFileName);
            if (File.Exists(cached))
            {
                LoadReportFromFile(cached);
                StatusText.Text = "上次检测结果";
            }
        }

        private void LoadReportFromFile(string path)
        {
            try
            {
                SetReport(File.ReadAllText(path, Encoding.UTF8));
            }
            catch (Exception ex)
            {
                ShowHint(InfoBarSeverity.Error, "读取数据失败", ex.Message);
            }
        }

        private void SetReport(string body)
        {
            _rawReport = body ?? string.Empty;
            ReportBox.Text = NormalizeLineEndings(_rawReport);
            ApplyFriendlySummary(_rawReport);
        }

        private void ApplyFriendlySummary(string raw)
        {
            ParseReport(raw, out _displayNames, out _systemNames);
            RenderAllChips();
        }

        private void RenderAllChips()
        {
            RenderSection(_displayNames, DisplayChipsPanel, DisplayEmptyText, DisplayCountText);
            RenderSection(_systemNames, SystemChipsPanel, SystemEmptyText, SystemCountText);
        }

        private static void RenderSection(List<string> names, WrapPanel panel, TextBlock emptyText, TextBlock countText)
        {
            int count = ChipHelper.Populate(panel, names);
            countText.Text = count.ToString();
            panel.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
            emptyText.Visibility = count > 0 ? Visibility.Collapsed : Visibility.Visible;
            if (count == 0) emptyText.Text = "暂无";
        }

        private static void ParseReport(string raw, out List<string> displayNames, out List<string> systemNames)
        {
            displayNames = new List<string>();
            systemNames = new List<string>();
            if (string.IsNullOrEmpty(raw)) return;

            string section = null;
            string[] lines = NormalizeLineEndings(raw).Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;

                string header = line.TrimEnd(':', '：').Trim();
                bool isHeader = line.EndsWith(":", StringComparison.Ordinal) ||
                                line.EndsWith("：", StringComparison.Ordinal);
                if (isHeader)
                {
                    if (IsDisplayHeader(header)) section = "display";
                    else if (IsSystemHeader(header)) section = "system";
                    else section = "other";
                    continue;
                }

                if (section == null || section == "other") continue;
                if (IsIgnoredLine(line)) continue;
                if (!line.StartsWith("[", StringComparison.Ordinal)) continue;

                string name = ExtractProgramName(line);
                if (string.IsNullOrEmpty(name)) continue;
                List<string> target = section == "display" ? displayNames : systemNames;
                if (!target.Contains(name)) target.Add(name);
            }
        }

        private static bool IsDisplayHeader(string header)
        {
            return header.Equals("DISPLAY", StringComparison.OrdinalIgnoreCase) ||
                   header.StartsWith("显示", StringComparison.Ordinal);
        }

        private static bool IsSystemHeader(string header)
        {
            return header.Equals("SYSTEM", StringComparison.OrdinalIgnoreCase) ||
                   header.StartsWith("系统", StringComparison.Ordinal);
        }

        private static bool IsIgnoredLine(string line)
        {
            if (line.Equals("None.", StringComparison.OrdinalIgnoreCase)) return true;
            if (line.Equals("无。", StringComparison.Ordinal) || line.Equals("无", StringComparison.Ordinal)) return true;
            if (line.StartsWith("exit code", StringComparison.OrdinalIgnoreCase)) return true;
            if (line.StartsWith("powercfg", StringComparison.OrdinalIgnoreCase)) return true;
            if (line.StartsWith("----", StringComparison.Ordinal)) return true;
            return false;
        }

        private static string ExtractProgramName(string line)
        {
            string text = line.Trim();
            if (!text.StartsWith("[", StringComparison.Ordinal)) return string.Empty;

            int closeBracket = text.IndexOf(']');
            if (closeBracket < 1) return string.Empty;

            string tag = text.Substring(1, closeBracket - 1).Trim().ToUpperInvariant();
            string body = text.Substring(closeBracket + 1).Trim().Trim('"', ' ');
            if (body.Length == 0) return string.Empty;

            if (tag == "PROCESS" || tag == "进程")
            {
                return LastPathSegment(body);
            }

            if (tag == "DRIVER" || tag == "驱动程序")
            {
                int parenIndex = body.IndexOf('(');
                if (parenIndex > 0)
                {
                    body = body.Substring(0, parenIndex).Trim();
                }
                if (body.Contains("\\"))
                {
                    body = LastPathSegment(body);
                }
                return body;
            }

            if (tag == "SERVICE" || tag == "服务")
            {
                if (body.EndsWith(")", StringComparison.Ordinal))
                {
                    int openParen = body.LastIndexOf('(');
                    if (openParen > 0)
                    {
                        string inner = body.Substring(openParen + 1, body.Length - openParen - 2).Trim();
                        if (inner.Length > 0 && !inner.Contains("\\"))
                        {
                            return inner;
                        }
                    }
                }
                return LastPathSegment(body);
            }

            if (body.EndsWith(")", StringComparison.Ordinal))
            {
                int openParen = body.LastIndexOf('(');
                if (openParen > 0)
                {
                    string inner = body.Substring(openParen + 1, body.Length - openParen - 2);
                    if (inner.Contains("\\") || inner.Contains("&"))
                    {
                        body = body.Substring(0, openParen).Trim();
                    }
                }
            }

            return (body.Contains("\\") || body.Contains("/")) ? LastPathSegment(body) : body;
        }

        private static string LastPathSegment(string path)
        {
            int slash = path.LastIndexOf('\\');
            int slash2 = path.LastIndexOf('/');
            if (slash2 > slash) slash = slash2;
            return slash >= 0 ? path.Substring(slash + 1).Trim() : path.Trim();
        }

        private static string NormalizeLineEndings(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            text = text.Replace("\r\n", "\n").Replace('\r', '\n');
            return text.Replace("\n", "\r\n");
        }

        private void Details_Click(object sender, RoutedEventArgs e)
        {
            _detailsVisible = !_detailsVisible;
            DetailsBorder.Visibility = _detailsVisible ? Visibility.Visible : Visibility.Collapsed;
            DetailsButtonText.Text = _detailsVisible ? "收起输出" : "原始输出";
        }

        private async void Refresh_Click(object sender, RoutedEventArgs e)
        {
            string core = CorePaths.CoreExePath;
            if (string.IsNullOrEmpty(core))
            {
                ShowHint(InfoBarSeverity.Error, "未找到主程序",
                    "请确认 ScreenStay.exe 与 ScreenStay.Viewer 位于同一目录。");
                return;
            }

            RefreshButton.IsEnabled = false;
            StatusText.Text = "正在请求管理员权限…";
            HintBar.IsOpen = false;

            string path = Path.Combine(Path.GetTempPath(), ReportFileName);
            try
            {
                try
                {
                    if (File.Exists(path)) File.Delete(path);
                }
                catch
                {
                }

                ProcessLaunchResult launch = await RunElevatedDumpAsync(core, path);
                if (!launch.Started)
                {
                    StatusText.Text = "需管理员权限 · 点击刷新检测";
                    if (launch.Cancelled)
                    {
                        ShowHint(InfoBarSeverity.Warning, "已取消",
                            "查看电源请求需要管理员权限，请在「用户账户控制」窗口中选择「是」。");
                    }
                    else
                    {
                        ShowHint(InfoBarSeverity.Error, "获取失败", launch.Error);
                    }
                    return;
                }

                string content = null;
                for (int i = 0; i < 25 && content == null; i++)
                {
                    if (File.Exists(path))
                    {
                        try { content = File.ReadAllText(path, Encoding.UTF8); }
                        catch { }
                    }
                    if (content == null) await System.Threading.Tasks.Task.Delay(200);
                }

                if (string.IsNullOrEmpty(content))
                {
                    ApplyFriendlySummary(string.Empty);
                    StatusText.Text = "需管理员权限 · 点击刷新检测";
                    ShowHint(InfoBarSeverity.Warning, "未获取到数据",
                        "可能未获得管理员权限，或当前无系统电源请求信息。");
                    return;
                }

                SetReport(content);
                StatusText.Text = "更新于 " + DateTime.Now.ToString("HH:mm:ss");
            }
            finally
            {
                RefreshButton.IsEnabled = true;
            }
        }

        private sealed class ProcessLaunchResult
        {
            internal bool Started;
            internal bool Cancelled;
            internal string Error;
        }

        private static System.Threading.Tasks.Task<ProcessLaunchResult> RunElevatedDumpAsync(string core, string path)
        {
            return System.Threading.Tasks.Task.Run(new System.Func<ProcessLaunchResult>(delegate
            {
                ProcessLaunchResult result = new ProcessLaunchResult();
                try
                {
                    System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo();
                    psi.FileName = core;
                    psi.Arguments = "--dumprequests \"" + path + "\"";
                    psi.Verb = "runas";
                    psi.UseShellExecute = true;
                    psi.WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden;

                    using (System.Diagnostics.Process process = System.Diagnostics.Process.Start(psi))
                    {
                        result.Started = process != null;
                        if (process != null && !process.WaitForExit(30000))
                        {
                            try { process.Kill(); }
                            catch { }
                        }
                    }
                }
                catch (Win32Exception ex)
                {
                    result.Started = false;
                    result.Cancelled = ex.NativeErrorCode == 1223;
                    result.Error = ex.Message;
                }
                catch (Exception ex)
                {
                    result.Started = false;
                    result.Error = ex.Message;
                }
                return result;
            }));
        }

        private void Copy_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("阻止屏幕关闭：" + (_displayNames.Count == 0 ? "无" : string.Join("、", _displayNames)));
                sb.AppendLine("阻止系统睡眠：" + (_systemNames.Count == 0 ? "无" : string.Join("、", _systemNames)));
                if (!string.IsNullOrEmpty(ReportBox.Text))
                {
                    sb.AppendLine();
                    sb.AppendLine(ReportBox.Text);
                }

                DataPackage package = new DataPackage();
                package.SetText(sb.ToString());
                Clipboard.SetContent(package);
                ShowHint(InfoBarSeverity.Success, "已复制", "电源请求摘要与原始输出已复制到剪贴板。");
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
