using System.Text.Json;
using ClassIsland.Core.Icons;

namespace ClockBoard.Services;

/// <summary>一条天气预警。</summary>
public sealed record WeatherAlert(string Title, string Level, string Type, string Detail, string Color);

/// <summary>一次天气读取结果。全部来自 CI 写的 Settings.json 缓存。</summary>
public sealed record WeatherReading(
    string Glyph,
    string Text,
    string Sub,
    string Greeting,
    IReadOnlyList<WeatherAlert> Alerts);

public static class WeatherReader
{
    /// <summary>weathercn 天气码 → 微软 Fluent 图标字形（CI 自带的 FluentIcons 字体）。</summary>
    private static string WeatherGlyph(string code) => code switch
    {
        "00" => FluentIcons.WeatherSunnyRegular,
        "01" => FluentIcons.WeatherPartlyCloudyDayRegular,
        "02" => FluentIcons.WeatherCloudyRegular,
        "03" => FluentIcons.WeatherRainShowersDayRegular,
        "04" or "05" => FluentIcons.WeatherThunderstormRegular,
        "06" => FluentIcons.WeatherRainSnowRegular,
        "07" => FluentIcons.WeatherDrizzleRegular,
        "08" or "09" or "10" or "11" or "12" => FluentIcons.WeatherRainRegular,
        "13" or "14" or "15" or "16" or "17" => FluentIcons.WeatherSnowRegular,
        "18" => FluentIcons.WeatherFogRegular,
        "19" => FluentIcons.WeatherRainSnowRegular,
        "20" or "29" or "30" or "31" => FluentIcons.WeatherDuststormRegular,
        "32" => FluentIcons.WeatherHazeRegular,
        "33" => FluentIcons.WeatherSunnyLowRegular,
        "34" => FluentIcons.WeatherCloudyRegular,
        _ => FluentIcons.TemperatureRegular,
    };

    private static readonly Dictionary<string, string> TextCn = new()
    {
        ["00"] = "晴", ["01"] = "多云", ["02"] = "阴", ["03"] = "阵雨", ["04"] = "雷阵雨",
        ["05"] = "雷阵雨伴冰雹", ["06"] = "雨夹雪", ["07"] = "小雨", ["08"] = "中雨",
        ["09"] = "大雨", ["10"] = "暴雨", ["11"] = "大暴雨", ["12"] = "特大暴雨",
        ["13"] = "阵雪", ["14"] = "小雪", ["15"] = "中雪", ["16"] = "大雪", ["17"] = "暴雪",
        ["18"] = "雾", ["19"] = "冻雨", ["20"] = "沙尘暴", ["29"] = "浮尘", ["30"] = "扬沙",
        ["31"] = "强沙尘暴", ["32"] = "霾", ["33"] = "晴间多云", ["34"] = "多云间阴",
    };

    /// <summary>预警等级 → 颜色（蓝/黄/橙/红）。</summary>
    private static string LevelColor(string? level) => level switch
    {
        null => "#FFD60A",
        var l when l.Contains("红", StringComparison.Ordinal) => "#FF453A",
        var l when l.Contains("橙", StringComparison.Ordinal) => "#FF9F0A",
        var l when l.Contains("黄", StringComparison.Ordinal) => "#FFD60A",
        var l when l.Contains("蓝", StringComparison.Ordinal) => "#0A84FF",
        _ => "#FFD60A",
    };

    /// <summary>预警类型 → 微软 Fluent 图标字形。</summary>
    public static string AlertIcon(string? type) => type switch
    {
        null => FluentIcons.AlertRegular,
        var t when t.Contains("风", StringComparison.Ordinal) => FluentIcons.WeatherSquallsRegular,
        var t when t.Contains("寒潮", StringComparison.Ordinal) || t.Contains("低温", StringComparison.Ordinal)
            => FluentIcons.WeatherSnowflakeRegular,
        var t when t.Contains("结冰", StringComparison.Ordinal) || t.Contains("道路", StringComparison.Ordinal)
            => FluentIcons.WeatherSnowflakeRegular,
        var t when t.Contains("高温", StringComparison.Ordinal) || t.Contains("热", StringComparison.Ordinal)
            => FluentIcons.TemperatureRegular,
        var t when t.Contains("雪", StringComparison.Ordinal) => FluentIcons.WeatherSnowRegular,
        var t when t.Contains("雨", StringComparison.Ordinal) => FluentIcons.WeatherRainRegular,
        var t when t.Contains("雾", StringComparison.Ordinal) => FluentIcons.WeatherFogRegular,
        var t when t.Contains("霾", StringComparison.Ordinal) => FluentIcons.WeatherHazeRegular,
        var t when t.Contains("沙尘", StringComparison.Ordinal) => FluentIcons.WeatherDuststormRegular,
        _ => FluentIcons.AlertRegular,
    };

    public static WeatherReading Read(string settingsPath)
    {
        try
        {
            if (!File.Exists(settingsPath)) return Empty();
            using var doc = JsonDocument.Parse(File.ReadAllText(settingsPath));
            var root = doc.RootElement;
            if (!TryProp(root, "LastWeatherInfo", out var lw)) return Empty();

            var code = "";
            var temp = "";
            var tempValue = double.NaN;
            var windSpeed = double.NaN;

            if (TryProp(lw, "current", out var cur))
            {
                code = (TryProp(cur, "weather", out var w) ? w.GetString() : null) ?? "";
                if (code.Length > 0) code = code.PadLeft(2, '0');
                if (TryProp(cur, "temperature", out var t) && TryProp(t, "value", out var tv))
                {
                    temp = tv.GetString() ?? "";
                    double.TryParse(temp, out tempValue);
                }
                if (TryProp(cur, "wind", out var wind)
                    && TryProp(wind, "speed", out var speed)
                    && TryProp(speed, "value", out var sv))
                    double.TryParse(sv.GetString(), out windSpeed);
            }

            var glyph = WeatherGlyph(code);
            var weatherText = string.Join(" ", new[]
            {
                TextCn.TryGetValue(code, out var cn) ? cn : null,
                temp.Length > 0 ? temp + "°" : null,
            }.Where(x => !string.IsNullOrWhiteSpace(x)));

            var sub = PrecipText(lw, code, tempValue);
            var greeting = Greeting(code, tempValue, windSpeed);

            var alerts = new List<WeatherAlert>();
            if (TryProp(lw, "alerts", out var alertsEl) && alertsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var a in alertsEl.EnumerateArray())
                {
                    var title = Str(a, "title");
                    if (string.IsNullOrWhiteSpace(title)) continue;

                    var detail = Str(a, "detail") ?? "";

                    // 内蒙古气象台会把全区预警全推，只留落到我们头上的
                    if (!InOurArea(title, detail, Str(a, "type"))) continue;

                    var level = Str(a, "level") ?? "";
                    alerts.Add(new WeatherAlert(
                        title!,
                        level,
                        Str(a, "type") ?? "",
                        detail,
                        LevelColor(level)));
                }
            }

            return new WeatherReading(glyph, weatherText, sub, greeting, alerts);
        }
        catch { return Empty(); }
    }

    private static WeatherReading Empty() => new("", "", "", "", Array.Empty<WeatherAlert>());

    /// <summary>
    /// 降水倒计时：用 CI 的 minutely 分钟级预报。
    /// value[0] 是当前这一分钟，120 项 = 未来两小时。
    /// </summary>
    private static string PrecipText(JsonElement lw, string code, double temp)
    {
        if (!TryProp(lw, "minutely", out var min) || !TryProp(min, "precipitation", out var prec)
            || !TryProp(prec, "value", out var arr) || arr.ValueKind != JsonValueKind.Array)
            return "";

        var values = new List<double>();
        foreach (var v in arr.EnumerateArray())
        {
            if (v.ValueKind == JsonValueKind.Number) values.Add(v.GetDouble());
            else if (double.TryParse(v.ToString(), out var d)) values.Add(d);
            else values.Add(0);
        }
        if (values.Count == 0) return "";

        var isSnow = temp <= 0.5 || code is "13" or "14" or "15" or "16" or "17";
        var word = isSnow ? "雪" : "雨";

        var now = values[0] > 0;
        if (now)
        {
            var end = -1;
            for (var i = 1; i < values.Count; i++)
                if (values[i] <= 0) { end = i; break; }

            if (end < 0) return $"正在下{word} · 两小时内不会停";
            return end < 60
                ? $"正在下{word} · 距降水结束 {end} 分钟"
                : $"正在下{word} · 距降水结束 约 {end / 60.0:0.#} 小时";
        }

        for (var i = 1; i < values.Count; i++)
        {
            if (values[i] <= 0) continue;
            return i < 60
                ? $"距降水开始 {i} 分钟"
                : $"距降水开始 约 {i / 60.0:0.#} 小时";
        }
        return "";
    }

    private static string Greeting(string code, double temp, double wind)
    {
        // 中雨 / 中雪：学生只关心这件事
        if (code is "08" or "15")
            return "会不会提前放学?";

        if (code is "13" or "14" or "16" or "17")
            return "下雪了，路滑，慢点走";
        if (code is "03" or "04" or "05" or "06" or "07" or "08" or "09" or "10" or "11" or "12" or "19")
            return "记得带伞，路上别跑";
        if (code is "18")
            return "雾大，走路看清脚下";
        if (code is "32" or "20" or "29" or "30" or "31")
            return "空气质量不好，少在室外待";
        if (!double.IsNaN(temp) && temp >= 32)
            return "高温，多喝水，别在太阳下站着";
        if (!double.IsNaN(temp) && temp <= -10)
            return "很冷，外套穿好，手别露外面";
        if (!double.IsNaN(wind) && wind >= 30)
            return "风大，注意保暖";
        if (code is "00" or "33")
            return "天气不错，专心学你的";

        var hour = DateTime.Now.Hour;
        var part = hour switch
        {
            < 6 => "夜深了",
            < 11 => "早上好",
            < 14 => "中午好",
            < 18 => "下午好",
            _ => "晚上好",
        };
        return part + "，今天" + (TextCn.TryGetValue(code, out var cn) ? cn : "还好");
    }

    /// <summary>
    /// 这条预警是不是我们这片（乌海市 / 乌达区）的。
    /// 内蒙古气象台会把全区各盟市的预警一起推下来，标题和正文里没有本地地名的一律丢掉。
    /// </summary>
    private static bool InOurArea(string title, string detail, string? type)
    {
        var text = title + " " + detail + " " + (type ?? "");
        return text.Contains("乌海", StringComparison.Ordinal)
               || text.Contains("乌达", StringComparison.Ordinal);
    }

    private static string? Str(JsonElement el, string name)
        => TryProp(el, name, out var p) ? p.GetString() : null;

    private static bool TryProp(JsonElement el, string name, out JsonElement value)
    {
        if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty(name, out value)) return true;
        if (el.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in el.EnumerateObject())
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = p.Value;
                    return true;
                }
        }
        value = default;
        return false;
    }
}
