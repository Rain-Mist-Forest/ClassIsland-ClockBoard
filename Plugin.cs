using ClassIsland.Core.Abstractions;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Extensions.Registry;
using ClockBoard.Models;
using ClockBoard.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ClockBoard;

[PluginEntrance]
public class Plugin : PluginBase
{
    /// <summary>设置单例；控制面板与课程触发共用同一份对象。</summary>
    public static ClockSettings Settings { get; private set; } = new();

    /// <summary>看板窗口的宿主；控制面板靠它打开/最小化/关闭。</summary>
    public static ClockHost? Host { get; private set; }

    /// <summary>运行期服务容器；控制面板用它读课表科目。</summary>
    public static IServiceProvider? Services { get; private set; }

    public override void Initialize(HostBuilderContext context, IServiceCollection services)
    {
        var folder = PluginConfigFolder;
        Settings = ClockSettings.Load(folder);

        services.AddSingleton(Settings);
        services.AddSingleton(sp => new ClockSource(sp, folder, sp.GetRequiredService<ClockSettings>()));
        services.AddSingleton(sp =>
        {
            Services = sp;
            var host = new ClockHost(sp.GetRequiredService<ClockSource>());
            Host = host;
            return host;
        });
        services.AddSingleton<TrayEntry>();
        services.AddHostedService(sp => sp.GetRequiredService<TrayEntry>());
        services.AddHostedService<AutoTriggerService>();
        services.AddSettingsPage<Settings.SettingsPage>();
    }
}
