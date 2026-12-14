using ClockBoard.Models;
using Microsoft.Extensions.Hosting;

namespace ClockBoard.Services;

/// <summary>
/// 课程触发：上课科目命中目标列表，等待设定秒数后打开看板；那节课结束关掉。
/// 延时是为了不在打铃的一瞬间弹出来。
/// </summary>
public sealed class AutoTriggerService : BackgroundService
{
    private readonly ClockSettings _settings;
    private readonly ClockSource _source;
    private readonly ClockHost _host;

    public AutoTriggerService(ClockSettings settings, ClockSource source, ClockHost host)
    {
        _settings = settings;
        _source = source;
        _host = host;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        string? openedFor = null;
        string? pendingFor = null;
        DateTime pendingSince = DateTime.MinValue;

        while (!stoppingToken.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken); }
            catch (OperationCanceledException) { return; }

            try
            {
                if (!_settings.AutoOpenOnCourse)
                {
                    if (openedFor is not null) { _host.Hide(); openedFor = null; }
                    pendingFor = null;
                    continue;
                }

                var subject = _source.CurrentSubject();

                if (_settings.Matches(subject))
                {
                    if (openedFor == subject) continue;      // 已经为这节开过了

                    if (pendingFor != subject)
                    {
                        pendingFor = subject;                // 刚开始命中，起延时
                        pendingSince = DateTime.Now;
                        continue;
                    }

                    var delay = Math.Clamp(_settings.TriggerDelaySeconds, 0, 300);
                    if ((DateTime.Now - pendingSince).TotalSeconds >= delay)
                    {
                        _host.Show();
                        openedFor = subject;
                        pendingFor = null;
                    }
                }
                else
                {
                    pendingFor = null;
                    if (openedFor is not null)
                    {
                        _host.Dismiss();     // 下课：淡出退场，不硬切
                        openedFor = null;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ClockBoard] 课程触发出错: {ex}");
            }
        }
    }
}
