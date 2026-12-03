using System;
using System.Diagnostics;
using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Win32;
using Windows.UI;

namespace KeepAwake.Viewer
{
    public sealed partial class GeneralPage : Page
    {
        private const string SettingsKeyPath = @"Software\ScreenStay";
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "ScreenStay";
        private const string TimedValueName = "TimedAwakeUntilUtc";

        private readonly DispatcherTimer _statusTimer;
        private bool _loading;
        private bool _timedPickerInitialized;

        private enum MonitorStateKind
        {
            Stopped,
            Timed,
            Disabled,
            Idle,
            Buffering,
            Playing
        }

        private MonitorStateKind _lastState = MonitorStateKind.Idle;
        private string _lastAppsRaw = string.Empty;

        public GeneralPage()
        {
            this.InitializeComponent();
            _statusTimer = new DispatcherTimer();
            _statusTimer.Interval = TimeSpan.FromSeconds(1);
            _statusTimer.Tick += (s, e) => UpdateStatus();
            this.Loaded += (s, e) =>
            {
                LoadSettings();
                _statusTimer.Start();
            };
            this.Unloaded += (s, e) => _statusTimer.Stop();
            this.ActualThemeChanged += (s, e) =>
            {
                ApplyStateBadge(_lastState);
                RenderPlayingApps(_lastAppsRaw);
            };
        }

        private void LoadSettings()
        {
            _loading = true;
            AwakeSwitch.IsOn = ReadDword("Awake", 1) != 0;
            NotifySwitch.IsOn = ReadDword("Notifications", 1) != 0;
            AutoStartSwitch.IsOn = IsAutoStartEnabled();
            if (!_timedPickerInitialized)
            {
                DateTime defaultEnd = DateTime.Now.AddHours(1);
                TimedEndPicker.Time = new TimeSpan(defaultEnd.Hour, defaultEnd.Minute, 0);
                _timedPickerInitialized = true;
            }
            _loading = false;

            UpdateStatus();
        }

        private void UpdateStatus()
        {
            bool awake = ReadDword("Awake", 1) != 0;
            bool notify = ReadDword("Notifications", 1) != 0;
            bool autoStart = IsAutoStartEnabled();
            if (AwakeSwitch.IsOn != awake || NotifySwitch.IsOn != notify || AutoStartSwitch.IsOn != autoStart)
            {
                _loading = true;
                AwakeSwitch.IsOn = awake;
                NotifySwitch.IsOn = notify;
                AutoStartSwitch.IsOn = autoStart;
                _loading = false;
            }

            bool running = IsCoreRunning();
            string stored = running ? ReadStatusText() : string.Empty;
            string apps = (running && awake) ? ReadPlayingApps() : string.Empty;

            DateTime utcNow = DateTime.UtcNow;
            DateTime? timedUntilUtc = ReadTimedAwakeUntilUtc();
            bool timedActive = timedUntilUtc.HasValue && utcNow < timedUntilUtc.Value;
            if (timedUntilUtc.HasValue && !timedActive && !running)
            {
                ClearTimedAwake();
            }

            if (timedActive)
            {
                TimeSpan remaining = timedUntilUtc.Value - utcNow;
                string endLabel = FormatEndLabel(timedUntilUtc.Value);
                TimedStatusText.Text = "进行中 · 剩余 " + FormatCountdown(remaining) + "（至 " + endLabel + "）";
                StopTimedButton.Visibility = Visibility.Visible;
            }
            else
            {
                TimedStatusText.Text = "到点后自动交还 Windows 电源管理";
                StopTimedButton.Visibility = Visibility.Collapsed;
            }

            MonitorStateKind state;
            if (!running)
            {
                state = MonitorStateKind.Stopped;
                MonitorStatusText.Text = "后台服务未运行";
                MonitorStatusDetail.Text = "点击右侧启动 ScreenStay 托盘服务";
                StartCoreButton.Visibility = Visibility.Visible;
            }
            else if (timedActive)
            {
                state = MonitorStateKind.Timed;
                TimeSpan remaining = timedUntilUtc.Value - utcNow;
                string endLabel = FormatEndLabel(timedUntilUtc.Value);
                MonitorStatusText.Text = "定时亮屏中 · 剩余 " + FormatCountdown(remaining);
                MonitorStatusDetail.Text = "将于 " + endLabel + " 交还 Windows 电源管理";
                StartCoreButton.Visibility = Visibility.Collapsed;
            }
            else if (!awake)
            {
                state = MonitorStateKind.Disabled;
                MonitorStatusText.Text = "自动防息屏已关闭";
                MonitorStatusDetail.Text = "息屏由 Windows 电源计划管理";
                StartCoreButton.Visibility = Visibility.Collapsed;
            }
            else if (!string.IsNullOrEmpty(apps) ||
                     stored.Contains("检测到播放") ||
                     stored.Contains("保持常亮中"))
            {
                state = MonitorStateKind.Playing;
                MonitorStatusText.Text = "正在保持屏幕常亮";
                MonitorStatusDetail.Text = "检测到音视频播放，已阻止自动息屏";
                StartCoreButton.Visibility = Visibility.Collapsed;
            }
            else if (stored.Contains("缓冲"))
            {
                state = MonitorStateKind.Buffering;
                MonitorStatusText.Text = "播放暂停 · 缓冲中";
                MonitorStatusDetail.Text = "短暂停顿期间保持屏幕常亮";
                StartCoreButton.Visibility = Visibility.Collapsed;
            }
            else
            {
                state = MonitorStateKind.Idle;
                MonitorStatusText.Text = "监测中 · 暂无播放";
                MonitorStatusDetail.Text = "播放音视频时将自动保持常亮";
                StartCoreButton.Visibility = Visibility.Collapsed;
            }

            _lastState = state;
            ApplyStateBadge(state);

            if (!string.Equals(_lastAppsRaw, apps, StringComparison.Ordinal))
            {
                _lastAppsRaw = apps;
                RenderPlayingApps(apps);
            }
        }

        private void ApplyStateBadge(MonitorStateKind state)
        {
            bool dark = this.ActualTheme == ElementTheme.Dark;
            Color bg;
            Color fg;
            string glyph = "\uE7F4";

            switch (state)
            {
                case MonitorStateKind.Timed:
                    bg = dark ? Color.FromArgb(45, 16, 185, 129) : Color.FromArgb(30, 14, 159, 110);
                    fg = dark ? Color.FromArgb(255, 52, 211, 153) : Color.FromArgb(255, 5, 150, 105);
                    glyph = "\uE916";
                    break;
                case MonitorStateKind.Playing:
                case MonitorStateKind.Buffering:
                    bg = dark ? Color.FromArgb(45, 16, 185, 129) : Color.FromArgb(30, 14, 159, 110);
                    fg = dark ? Color.FromArgb(255, 52, 211, 153) : Color.FromArgb(255, 5, 150, 105);
                    glyph = state == MonitorStateKind.Playing ? "\uE768" : "\uE769";
                    break;
                case MonitorStateKind.Stopped:
                    bg = dark ? Color.FromArgb(45, 245, 158, 11) : Color.FromArgb(34, 217, 119, 6);
                    fg = dark ? Color.FromArgb(255, 251, 191, 36) : Color.FromArgb(255, 180, 83, 9);
                    glyph = "\uE7BA";
                    break;
                case MonitorStateKind.Disabled:
                    bg = dark ? Color.FromArgb(30, 255, 255, 255) : Color.FromArgb(18, 0, 0, 0);
                    fg = dark ? Color.FromArgb(255, 160, 160, 160) : Color.FromArgb(255, 110, 110, 110);
                    glyph = "\uE7F4";
                    break;
                default:
                    bg = dark ? Color.FromArgb(42, 59, 130, 246) : Color.FromArgb(26, 37, 99, 235);
                    fg = dark ? Color.FromArgb(255, 96, 165, 250) : Color.FromArgb(255, 29, 78, 216);
                    glyph = "\uE7F4";
                    break;
            }

            StatusBadge.Background = new SolidColorBrush(bg);
            StatusIcon.Foreground = new SolidColorBrush(fg);
            StatusIcon.Glyph = glyph;
        }

        private static string FormatCountdown(TimeSpan remaining)
        {
            if (remaining < TimeSpan.Zero) remaining = TimeSpan.Zero;
            int totalHours = (int)remaining.TotalHours;
            if (totalHours >= 1)
            {
                return totalHours.ToString() + ":" +
                       remaining.Minutes.ToString("00") + ":" +
                       remaining.Seconds.ToString("00");
            }
            return remaining.Minutes.ToString("00") + ":" + remaining.Seconds.ToString("00");
        }

        private static string FormatEndLabel(DateTime utc)
        {
            DateTime local = utc.ToLocalTime();
            return local.Date > DateTime.Now.Date
                ? "次日 " + local.ToString("HH:mm")
                : local.ToString("HH:mm");
        }

        private void RenderPlayingApps(string apps)
        {
            string[] parts = string.IsNullOrEmpty(apps)
                ? new string[0]
                : apps.Split(new char[] { '、' }, StringSplitOptions.RemoveEmptyEntries);

            int added = ChipHelper.Populate(PlayingAppsPanel, parts);
            PlayingAppsBar.Visibility = added > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private static bool IsCoreRunning()
        {
            try
            {
                Process[] instances = Process.GetProcessesByName("ScreenStay");
                bool running = instances != null && instances.Length > 0;
                if (instances != null)
                {
                    for (int i = 0; i < instances.Length; i++)
                    {
                        try { instances[i].Dispose(); }
                        catch { }
                    }
                }
                return running;
            }
            catch
            {
                return false;
            }
        }

        private static string ReadPlayingApps()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsKeyPath, false))
                {
                    if (key != null)
                    {
                        string apps = key.GetValue("PlayingApps") as string;
                        if (!string.IsNullOrEmpty(apps)) return apps;
                    }
                }
            }
            catch
            {
            }
            return string.Empty;
        }

        private static string ReadStatusText()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsKeyPath, false))
                {
                    if (key != null)
                    {
                        string status = key.GetValue("StatusText") as string;
                        if (!string.IsNullOrEmpty(status)) return status;
                    }
                }
            }
            catch
            {
            }
            return string.Empty;
        }

        private static int ReadDword(string name, int fallback)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsKeyPath, false))
                {
                    if (key != null)
                    {
                        object value = key.GetValue(name);
                        if (value != null) return Convert.ToInt32(value);
                    }
                }
            }
            catch
            {
            }
            return fallback;
        }

        private static void WriteDword(string name, int value)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsKeyPath))
                {
                    if (key != null) key.SetValue(name, value, RegistryValueKind.DWord);
                }
            }
            catch
            {
            }
        }

        private static DateTime? ReadTimedAwakeUntilUtc()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsKeyPath, false))
                {
                    if (key == null) return null;
                    string text = key.GetValue(TimedValueName) as string;
                    if (string.IsNullOrEmpty(text)) return null;
                    DateTime parsed;
                    if (DateTime.TryParseExact(text.Trim(), "yyyy-MM-ddTHH:mm:ssZ",
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                        out parsed))
                    {
                        return parsed;
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        private static void WriteTimedAwakeUntilUtc(DateTime utc)
        {
            try
            {
                DateTime normalized = utc.Kind == DateTimeKind.Utc ? utc : utc.ToUniversalTime();
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsKeyPath))
                {
                    if (key != null)
                    {
                        key.SetValue(TimedValueName,
                            normalized.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                            RegistryValueKind.String);
                    }
                }
            }
            catch
            {
            }
        }

        private static void ClearTimedAwake()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsKeyPath, true))
                {
                    if (key != null) key.DeleteValue(TimedValueName, false);
                }
            }
            catch
            {
            }
        }

        private static bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key != null) return key.GetValue(RunValueName) != null;
                }
            }
            catch
            {
            }
            return false;
        }

        private void AwakeSwitch_Toggled(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            WriteDword("Awake", AwakeSwitch.IsOn ? 1 : 0);
            UpdateStatus();
        }

        private void AutoStartSwitch_Toggled(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            GeneralInfoBar.IsOpen = false;
            try
            {
                if (AutoStartSwitch.IsOn)
                {
                    string core = CorePaths.CoreExePath;
                    if (string.IsNullOrEmpty(core))
                    {
                        throw new InvalidOperationException("未找到 ScreenStay.exe。");
                    }
                    using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKeyPath))
                    {
                        key.SetValue(RunValueName, "\"" + core + "\" --startup", RegistryValueKind.String);
                    }
                }
                else
                {
                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                    {
                        if (key != null) key.DeleteValue(RunValueName, false);
                    }
                }
            }
            catch (Exception ex)
            {
                _loading = true;
                AutoStartSwitch.IsOn = IsAutoStartEnabled();
                _loading = false;
                ShowError("设置开机启动失败", ex.Message);
            }
        }

        private void NotifySwitch_Toggled(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            GeneralInfoBar.IsOpen = false;
            WriteDword("Notifications", NotifySwitch.IsOn ? 1 : 0);

            bool actual = ReadDword("Notifications", 1) != 0;
            if (actual != NotifySwitch.IsOn)
            {
                _loading = true;
                NotifySwitch.IsOn = actual;
                _loading = false;
                ShowError("设置未生效", "写入注册表失败，请稍后重试。");
            }
        }

        private void StartCoreButton_Click(object sender, RoutedEventArgs e)
        {
            GeneralInfoBar.IsOpen = false;
            string core = CorePaths.CoreExePath;
            if (string.IsNullOrEmpty(core))
            {
                ShowError("未找到主程序", "请确认 ScreenStay.exe 位于安装目录中。");
                return;
            }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(core);
                psi.UseShellExecute = true;
                Process.Start(psi);
                UpdateStatus();
            }
            catch (Exception ex)
            {
                ShowError("启动失败", ex.Message);
            }
        }

        private void PresetTimed_Click(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            if (button == null || button.Tag == null) return;
            int minutes;
            if (!int.TryParse(button.Tag.ToString(), out minutes) || minutes <= 0) return;
            StartTimedAwake(DateTime.UtcNow.AddMinutes(minutes));
        }

        private void StartTimedAt_Click(object sender, RoutedEventArgs e)
        {
            DateTime localNow = DateTime.Now;
            TimeSpan picked = TimedEndPicker.Time;
            DateTime targetLocal = localNow.Date.Add(picked);
            if (targetLocal <= localNow.AddSeconds(5)) targetLocal = targetLocal.AddDays(1);
            StartTimedAwake(targetLocal.ToUniversalTime());
        }

        private void StartTimedAwake(DateTime untilUtc)
        {
            GeneralInfoBar.IsOpen = false;
            WriteTimedAwakeUntilUtc(untilUtc);
            UpdateStatus();
            if (!IsCoreRunning())
            {
                GeneralInfoBar.Title = "定时已保存";
                GeneralInfoBar.Message = "后台服务未运行，请点击上方「启动服务」使其生效。";
                GeneralInfoBar.Severity = InfoBarSeverity.Warning;
                GeneralInfoBar.IsOpen = true;
            }
        }

        private void StopTimed_Click(object sender, RoutedEventArgs e)
        {
            GeneralInfoBar.IsOpen = false;
            ClearTimedAwake();
            UpdateStatus();
        }

        private void OpenRequests_Click(object sender, RoutedEventArgs e)
        {
            if (MainWindow.Instance != null) MainWindow.Instance.SelectPage("requests");
        }

        private void ShowError(string title, string message)
        {
            GeneralInfoBar.Title = title;
            GeneralInfoBar.Message = message;
            GeneralInfoBar.Severity = InfoBarSeverity.Error;
            GeneralInfoBar.IsOpen = true;
        }
    }
}
