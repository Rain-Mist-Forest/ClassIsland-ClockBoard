using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Services;
using ClockBoard.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ClockBoard.Services;

/// <summary>
/// ClassIsland 托盘菜单里的「进入时钟模式」入口。
/// 按原版插件的做法：拿 MainTaskBarIcon.Menu，往 Items 里塞 NativeMenuItem，
/// 并且 2 秒重试一次——CI 会在启动过程中重建这个菜单，只在第一次注册会丢。
/// </summary>
public sealed class TrayEntry : IHostedService
{
    private readonly IServiceProvider _sp;
    private readonly ClockSettings _settings;

    private NativeMenuItem? _item;
    private NativeMenu? _menu;
    private TrayIcon? _icon;
    private DispatcherTimer? _retry;
    private bool _stopped;
    private bool _logged;

    public TrayEntry(IServiceProvider sp, ClockSettings settings)
    {
        _sp = sp;
        _settings = settings;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_stopped || cancellationToken.IsCancellationRequested) return;
            _stopped = false;
            _retry ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _retry.Tick -= OnRetry;
            _retry.Tick += OnRetry;
            _retry.Start();
            EnsureRegistered();
        });
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        Dispatcher.UIThread.Post(() =>
        {
            _stopped = true;
            if (_retry is not null) { _retry.Stop(); _retry.Tick -= OnRetry; _retry = null; }
            Detach();
            if (_icon is not null) _icon.PropertyChanged -= OnIconChanged;
            _icon = null;
        });
        return Task.CompletedTask;
    }

    /// <summary>设置页切换开关时调用。</summary>
    public void Apply(bool show)
    {
        _settings.ShowInTray = show;
        Dispatcher.UIThread.Post(EnsureRegistered);
    }

    private void OnRetry(object? sender, EventArgs e) => EnsureRegistered();

    private void OnIconChanged(object? sender, Avalonia.AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == TrayIcon.MenuProperty) EnsureRegistered();
    }

    private void OnMenuNeedsUpdate(object? sender, EventArgs e) => EnsureRegistered();

    private void Detach()
    {
        if (_menu is null) return;
        _menu.NeedsUpdate -= OnMenuNeedsUpdate;
        if (_item is not null) _menu.Items.Remove(_item);
        _menu = null;
    }

    private void EnsureRegistered()
    {
        if (_stopped) return;
        try
        {
            var icon = _sp.GetService<ITaskBarIconService>()?.MainTaskBarIcon;
            if (!ReferenceEquals(icon, _icon))
            {
                if (_icon is not null) _icon.PropertyChanged -= OnIconChanged;
                _icon = icon;
                if (_icon is not null) _icon.PropertyChanged += OnIconChanged;
            }

            var current = _icon?.Menu;
            if (!ReferenceEquals(current, _menu))
            {
                Detach();
                _menu = current;
                if (_menu is not null) _menu.NeedsUpdate += OnMenuNeedsUpdate;
            }

            if (_menu is null) { Log("menu=null"); return; }

            if (!_settings.ShowInTray)
            {
                if (_item is not null) _menu.Items.Remove(_item);
                return;
            }

            _item ??= new NativeMenuItem
            {
                Header = "进入时钟模式",
            };
            _item.Click -= OnItemClick;
            _item.Click += OnItemClick;

            if (!_menu.Items.Contains(_item)) _menu.Items.Add(_item);

            if (!_logged && _menu.Items.Contains(_item))
            {
                _logged = true;
                Log($"added, items={_menu.Items.Count}");
            }
        }
        catch (Exception ex)
        {
            Log("err: " + ex.Message);
        }
    }

    private void OnItemClick(object? sender, EventArgs e) => Plugin.Host?.Show();

    /// <summary>写一行诊断到插件配置目录，方便排查注册失败。</summary>
    private void Log(string message)
    {
        try
        {
            var dir = Path.Combine(Path.GetTempPath(), "ClockBoard");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "tray.log"),
                $"{DateTime.Now:HH:mm:ss} {message}{Environment.NewLine}");
        }
        catch { }
    }
}
