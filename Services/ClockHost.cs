using Avalonia.Threading;
using ClockBoard.Services;
using ClockBoard.Views;

namespace ClockBoard.Services;

/// <summary>
/// 管着唯一一个看板窗口。手动打开、课程触发、最小化、关闭都走这里，
/// 保证任何时候只有一个窗口。
/// </summary>
public sealed class ClockHost
{
    private readonly ClockSource _source;
    private ClockWindow? _window;

    public ClockHost(ClockSource source) => _source = source;

    public bool IsOpen => _window is { IsVisible: true };

    public void Show()
    {
        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                if (_window is { IsVisible: true })
                {
                    _window.WindowState = Avalonia.Controls.WindowState.FullScreen;
                    _window.Activate();
                    return;
                }
                _window = new ClockWindow(_source);
                _window.Closed += (_, _) => _window = null;
                _window.Show();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ClockBoard] 打开失败: {ex}");
            }
        });
    }

    public void Hide()
    {
        Dispatcher.UIThread.Post(() =>
        {
            try { _window?.Close(); } catch { }
            _window = null;
        });
    }

    /// <summary>下课退场：带淡出动画地关掉看板。</summary>
    public void Dismiss()
    {
        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                if (_window is null) return;
                var w = _window;
                _window = null;
                w.DismissAnimated();
            }
            catch { }
        });
    }

    public void Minimize()
    {
        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                if (_window is not null)
                    _window.WindowState = Avalonia.Controls.WindowState.Minimized;
            }
            catch { }
        });
    }

    /// <summary>设置页拖动位置滑条时实时生效。</summary>
    public void RefreshLayout()
    {
        Dispatcher.UIThread.Post(() =>
        {
            try { _window?.ApplyLayout(); } catch { }
        });
    }

    /// <summary>控制面板的「快闪演示」：没开看板就先打开，再播。</summary>
    public void PlayDemo()
    {
        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                if (_window is null)
                {
                    _window = new ClockWindow(_source);
                    _window.Closed += (_, _) => _window = null;
                    _window.Show();
                }
                _window.PlayDemo();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ClockBoard] 演示失败: {ex.Message}");
            }
        });
    }
}
