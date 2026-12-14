using Avalonia.Controls;
using Avalonia.Interactivity;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Enums.SettingsWindow;

namespace ClockBoard.Settings;

[SettingsPageInfo("com.vespermist.clockboard.settings", "大屏看板", SettingsPageCategory.External)]
public partial class SettingsPage : SettingsPageBase
{
    private bool _ready;

    public SettingsPage()
    {
        InitializeComponent();
        AutoOpenSwitch.IsChecked = Plugin.Settings.AutoOpenOnCourse;
        TrayBox.IsChecked = Plugin.Settings.ShowInTray;
        DelayBox.Value = Math.Clamp(Plugin.Settings.TriggerDelaySeconds, 0, 300);
        LoadSubjects();
        LoadLayout();
        _ready = true;
    }

    // ===== 版面位置 =====

    private void LoadLayout()
    {
        var s = Plugin.Settings;
        ClockSlider.Value = s.ClockShift;
        DateSlider.Value = s.DateShift;
        WeatherSlider.Value = s.WeatherShift;
        CourseSlider.Value = s.CourseShift;
        BarSlider.Value = s.BarShift;
        GreetSlider.Value = s.GreetingShift;
        DateFontSlider.Value = s.DateFontSize;
        WeatherFontSlider.Value = s.WeatherFontSize;
        CourseFontSlider.Value = s.CourseFontSize;
        UpdateLayoutLabels();
    }

    private void UpdateLayoutLabels()
    {
        ClockValue.Text = $"{ClockSlider.Value:+0;-0;0}%";
        DateValue.Text = $"{DateSlider.Value:+0;-0;0}%";
        WeatherValue.Text = $"{WeatherSlider.Value:+0;-0;0}%";
        CourseValue.Text = $"{CourseSlider.Value:+0;-0;0}%";
        BarValue.Text = $"{BarSlider.Value:+0;-0;0}%";
        GreetValue.Text = $"{GreetSlider.Value:+0;-0;0}%";
        DateFontValue.Text = $"{DateFontSlider.Value:0}px";
        WeatherFontValue.Text = $"{WeatherFontSlider.Value:0}px";
        CourseFontValue.Text = $"{CourseFontSlider.Value:0}px";
    }

    private void Shift_Changed(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (!_ready) return;
        var s = Plugin.Settings;
        s.ClockShift = ClockSlider.Value;
        s.DateShift = DateSlider.Value;
        s.WeatherShift = WeatherSlider.Value;
        s.CourseShift = CourseSlider.Value;
        s.BarShift = BarSlider.Value;
        s.DateFontSize = DateFontSlider.Value;
        s.WeatherFontSize = WeatherFontSlider.Value;
        s.CourseFontSize = CourseFontSlider.Value;
        UpdateLayoutLabels();
        Plugin.Host?.RefreshLayout();
    }

    private void ResetLayout_Click(object? sender, RoutedEventArgs e)
    {
        _ready = false;
        ClockSlider.Value = 0;
        DateSlider.Value = 0;
        WeatherSlider.Value = 0;
        CourseSlider.Value = 0;
        BarSlider.Value = 0;
        GreetSlider.Value = 0;
        _ready = true;
        Shift_Changed(null, null!);
    }

    // ===== 触发课程 =====

    /// <summary>从 ClassIsland 课表科目生成勾选框；已保存但课表里没有的名字也保留。</summary>
    private void LoadSubjects()
    {
        SubjectPanel.Children.Clear();

        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (Plugin.Services?.GetService(typeof(IProfileService)) is IProfileService ps
                && ps.Profile is { } profile)
            {
                foreach (var subject in profile.Subjects.Values)
                    if (!string.IsNullOrWhiteSpace(subject.Name))
                        names.Add(subject.Name);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[ClockBoard] 读取科目失败: {ex}");
        }

        foreach (var saved in Plugin.Settings.TargetCourses)
            if (!string.IsNullOrWhiteSpace(saved)) names.Add(saved.Trim());

        foreach (var name in names)
        {
            var box = new CheckBox
            {
                Content = name,
                IsChecked = Plugin.Settings.TargetCourses
                    .Any(t => string.Equals(t.Trim(), name, StringComparison.OrdinalIgnoreCase)),
            };
            box.Classes.Add("subj");
            SubjectPanel.Children.Add(box);
        }

        EmptyHint.IsVisible = names.Count == 0;
    }

    private void Open_Click(object? sender, RoutedEventArgs e) => Plugin.Host?.Show();

    private void Minimize_Click(object? sender, RoutedEventArgs e) => Plugin.Host?.Minimize();

    private void Close_Click(object? sender, RoutedEventArgs e) => Plugin.Host?.Hide();

    private void Demo_Click(object? sender, RoutedEventArgs e) => Plugin.Host?.PlayDemo();

    private void PreviewPlay_Click(object? sender, RoutedEventArgs e) => PreviewHost.Play();

    private void PreviewReset_Click(object? sender, RoutedEventArgs e) => PreviewHost.Reset();

    /// <summary>托盘入口开关：立刻生效并落盘。</summary>
    private void Tray_Click(object? sender, RoutedEventArgs e)
    {
        var show = TrayBox.IsChecked == true;
        Plugin.Settings.ShowInTray = show;
        Plugin.Settings.Save();

        if (Plugin.Services?.GetService(typeof(ClockBoard.Services.TrayEntry))
            is ClockBoard.Services.TrayEntry tray)
            tray.Apply(show);
    }

    private void Refresh_Click(object? sender, RoutedEventArgs e) => LoadSubjects();

    private void All_Click(object? sender, RoutedEventArgs e) => SetAll(true);

    private void None_Click(object? sender, RoutedEventArgs e) => SetAll(false);

    private void SetAll(bool value)
    {
        foreach (var child in SubjectPanel.Children)
            if (child is CheckBox box) box.IsChecked = value;
    }

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        var s = Plugin.Settings;
        s.AutoOpenOnCourse = AutoOpenSwitch.IsChecked == true;
        s.TriggerDelaySeconds = (int)Math.Clamp(DelayBox.Value ?? 5, 0, 300);
        s.ClockShift = ClockSlider.Value;
        s.DateShift = DateSlider.Value;
        s.WeatherShift = WeatherSlider.Value;
        s.CourseShift = CourseSlider.Value;
        s.BarShift = BarSlider.Value;
        s.GreetingShift = GreetSlider.Value;
        s.DateFontSize = DateFontSlider.Value;
        s.WeatherFontSize = WeatherFontSlider.Value;
        s.CourseFontSize = CourseFontSlider.Value;
        s.TargetCourses = SubjectPanel.Children
            .OfType<CheckBox>()
            .Where(b => b.IsChecked == true && b.Content is string)
            .Select(b => ((string)b.Content!).Trim())
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        s.Save();
        StatusText.Text = $"已保存 · {DateTime.Now:HH:mm:ss}";
    }
}
