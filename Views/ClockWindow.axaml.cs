using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using ClockBoard.Services;
using ClockBoard.ViewModels;

namespace ClockBoard.Views;

public partial class ClockWindow : Window
{
    private readonly DispatcherTimer _timer;
    private readonly DispatcherTimer _alertTimer;
    private bool _ready;

    private ClockSource? _source;
    private readonly HashSet<string> _seenAlerts = new(StringComparer.Ordinal);
    private bool _quakeShown;
    private bool _takeoverBusy;
    private DispatcherTimer? _detailTimer;
    private DispatcherTimer? _holdTimer;
    private DispatcherTimer? _exitTimer;
    private DispatcherTimer? _quakeTicker;
    private DispatcherTimer? _pageTimer;
    private int _pageIndex;
    private bool _demoRunning;

    /// <summary>XAML 预览器需要无参构造。</summary>
    public ClockWindow()
    {
        InitializeComponent();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _alertTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
    }

    public ClockWindow(ClockSource source) : this()
    {
        _source = source;
        SetupMotion();
        var vm = new ClockViewModel(source);
        DataContext = vm;
        _timer.Tick += (_, _) => vm.Tick();
        _timer.Start();

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                if (Takeover.IsVisible) { SkipTakeover(); return; }
                Close();
            }
        };

        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty && WindowState == WindowState.Normal)
                WindowState = WindowState.FullScreen;
        };

        Opened += (_, _) =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                ApplyLayout();
                SyncPanel();
                // 考试/晚自习要安静：压到设定音量，关闭时还原
                if (Plugin.Settings.LowerVolumeWhenRunning)
                    VolumeService.LowerTo(Plugin.Settings.RunVolumePercent);
            }, DispatcherPriority.Loaded);

            _alertTimer.Tick += (_, _) => CheckAlerts();
            _alertTimer.Start();
        };
        SizeChanged += (_, _) => ApplyLayout();

        Closed += (_, _) =>
        {
            _timer.Stop();
            _alertTimer.Stop();
            _detailTimer?.Stop();
            _holdTimer?.Stop();
            _exitTimer?.Stop();
            _quakeTicker?.Stop();
            _pageTimer?.Stop();
            VolumeService.Restore();
        };
    }

    // ===== 版面 =====

    public void ApplyLayout()
    {
        try
        {
            var h = Bounds.Height;
            if (h <= 0) return;

            var s = Plugin.Settings;
            SetShift(ClockHost, h, s.ClockShift);
            SetShift(DateHost, h, s.DateShift);
            SetShift(WeatherHost, h, s.WeatherShift);
            SetShift(CourseHost, h, s.CourseShift);
            SetShift(BarHost, h, s.BarShift);
            SetShift(GreetHost, h, s.GreetingShift);

            var w = ClockHost.Bounds.Width;
            if (w > 40) CourseBlock.Width = w;

            // 字号可调
            DateText.FontSize = s.DateFontSize;
            WeatherText.FontSize = s.WeatherFontSize;
            CourseText.FontSize = s.CourseFontSize;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[ClockBoard] 套用位置失败: {ex}");
        }
    }

    private static void SetShift(Control control, double height, double percent)
        => control.RenderTransform = new TranslateTransform(0, height * percent / 100.0);

    // ===== 全屏通知接管 =====

    private void CheckAlerts()
    {
        if (_source is null || _takeoverBusy) return;

        try
        {
            var alerts = _source.ReadAlerts();
            foreach (var a in alerts)
            {
                var key = a.Title + "|" + a.Level;
                if (!_seenAlerts.Add(key)) continue;

                // 延迟 2 秒再接管：先把这条记下来，免得重复排期
                _takeoverBusy = true;
                var alert = a;
                var delay = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                delay.Tick += (_, _) =>
                {
                    delay.Stop();
                    _takeoverBusy = false;
                    ShowTakeover(
                        string.IsNullOrWhiteSpace(alert.Level)
                            ? alert.Title
                            : $"{alert.Level}预警 {alert.Title}".Trim(),
                        alert.Detail,
                        WeatherReader.AlertIcon(alert.Type),
                        alert.Color,
                        _source?.ReadPrimaryColor() ?? "#FFB0E6FF");
                };
                delay.Start();
                return;
            }

            var snap = _source.Read();
            if (snap.HasQuake && !_quakeShown)
            {
                _quakeShown = true;
                _takeoverBusy = true;
                var delay = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                delay.Tick += (_, _) =>
                {
                    delay.Stop();
                    _takeoverBusy = false;
                    ShowTakeover("地震预警", "", 
                        ClassIsland.Core.Icons.FluentIcons.AlertUrgentRegular,
                        "#0A0A0B", "#FF453A",     // 全屏红
                        immediate: true, stats: snap.QuakeStats, seconds: snap.QuakeSeconds);
                    PlayAlarm();
                };
                delay.Start();
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[ClockBoard] 预警检查失败: {ex.Message}");
        }
    }

    private void ShowTakeover(string title, string detail, string iconGlyph, string colorHex,
        string backgroundHex, bool immediate = false, string stats = "", int seconds = 0)
    {
        try
        {
            _takeoverBusy = true;

            // 药丸用预警对应颜色；颜色浅就换深色字，保证对比度
            var pill = string.IsNullOrWhiteSpace(colorHex) ? "#0A0A0B" : colorHex;
            TkPill.Background = Brush.Parse(pill);
            var fg = ContrastOn(pill);
            TkTitle.Foreground = fg;
            TkIcon.Foreground = fg;

            TkTitle.Text = title;
            TkIcon.Text = iconGlyph;
            TkDetail.Text = string.IsNullOrWhiteSpace(detail) ? "" : detail;
            TkDetail.IsVisible = false;
            TkDetail.Opacity = 0;
            TkDetail.RenderTransform = new TranslateTransform(0, 22);

            // 地震：一次给全，带倒计时
            TkStats.IsVisible = false;
            TkCount.IsVisible = false;
            TkStack.RenderTransform = new TranslateTransform(0, 0);
            _quakeTicker?.Stop();

            if (immediate)
            {
                TkStats.Text = stats;
                TkStats.IsVisible = !string.IsNullOrWhiteSpace(stats);
                TkCount.IsVisible = seconds > 0;
                StartQuakeCountdown(seconds);
            }

            Takeover.Background = Brush.Parse(backgroundHex);
            // 进场：从屏幕下方整块上移（像 iOS 的 sheet），不淡入
            var h = Bounds.Height > 0 ? Bounds.Height : 1080;
            Takeover.RenderTransform = new TranslateTransform(0, h);
            Takeover.Opacity = 1;
            Takeover.IsVisible = true;
            Dispatcher.UIThread.Post(() =>
            {
                Takeover.RenderTransform = new TranslateTransform(0, 0);
            }, DispatcherPriority.Background);

            // 标题先单独停 5 秒
            _detailTimer?.Stop();
            _detailTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            _detailTimer.Tick += (_, _) =>
            {
                _detailTimer?.Stop();
                if (string.IsNullOrWhiteSpace(TkDetail.Text)) { ScheduleExit(); return; }

                // 长正文要地方：标题整块上移，再淡入正文
                TkStack.Transitions = new Transitions
                {
                    new TransformOperationsTransition
                    {
                        Property = RenderTransformProperty,
                        Duration = TimeSpan.FromMilliseconds(480),
                        Easing = new CubicEaseOut(),
                    },
                };
                TkStack.RenderTransform = new TranslateTransform(0, -120);

                TkDetail.IsVisible = true;
                TkDetail.RenderTransform = new TranslateTransform(0, 0);
                TkDetail.Opacity = 1;
                StartPaging();
            };
            _detailTimer.Start();

            if (string.IsNullOrWhiteSpace(TkDetail.Text))
            {
                // 没有正文就只停 5 秒
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[ClockBoard] 接管显示失败: {ex.Message}");
            _takeoverBusy = false;
        }
    }

    /// <summary>完整内容显示 10 秒后解锁回看板。</summary>
    private void ScheduleExit()
    {
        _holdTimer?.Stop();
        _holdTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        _holdTimer.Tick += (_, _) =>
        {
            _holdTimer?.Stop();
            UnlockAway();
        };
        _holdTimer.Start();
    }

    /// <summary>类似 iOS 解锁进桌面：整体上移、轻微放大、淡出，露出看板。</summary>
    private void UnlockAway()
    {
        try
        {
            _detailTimer?.Stop();
            _holdTimer?.Stop();
            _pageTimer?.Stop();
            Takeover.RenderTransform = new TranslateTransform(0, -140);
            Takeover.Opacity = 0;

            _exitTimer?.Stop();
            _exitTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(680) };
            _exitTimer.Tick += (_, _) =>
            {
                _exitTimer?.Stop();
                Takeover.IsVisible = false;
                Takeover.RenderTransform = new TranslateTransform(0, 0);
                _takeoverBusy = false;
            };
            _exitTimer.Start();
        }
        catch
        {
            Takeover.IsVisible = false;
            _takeoverBusy = false;
        }
    }

    private void SkipTakeover()
    {
        _detailTimer?.Stop();
        _holdTimer?.Stop();
        UnlockAway();
    }

    /// <summary>浅色底配深字、深色底配白字，保证药丸里的标题看得清。</summary>
    private static IBrush ContrastOn(string hex)
    {
        try
        {
            var c = Color.Parse(hex);
            var lum = (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;
            return lum > 0.62 ? Brushes.Black : Brushes.White;
        }
        catch { return Brushes.White; }
    }

    /// <summary>
    /// 长正文分页轮播：每页约 210 字，8 秒翻一页，右下角标页码。
    /// 内蒙古那种超长预警一屏放不下，翻页比压字号更好读。
    /// </summary>
    private void StartPaging()
    {
        _pageTimer?.Stop();
        var source = TkDetail.Text ?? "";
        var pages = SplitPages(source, 210);

        if (pages.Count <= 1) { ScheduleExit(); return; }

        _pageIndex = 0;
        TkDetail.Text = $"{pages[0]}\n（1/{pages.Count}）";

        _pageTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        _pageTimer.Tick += (_, _) =>
        {
            _pageIndex++;
            if (_pageIndex >= pages.Count)
            {
                _pageTimer?.Stop();
                ScheduleExit();
                return;
            }
            TkDetail.Text = $"{pages[_pageIndex]}\n（{_pageIndex + 1}/{pages.Count}）";
        };
        _pageTimer.Start();
    }

    private static List<string> SplitPages(string text, int maxChars)
    {
        var pages = new List<string>();
        if (string.IsNullOrWhiteSpace(text)) return pages;

        var buffer = "";
        foreach (var ch in text)
        {
            buffer += ch;
            var isBreak = ch is '。' or '；' or ';' or '！' or '!' or '\n';
            if (isBreak && buffer.Length >= maxChars * 0.6)
            {
                pages.Add(buffer.Trim());
                buffer = "";
            }
            else if (buffer.Length >= maxChars)
            {
                pages.Add(buffer.Trim());
                buffer = "";
            }
        }
        if (buffer.Trim().Length > 0) pages.Add(buffer.Trim());
        return pages;
    }

    /// <summary>快闪演示：进度条走满 → 右上角预警四色轮流闪 → 接管逐个弹出。</summary>
    public async void PlayDemo()
    {
        if (_demoRunning || DataContext is not ClockViewModel vm) return;
        _demoRunning = true;
        vm.DemoMode = true;
        try
        {
            vm.DemoCourse(true, "当前课程 语文", "17:45 下课 · 还剩 45 分钟", 0);
            for (var i = 0; i <= 100; i++)
            {
                var left = Math.Max(0, 45 - (int)(45 * i / 100.0));
                vm.DemoCourse(true, "当前课程 语文", $"17:45 下课 · 还剩 {left} 分钟", i);
                await Task.Delay(35);
            }
            await Task.Delay(500);

            // 天气 + 问候语连动
            var weathers = new (string Glyph, string Text, string Sub, string Greet)[]
            {
                (ClassIsland.Core.Icons.FluentIcons.WeatherSunnyRegular, "晴 6°", "", "天气不错，专心学你的"),
                (ClassIsland.Core.Icons.FluentIcons.WeatherDrizzleRegular, "小雨 8°", "距降水开始 8 分钟", "记得带伞，路上别跑"),
                (ClassIsland.Core.Icons.FluentIcons.WeatherRainRegular, "中雨 9°", "正在下雨 · 距降水结束 22 分钟", "会不会提前放学?"),
                (ClassIsland.Core.Icons.FluentIcons.WeatherSnowRegular, "小雪 -2°", "距降雪开始 5 分钟", "下雪了，路滑，慢点走"),
                (ClassIsland.Core.Icons.FluentIcons.WeatherSnowRegular, "大雪 -5°", "正在下雪 · 距降水结束 约 1 小时", "下雪了，路滑，慢点走"),
                (ClassIsland.Core.Icons.FluentIcons.WeatherFogRegular, "雾 -1°", "", "雾大，走路看清脚下"),
            };
            foreach (var w in weathers)
            {
                vm.DemoWeather(w.Glyph, w.Text, w.Sub, w.Greet);
                await Task.Delay(1400);
            }

            var samples = new (string Text, string Color)[]
            {
                ("蓝色预警 大风蓝色预警", "#0A84FF"),
                ("黄色预警 道路结冰黄色预警", "#FFD60A"),
                ("橙色预警 寒潮橙色预警", "#FF9F0A"),
                ("红色预警 高温红色预警", "#FF453A"),
            };

            foreach (var s in samples)
            {
                vm.DemoAlert(true, s.Text, s.Color, WeatherReader.AlertIcon(s.Text));
                await Task.Delay(1100);
            }
            vm.DemoAlert(false, "", "#FFD60A", "");
            await Task.Delay(300);

            foreach (var s in samples)
            {
                ShowTakeover(s.Text, "演示：这是示例正文，实际内容由 ClassIsland 的天气缓存提供。",
                    WeatherReader.AlertIcon(s.Text), s.Color, "#FFB0E6FF");
                await Task.Delay(2400);
                UnlockAway();
                await Task.Delay(900);
            }
        }
        finally
        {
            vm.DemoMode = false;
            vm.DemoAlert(false, "", "#FFD60A", "");
            _demoRunning = false;
        }    }

    /// <summary>横波倒计时：每秒减一，到 0 显示「已到达」。</summary>
    private void StartQuakeCountdown(int seconds)
    {
        var left = seconds;
        TkCount.Text = $"{left} 秒后横波到达";
        _quakeTicker = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _quakeTicker.Tick += (_, _) =>
        {
            left -= 1;
            TkCount.Text = left > 0 ? $"{left} 秒后横波到达" : "横波已到达";
            if (left <= 0) _quakeTicker?.Stop();
        };
        _quakeTicker.Start();
    }

    /// <summary>地震提示音：用 Windows 自带的提示音（SystemNotification），不自己造音。</summary>
    private void PlayAlarm() => PlaySystemSound("SystemNotification");

    private static void PlaySystemSound(string alias)
    {
        try
        {
            const uint SND_ALIAS = 0x00010000, SND_ASYNC = 0x0001, SND_NODEFAULT = 0x0002;
            PlaySound(alias, IntPtr.Zero, SND_ALIAS | SND_ASYNC | SND_NODEFAULT);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[ClockBoard] 提示音失败: {ex.Message}");
        }
    }

    [System.Runtime.InteropServices.DllImport("winmm.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern bool PlaySound(string? sound, IntPtr hmod, uint flags);

    private static void Beep() => PlaySystemSound("SystemNotification");

    /// <summary>下课退场：整块看板淡出 + 下移 40px 后关闭，不硬切。</summary>
    public void DismissAnimated()
    {
        try
        {
            BoardRoot.Transitions = new Transitions
            {
                new DoubleTransition
                {
                    Property = OpacityProperty,
                    Duration = TimeSpan.FromMilliseconds(420),
                    Easing = new CubicEaseInOut(),
                },
                new TransformOperationsTransition
                {
                    Property = RenderTransformProperty,
                    Duration = TimeSpan.FromMilliseconds(420),
                    Easing = new CubicEaseInOut(),
                },
            };
            BoardRoot.RenderTransform = new TranslateTransform(0, 40);
            BoardRoot.Opacity = 0;
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(470) };
            t.Tick += (_, _) => { t.Stop(); Close(); };
            t.Start();
        }
        catch { Close(); }
    }

    /// <summary>接管动画的缓动：进场用 Expo 加速度，收起用对称的 in-out，别用匀速。</summary>
    private void SetupMotion()
    {
        Takeover.Transitions = new Transitions
        {
            new DoubleTransition
            {
                Property = OpacityProperty,
                Duration = TimeSpan.FromMilliseconds(520),
                Easing = new CubicEaseInOut(),
            },
            new TransformOperationsTransition
            {
                Property = RenderTransformProperty,
                Duration = TimeSpan.FromMilliseconds(520),
                Easing = new CubicEaseOut(),
            },
        };

        TkDetail.Transitions = new Transitions
        {
            new DoubleTransition
            {
                Property = OpacityProperty,
                Duration = TimeSpan.FromMilliseconds(420),
                Easing = new CubicEaseOut(),
            },
            new TransformOperationsTransition
            {
                Property = RenderTransformProperty,
                Duration = TimeSpan.FromMilliseconds(420),
                Easing = new CubicEaseOut(),
            },
        };
    }

    // ===== 看板内微调面板 =====

    private void SyncPanel()
    {
        var s = Plugin.Settings;
        _ready = false;
        LClock.Value = s.ClockShift;
        LDate.Value = s.DateShift;
        LWeather.Value = s.WeatherShift;
        LCourse.Value = s.CourseShift;
        LBar.Value = s.BarShift;
        LGreet.Value = s.GreetingShift;
        _ready = true;
        UpdatePanelLabels();
    }

    private void UpdatePanelLabels()
    {
        LClockV.Text = $"{LClock.Value:+0;-0;0}%";
        LDateV.Text = $"{LDate.Value:+0;-0;0}%";
        LWeatherV.Text = $"{LWeather.Value:+0;-0;0}%";
        LCourseV.Text = $"{LCourse.Value:+0;-0;0}%";
        LBarV.Text = $"{LBar.Value:+0;-0;0}%";
        LGreetV.Text = $"{LGreet.Value:+0;-0;0}%";
    }

    private void Layout_Changed(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (!_ready) return;
        var s = Plugin.Settings;
        s.ClockShift = LClock.Value;
        s.DateShift = LDate.Value;
        s.WeatherShift = LWeather.Value;
        s.CourseShift = LCourse.Value;
        s.BarShift = LBar.Value;
        s.GreetingShift = LGreet.Value;
        UpdatePanelLabels();
        ApplyLayout();
    }

    private void LayoutReset_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _ready = false;
        LClock.Value = 0;
        LDate.Value = 0;
        LWeather.Value = 0;
        LCourse.Value = 0;
        LBar.Value = 0;
        LGreet.Value = 0;
        _ready = true;
        Layout_Changed(null, null!);
    }

    private void ToggleSettings_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        SettingsPanel.IsVisible = !SettingsPanel.IsVisible;
        if (SettingsPanel.IsVisible) SyncPanel();
        else Plugin.Settings.Save();
    }

    private void Close_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Close();

    private void Min_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        => WindowState = WindowState.Minimized;
}
