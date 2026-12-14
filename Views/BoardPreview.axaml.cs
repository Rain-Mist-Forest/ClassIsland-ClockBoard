using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using ClassIsland.Core.Icons;

namespace ClockBoard.Views;

/// <summary>
/// 插件介绍页里的迷你看板：跟真看板同一套版式，等比缩小，
/// 能现场播一遍快闪（进度条 → 天气问候 → 预警四色）。
/// </summary>
public partial class BoardPreview : UserControl
{
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _running;

    public BoardPreview()
    {
        InitializeComponent();
        _clock.Tick += (_, _) => UpdateClock();
        _clock.Start();
        Reset();
    }

    private void UpdateClock() => ClockText.Text = DateTime.Now.ToString("HH:mm:ss");

    public void Reset()
    {
        var now = DateTime.Now;
        DateText.Text = $"{now:yyyy年M月d日} 星期一";
        LunarText.Text = LunarToday();
        WeatherIcon.Text = FluentIcons.WeatherSunnyRegular;
        WeatherText.Text = "晴 6°";
        WeatherSub.IsVisible = false;
        AlertRow.IsVisible = false;
        GreetText.Text = "天气不错，专心学你的";
        CourseText.Text = "当前课程 语文";
        EndText.Text = "17:45 下课 · 还剩 45 分 0 秒";
        EndText.Foreground = Brush.Parse("#FF8E8E93");
        Bar.Foreground = Brush.Parse("#FF0A84FF");
        Bar.Value = 0;
        UpdateClock();
    }

    private static string LunarToday()
    {
        try
        {
            var now = DateTime.Now;
            var l = global::Lunar.Solar.FromYmdHms(now.Year, now.Month, now.Day, 12, 0, 0).Lunar;
            return $"{l.YearInGanZhi}年 {l.MonthInChinese}月{l.DayInChinese}";
        }
        catch { return ""; }
    }

    /// <summary>播一遍快闪。控制面板的「预览」按钮调它。</summary>
    public async void Play()
    {
        if (_running) return;
        _running = true;
        try
        {
            Reset();
            await Task.Delay(400);

            // ① 进度条走满，秒级倒计时
            for (var i = 0; i <= 100; i++)
            {
                var left = Math.Max(0, 45 * 60 - (int)(45 * 60 * i / 100.0));
                var m = left / 60;
                var sec = left % 60;
                EndText.Text = $"17:45 下课 · 还剩 {m} 分 {sec} 秒";
                Bar.Value = i;
                if (i >= 99)
                {
                    EndText.Foreground = Brush.Parse("#FFFF453A");
                    Bar.Foreground = Brush.Parse("#FFFF453A");
                }
                await Task.Delay(35);
            }
            await Task.Delay(500);

            // ② 天气 + 问候语
            var weathers = new (string Glyph, string Text, string Sub, string Greet)[]
            {
                (FluentIcons.WeatherSunnyRegular, "晴 6°", "", "天气不错，专心学你的"),
                (FluentIcons.WeatherDrizzleRegular, "小雨 8°", "距降水开始 8 分钟", "记得带伞，路上别跑"),
                (FluentIcons.WeatherRainRegular, "中雨 9°", "正在下雨 · 距降水结束 22 分钟", "会不会提前放学?"),
                (FluentIcons.WeatherSnowRegular, "小雪 -2°", "距降雪开始 5 分钟", "下雪了，路滑，慢点走"),
                (FluentIcons.WeatherSnowRegular, "大雪 -5°", "正在下雪 · 距降水结束 约 1 小时", "下雪了，路滑，慢点走"),
                (FluentIcons.WeatherFogRegular, "雾 -1°", "", "雾大，走路看清脚下"),
            };
            foreach (var w in weathers)
            {
                WeatherIcon.Text = w.Glyph;
                WeatherText.Text = w.Text;
                WeatherSub.Text = w.Sub;
                WeatherSub.IsVisible = !string.IsNullOrWhiteSpace(w.Sub);
                GreetText.Text = w.Greet;
                await Task.Delay(1200);
            }

            // ③ 右上角四色预警
            var colors = new (string Text, string Color)[]
            {
                ("蓝色预警 大风蓝色预警", "#FF0A84FF"),
                ("黄色预警 道路结冰黄色预警", "#FFFFD60A"),
                ("橙色预警 寒潮橙色预警", "#FFFF9F0A"),
                ("红色预警 高温红色预警", "#FFFF453A"),
            };
            foreach (var c in colors)
            {
                AlertIcon.Text = FluentIcons.AlertRegular;
                AlertIcon.Foreground = Brush.Parse(c.Color);
                AlertText.Foreground = Brush.Parse(c.Color);
                AlertText.Text = c.Text;
                AlertRow.IsVisible = true;
                await Task.Delay(1100);
                AlertRow.IsVisible = false;
                await Task.Delay(120);
            }
        }
        finally
        {
            Reset();
            _running = false;
        }
    }
}
