using System.ComponentModel;
using System.Runtime.CompilerServices;
using ClockBoard.Services;

namespace ClockBoard.ViewModels;

public sealed class ClockViewModel : INotifyPropertyChanged
{
    private readonly ClockSource _source;

    public ClockViewModel(ClockSource source)
    {
        _source = source;
        Tick();
    }

    private string _timeText = "";
    public string TimeText { get => _timeText; private set => Set(ref _timeText, value); }

    private string _dateText = "";
    public string DateText { get => _dateText; private set => Set(ref _dateText, value); }

    private string _lunarText = "";
    public string LunarText { get => _lunarText; private set => Set(ref _lunarText, value); }

    private string _weatherGlyph = "";
    public string WeatherGlyph { get => _weatherGlyph; private set => Set(ref _weatherGlyph, value); }

    private string _weatherText = "";
    public string WeatherText { get => _weatherText; private set => Set(ref _weatherText, value); }

    private string _weatherSub = "";
    public string WeatherSub { get => _weatherSub; private set { Set(ref _weatherSub, value); OnPropertyChanged(nameof(HasSub)); } }
    public bool HasSub => !string.IsNullOrWhiteSpace(WeatherSub);

    private string _greeting = "";
    public string Greeting { get => _greeting; private set { Set(ref _greeting, value); OnPropertyChanged(nameof(HasGreeting)); } }
    public bool HasGreeting => !string.IsNullOrWhiteSpace(Greeting);

    private bool _hasAlert;
    public bool HasAlert { get => _hasAlert; private set => Set(ref _hasAlert, value); }

    private string _alertText = "";
    public string AlertText { get => _alertText; private set => Set(ref _alertText, value); }

    private string _alertColor = "#FFD60A";
    public string AlertColor { get => _alertColor; private set => Set(ref _alertColor, value); }

    private string _alertIcon = "";
    public string AlertIcon { get => _alertIcon; private set => Set(ref _alertIcon, value); }

    private bool _hasQuake;
    public bool HasQuake { get => _hasQuake; private set => Set(ref _hasQuake, value); }

    private string _quakeText = "";
    public string QuakeText { get => _quakeText; private set => Set(ref _quakeText, value); }

    private bool _hasCourse;
    public bool HasCourse { get => _hasCourse; private set => Set(ref _hasCourse, value); }

    private string _courseText = "";
    public string CourseText { get => _courseText; private set => Set(ref _courseText, value); }

    private string _endText = "";
    public string EndText { get => _endText; private set => Set(ref _endText, value); }

    private bool _nearEnd;
    public bool NearEnd { get => _nearEnd; private set => Set(ref _nearEnd, value); }

    /// <summary>最后几分钟：下课时间与进度条一起转红，远距离也能注意到。</summary>
    public string EndColor => NearEnd ? "#FFFF453A" : "#FF8E8E93";
    public string BarColor => NearEnd ? "#FFFF453A" : "#FF0A84FF";

    private double _progressPercent;
    public double ProgressPercent { get => _progressPercent; private set => Set(ref _progressPercent, value); }

    public void Tick()
    {
        if (DemoMode) return;      // 演示中由脚本接管显示
        var s = _source.Read();
        TimeText = s.TimeText;
        DateText = s.DateText;
        LunarText = s.LunarText;
        WeatherGlyph = s.WeatherGlyph;
        WeatherText = s.WeatherText;
        WeatherSub = s.WeatherSub;
        Greeting = s.Greeting;
        HasAlert = s.HasAlert;
        AlertText = s.AlertText;
        AlertColor = s.AlertColor;
        AlertIcon = s.AlertIcon;
        HasQuake = s.HasQuake;
        QuakeText = s.QuakeText;
        HasCourse = s.HasCourse;
        CourseText = s.CourseText;
        EndText = s.EndText;
        NearEnd = s.HasCourse && s.RemainSeconds <= 60;   // 最后一分钟转红
        OnPropertyChanged(nameof(EndColor));
        OnPropertyChanged(nameof(BarColor));
        ProgressPercent = Math.Clamp(s.Progress, 0, 1) * 100;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    // ===== 演示模式：控制面板的「快闪」用，接管画面不让实时数据冲掉 =====
    public bool DemoMode { get; set; }

    public void DemoCourse(bool has, string course, string end, double progress)
    {
        HasCourse = has;
        CourseText = course;
        EndText = end;
        ProgressPercent = Math.Clamp(progress, 0, 100);
        NearEnd = has && progress >= 99;
        OnPropertyChanged(nameof(EndColor));
        OnPropertyChanged(nameof(BarColor));
    }

    public void DemoAlert(bool has, string text, string color, string icon)
    {
        HasAlert = has;
        AlertText = text;
        AlertColor = color;
        AlertIcon = icon;
    }

    public void DemoWeather(string glyph, string text, string sub, string greeting)
    {
        WeatherGlyph = glyph;
        WeatherText = text;
        WeatherSub = sub;
        Greeting = greeting;
    }

    private void OnPropertyChanged(string name)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        OnPropertyChanged(name!);
    }
}
