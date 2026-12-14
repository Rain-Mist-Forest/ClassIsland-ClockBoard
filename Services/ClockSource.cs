using ClassIsland.Core.Abstractions.Services;
using ClockBoard.Models;
using Lunar;
using Microsoft.Extensions.DependencyInjection;

namespace ClockBoard.Services;

/// <summary>一帧要显示的全部数据。除时间/日期外，全部来自 ClassIsland。</summary>
public sealed record Snapshot(
    string TimeText,
    string DateText,
    string LunarText,
    string WeatherGlyph,
    string WeatherText,
    string WeatherSub,
    string Greeting,
    bool HasAlert,
    string AlertText,
    string AlertColor,
    string AlertIcon,
    bool HasQuake,
    string QuakeText,
    string QuakeStats,
    int QuakeSeconds,
    bool HasCourse,
    string CourseText,
    string EndText,
    int RemainSeconds,
    double Progress);

public sealed class ClockSource
{
    private static readonly string[] WeekCn =
        { "星期日", "星期一", "星期二", "星期三", "星期四", "星期五", "星期六" };

    private readonly IServiceProvider _sp;
    private readonly string _settingsPath;
    private readonly QuakeReader _quake;
    private readonly IExactTimeService? _exactTime;
    private readonly double _timeOffsetSeconds;

    private DateTime _cachedDate = DateTime.MinValue;
    private List<(TimeSpan Start, TimeSpan End, bool IsClass, string? Subject)> _slots = new();
    private DateTime _lastTry = DateTime.MinValue;

    public ClockSource(IServiceProvider sp, string pluginConfigFolder, ClockSettings settings)
    {
        _sp = sp;
        _quake = new QuakeReader(sp, settings);
        try { _exactTime = sp.GetService<IExactTimeService>(); } catch { _exactTime = null; }

        // 诊断：把时间来源写一行，方便确认到底用的哪个时钟
        try
        {
            var logDir = Path.Combine(Path.GetTempPath(), "ClockBoard");
            Directory.CreateDirectory(logDir);
            var src = _exactTime is null ? "system(没有 IExactTimeService)" : "exact(IExactTimeService)";
            var now = _exactTime?.GetCurrentLocalDateTime() ?? DateTime.Now;
            File.AppendAllText(Path.Combine(logDir, "time.log"),
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} 来源={src} 取值={now:yyyy-MM-dd HH:mm:ss}{Environment.NewLine}");
        }
        catch { }
        var dataDir = Path.GetFullPath(Path.Combine(pluginConfigFolder, "..", "..", ".."));
        _settingsPath = Path.Combine(dataDir, "Settings.json");
        _timeOffsetSeconds = ReadTimeOffset(_settingsPath);
    }

    /// <summary>时间以 ClassIsland 的精确时间服务为准（NTP 校时），拿不到才退回系统时间。</summary>
    private DateTime Now
    {
        get
        {
            try
            {
                if (_exactTime is not null) return _exactTime.GetCurrentLocalDateTime();
            }
            catch { }

            // 拿不到精确时间服务时，至少跟上 CI 自己设的时间偏移
            return DateTime.Now.AddSeconds(_timeOffsetSeconds);
        }
    }

    public Snapshot Read()
    {
        var now = Now;
        var weather = WeatherReader.Read(_settingsPath);
        var quake = _quake.Read(now);
        var (hasCourse, course, end, progress, remain) = ReadCourse(now);

        var first = weather.Alerts.FirstOrDefault();

        return new Snapshot(
            now.ToString("HH:mm:ss"),
            $"{now:yyyy年M月d日} {WeekCn[(int)now.DayOfWeek]}",
            ReadLunar(now),
            weather.Glyph,
            weather.Text,
            weather.Sub,
            weather.Greeting,
            first is not null,
            first is null ? "" : $"{first.Level} {first.Title}".Trim(),
            first?.Color ?? "#FFD60A",
            WeatherReader.AlertIcon(first?.Type),
            quake.Show,
            quake.Text,
            quake.Stats,
            quake.Seconds,
            hasCourse,
            course,
            end,
            remain,
            progress);
    }

    /// <summary>供接管通知判断是否有新预警。</summary>
    public IReadOnlyList<WeatherAlert> ReadAlerts() => WeatherReader.Read(_settingsPath).Alerts;

    /// <summary>CI 主色（#AARRGGBB），用作全屏通知底色。</summary>
    public string ReadPrimaryColor()
    {
        try
        {
            if (!File.Exists(_settingsPath)) return "#FFB0E6FF";
            var text = File.ReadAllText(_settingsPath);
            var i = text.IndexOf("\"PrimaryColor\"", StringComparison.OrdinalIgnoreCase);
            if (i < 0) return "#FFB0E6FF";
            var q1 = text.IndexOf('"', text.IndexOf(':', i) + 1);
            if (q1 < 0) return "#FFB0E6FF";
            var q2 = text.IndexOf('"', q1 + 1);
            if (q2 < 0) return "#FFB0E6FF";
            var raw = text.Substring(q1 + 1, q2 - q1 - 1).Trim();
            var hex = raw.TrimStart('#');
            return hex.Length switch
            {
                8 => "#FF" + hex.Substring(2),      // 丢掉原有的透明度，铺满要实色
                6 => "#FF" + hex,
                _ => "#FFB0E6FF",
            };
        }
        catch { return "#FFB0E6FF"; }
    }

    private static string ReadLunar(DateTime now)
    {
        try
        {
            var lunar = Solar.FromYmdHms(now.Year, now.Month, now.Day, 12, 0, 0).Lunar;
            return $"{lunar.YearInGanZhi}年 {lunar.MonthInChinese}月{lunar.DayInChinese}";
        }
        catch { return ""; }
    }

    /// <summary>当前正在上的科目名；课程触发用。</summary>
    public string? CurrentSubject()
    {
        EnsureSlots(Now);
        var t = DateTime.Now.TimeOfDay;
        foreach (var s in _slots)
            if (t >= s.Start && t < s.End && s.IsClass && !string.IsNullOrWhiteSpace(s.Subject))
                return s.Subject;
        return null;
    }

    private (bool, string, string, double, int) ReadCourse(DateTime now)
    {
        EnsureSlots(now);
        if (_slots.Count == 0) return (false, "", "", 0, 0);

        var t = now.TimeOfDay;
        for (var i = 0; i < _slots.Count; i++)
        {
            var s = _slots[i];
            if (t < s.Start || t >= s.End) continue;

            var total = (s.End - s.Start).TotalSeconds;
            var done = (t - s.Start).TotalSeconds;
            var p = total > 0 ? Math.Clamp(done / total, 0, 1) : 0;
            var remain = (int)Math.Round((s.End - t).TotalSeconds);

            if (s.IsClass && !string.IsNullOrWhiteSpace(s.Subject))
            {
                return (true, $"当前课程 {s.Subject}", $"{s.End:hh\\:mm} 下课 · 还剩 {Span(remain)}", p, remain);
            }

            for (var j = i + 1; j < _slots.Count; j++)
            {
                if (!_slots[j].IsClass || string.IsNullOrWhiteSpace(_slots[j].Subject)) continue;
                var nx = _slots[j];
                var toNext = (int)Math.Round((nx.Start - t).TotalSeconds);
                return (true, $"下节课程 {nx.Subject}", $"{nx.Start:hh\\:mm} 上课 · 还有 {Span(toNext)}", p, toNext);
            }
            return (false, "", "", 0, 0);
        }
        return (false, "", "", 0, 0);
    }

    /// <summary>剩余时间：1 小时 12 分 / 13 分 12 秒 / 42 秒。</summary>
    /// <summary>读 CI 设置里的时间偏移（精确时间不可用时补上，与 CI 主界面尽量一致）。</summary>
    private static double ReadTimeOffset(string settingsPath)
    {
        try
        {
            if (!File.Exists(settingsPath)) return 0;
            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(settingsPath));
            if (doc.RootElement.TryGetProperty("TimeOffsetSeconds", out var v)
                && v.ValueKind == System.Text.Json.JsonValueKind.Number)
                return v.GetDouble();
        }
        catch { }
        return 0;
    }

    private static string Span(int seconds)
    {
        if (seconds < 0) seconds = 0;
        var h = seconds / 3600;
        var m = seconds % 3600 / 60;
        var sec = seconds % 60;
        if (h > 0) return $"{h} 小时 {m} 分 {sec} 秒";
        if (m > 0) return $"{m} 分 {sec} 秒";
        return $"{sec} 秒";
    }

    private void EnsureSlots(DateTime now)
    {
        if (_cachedDate == now.Date && _slots.Count > 0) return;
        if (_cachedDate == now.Date && (now - _lastTry).TotalSeconds < 10) return;

        _lastTry = now;
        _cachedDate = now.Date;
        var fresh = new List<(TimeSpan, TimeSpan, bool, string?)>();
        try
        {
            var lessons = _sp.GetService<ILessonsService>();
            var profile = _sp.GetService<IProfileService>()?.Profile;
            if (lessons is null || profile is null) return;
            if (!lessons.IsClassPlanEnabled) return;
            if (lessons.GetClassPlanByDate(now.Date, out _) is not { TimeLayout: { } layout } plan) return;

            var classIndex = 0;
            foreach (var item in layout.Layouts)
            {
                if (item.TimeType is not (0 or 1)) continue;
                string? subject = null;
                if (item.TimeType == 0 && classIndex < plan.Classes.Count)
                {
                    var info = plan.Classes[classIndex++];
                    if (profile.Subjects.TryGetValue(info.SubjectId, out var entry)) subject = entry.Name;
                }
                fresh.Add((item.StartTime, item.EndTime, item.TimeType == 0, subject));
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[ClockBoard] 读取课表失败: {ex}");
        }
        if (fresh.Count > 0) _slots = fresh;
    }
}
