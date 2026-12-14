using System.Collections;
using System.Globalization;
using System.Reflection;
using ClassIsland.Core.Abstractions.Services;
using ClockBoard.Models;
using Microsoft.Extensions.DependencyInjection;

namespace ClockBoard.Services;

/// <summary>
/// 读「地震预警」插件（denglihong.EarthquakeWarning）的实时状态。
/// 数值以插件为准：距离/烈度优先用插件自己的计算器（反射调用），算不出来再用经验公式兜底。
/// 对方没装或结构变了，这里安静返回「不显示」，不影响看板其它部分。
/// </summary>
public sealed class QuakeReader
{
    private const string ProviderGuid = "B27C0AF3-C917-44DE-A61D-8010C3F3FB92";
    private const string ProviderTypeName = "EarthquakeNotificationProvider";
    private const string CalculatorTypeName = "EarthquakeWarning.Calculators.HuaniaEarthQuakeCalculator";

    private static readonly string[] IntensityCn =
    {
        "0", "Ⅰ", "Ⅱ", "Ⅲ", "Ⅳ", "Ⅴ", "Ⅵ", "Ⅶ", "Ⅷ", "Ⅸ", "Ⅹ", "Ⅺ", "Ⅻ"
    };

    private readonly IServiceProvider _sp;
    private readonly ClockSettings _settings;

    public QuakeReader(IServiceProvider sp, ClockSettings settings)
    {
        _sp = sp;
        _settings = settings;
    }

    /// <summary>返回 (是否显示, 文本)。发震时刻在最近 3 分钟内才算正在预警。</summary>
    public (bool Show, string Text, string Stats, int Seconds) Read(DateTime now)
    {
        try
        {
            var settings = FindSettings();
            if (settings is null) return (false, "", "", 0);

            var info = GetProp(settings, "EarthquakeInfo");
            if (info is null) return (false, "", "", 0);

            var place = GetProp(info, "PlaceName") as string;
            if (string.IsNullOrWhiteSpace(place)) return (false, "", "", 0);

            var magnitude = GetDouble(info, "Magnitude") ?? 0;
            // 阈值 4.5：小的别再吓人
            if (magnitude < 4.5) return (false, "", "", 0);

            if (!IsRecent(GetProp(info, "ShockTime") as string, now, TimeSpan.FromMinutes(3)))
                return (false, "", "", 0);

            var depth = GetDouble(info, "Depth");
            var qLat = GetDouble(info, "Latitude");
            var qLon = GetDouble(info, "Longitude");

            // 烈度：以插件计算器为准
            double? distance = null, intensity = null;
            if (qLat is not null && qLon is not null)
            {
                var calc = settings.GetType().Assembly.GetType(CalculatorTypeName);
                distance = CallStatic(calc, "GetDistance",
                    _settings.MyLatitude, _settings.MyLongitude, qLat.Value, qLon.Value)
                    ?? Haversine(_settings.MyLatitude, _settings.MyLongitude, qLat.Value, qLon.Value);
                intensity = CallStatic(calc, "GetIntensity", magnitude, distance.Value)
                    ?? FallbackIntensity(magnitude, distance.Value);
            }

            var dist = distance ?? 0;
            var stats = $"M{magnitude:0.0} · 烈度 {(intensity is null ? "--" : Math.Clamp((int)Math.Round(intensity.Value), 0, 12).ToString())} · 震中距 {dist:0} km · 震源深 {(depth ?? 0):0} km";
            var seconds = (int)Math.Max(0, Math.Round(Math.Sqrt(dist * dist + (depth ?? 0) * (depth ?? 0)) / 3.5));

            var parts = new List<string> { "地震预警", place, $"M{magnitude:0.0}" };

            if (intensity is not null)
            {
                var level = (int)Math.Round(intensity.Value);
                level = Math.Clamp(level, 0, 12);
                parts.Add($"烈度 {level}");
            }
            if (depth is > 0) parts.Add($"深 {depth:0} km");

            return (true, string.Join("　", parts), stats, seconds);
        }
        catch { return (false, "", "", 0); }
    }

    private static bool IsRecent(string? shockText, DateTime now, TimeSpan window)
    {
        if (string.IsNullOrWhiteSpace(shockText)) return false;
        if (!DateTime.TryParse(shockText, CultureInfo.CurrentCulture, DateTimeStyles.None, out var t)
            && !DateTime.TryParse(shockText, CultureInfo.InvariantCulture, DateTimeStyles.None, out t))
            return false;
        return Math.Abs((now - t).TotalSeconds) <= window.TotalSeconds;
    }

    private object? FindSettings()
    {
        var host = _sp.GetService<INotificationHostService>();
        if (host is null) return null;

        var prop = host.GetType().GetProperty("NotificationProviders",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (prop?.GetValue(host) is not IEnumerable providers) return null;

        foreach (var item in providers)
        {
            var provider = GetProp(item, "ProviderInstance");
            if (provider is null) continue;

            var guid = GetProp(provider, "ProviderGuid")?.ToString();
            var hit = string.Equals(guid, ProviderGuid, StringComparison.OrdinalIgnoreCase)
                      || provider.GetType().Name == ProviderTypeName;
            if (!hit) continue;

            return GetProp(provider, "Settings") ?? GetProp(provider, "SettingsInternal", false);
        }
        return null;
    }

    private static double? CallStatic(Type? type, string method, params double[] args)
    {
        if (type is null) return null;
        try
        {
            var mi = type.GetMethod(method, BindingFlags.Public | BindingFlags.Static);
            if (mi is null) return null;
            var ps = mi.GetParameters();
            if (ps.Length != args.Length) return null;
            var converted = new object[args.Length];
            for (var i = 0; i < args.Length; i++)
                converted[i] = Convert.ChangeType(args[i], ps[i].ParameterType);
            var result = mi.Invoke(null, converted);
            return result is null ? null : Convert.ToDouble(result);
        }
        catch { return null; }
    }

    private static object? GetProp(object? target, string name, bool isPublic = true)
    {
        if (target is null) return null;
        var flags = BindingFlags.Instance | BindingFlags.Public
                    | (isPublic ? BindingFlags.Default : BindingFlags.NonPublic);
        return target.GetType().GetProperty(name, flags)?.GetValue(target);
    }

    private static double? GetDouble(object? target, string name)
    {
        var v = GetProp(target, name);
        return v is null ? null : Convert.ToDouble(v);
    }

    private static double Haversine(double lat1, double lon1, double lat2, double lon2)
    {
        const double earthRadius = 6371.0;
        var radLat1 = Math.PI / 180 * lat1;
        var radLng1 = Math.PI / 180 * lon1;
        var radLat2 = Math.PI / 180 * lat2;
        var radLng2 = Math.PI / 180 * lon2;
        var a = radLat1 - radLat2;
        var b = radLng1 - radLng2;
        return 2 * Math.Asin(Math.Sqrt(Math.Pow(Math.Sin(a / 2), 2) +
                                       Math.Cos(radLat1) * Math.Cos(radLat2) * Math.Pow(Math.Sin(b / 2), 2)))
               * earthRadius;
    }

    private static double FallbackIntensity(double magnitude, double distance)
    {
        var value = magnitude * 1.363 + 2.941 - Math.Log(distance + 7.0) * 1.494;
        return value < 0 ? 0 : value;
    }
}
