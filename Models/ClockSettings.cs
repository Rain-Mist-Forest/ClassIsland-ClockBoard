using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClockBoard.Models;

/// <summary>插件设置，存在插件配置目录的 Settings.json。</summary>
public sealed class ClockSettings
{
    [JsonPropertyName("autoOpenOnCourse")]
    public bool AutoOpenOnCourse { get; set; } = false;

    /// <summary>触发看板的课程名（精确匹配）。</summary>
    [JsonPropertyName("targetCourses")]
    public List<string> TargetCourses { get; set; } = new() { "晚自习" };

    /// <summary>命中课程后等待多少秒再打开，避开刚打铃时的操作。</summary>
    [JsonPropertyName("triggerDelaySeconds")]
    public int TriggerDelaySeconds { get; set; } = 5;

    // ===== 各组件纵向位置（占窗口高度的百分比，正数向下）=====
    [JsonPropertyName("clockShift")]
    public double ClockShift { get; set; } = 0;

    [JsonPropertyName("dateShift")]
    public double DateShift { get; set; } = 0;

    [JsonPropertyName("weatherShift")]
    public double WeatherShift { get; set; } = 0;

    [JsonPropertyName("courseShift")]
    public double CourseShift { get; set; } = 0;

    /// <summary>进度条纵向位置（占窗口高度百分比），和课程文字分开调。</summary>
    [JsonPropertyName("barShift")]
    public double BarShift { get; set; } = 0;

    /// <summary>问候语纵向位置（占窗口高度百分比）。</summary>
    [JsonPropertyName("greetingShift")]
    public double GreetingShift { get; set; } = 0;

    /// <summary>本地经纬度，用于算地震烈度。默认内蒙古乌海市。</summary>
    [JsonPropertyName("myLatitude")]
    public double MyLatitude { get; set; } = 39.6690;

    [JsonPropertyName("myLongitude")]
    public double MyLongitude { get; set; } = 106.8250;

    /// <summary>看板运行时是否把系统音量压下去（考试/晚自习用）。</summary>
    [JsonPropertyName("lowerVolumeWhenRunning")]
    public bool LowerVolumeWhenRunning { get; set; } = true;

    /// <summary>压到多少（百分比）。关闭看板时还原原值。</summary>
    [JsonPropertyName("runVolumePercent")]
    public int RunVolumePercent { get; set; } = 5;

    /// <summary>在 ClassIsland 托盘菜单里显示「大屏看板」入口。</summary>
    [JsonPropertyName("showInTray")]
    public bool ShowInTray { get; set; } = true;

    // ===== 字号（像素）=====
    [JsonPropertyName("dateFontSize")]
    public double DateFontSize { get; set; } = 34;

    [JsonPropertyName("weatherFontSize")]
    public double WeatherFontSize { get; set; } = 30;

    [JsonPropertyName("courseFontSize")]
    public double CourseFontSize { get; set; } = 48;

    [JsonIgnore]
    public string Path { get; set; } = "";

    public static ClockSettings Load(string folder)
    {
        var path = System.IO.Path.Combine(folder, "Settings.json");
        ClockSettings s;
        try
        {
            s = File.Exists(path)
                ? JsonSerializer.Deserialize<ClockSettings>(File.ReadAllText(path)) ?? new ClockSettings()
                : new ClockSettings();
        }
        catch { s = new ClockSettings(); }
        s.Path = path;
        return s;
    }

    public void Save()
    {
        try
        {
            var dir = System.IO.Path.GetDirectoryName(Path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(Path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[ClockBoard] 保存设置失败: {ex}");
        }
    }

    public bool Matches(string? subject)
        => !string.IsNullOrWhiteSpace(subject)
           && TargetCourses.Any(t => string.Equals(t.Trim(), subject.Trim(), StringComparison.OrdinalIgnoreCase));
}
