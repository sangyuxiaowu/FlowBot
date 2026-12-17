using FlowBot.Core;

namespace FlowBot.App;

public sealed class FlowExecutionStartResult
{
    public FlowExecutionStartResult(bool started, string message, Task<AutomationExecutionResult>? completion)
    {
        Started = started;
        Message = message;
        Completion = completion;
    }

    public bool Started { get; }

    public string Message { get; }

    public Task<AutomationExecutionResult>? Completion { get; }
}

public sealed class FlowExecutionState
{
    public bool IsRunning { get; init; }

    public string? PlanId { get; init; }

    public string? PlanName { get; init; }

    public bool IsTriggerMonitoring { get; init; }
}

public sealed class FlowExecutionCoordinator
{
    private readonly object _syncRoot = new();
    private readonly AutomationPlanRunner _runner = new();

    private CancellationTokenSource? _currentRunSource;
    private Task<AutomationExecutionResult>? _currentRunTask;
    private string? _currentPlanId;
    private string? _currentPlanName;
    private bool _isTriggerMonitoring;

    public static FlowExecutionCoordinator Instance { get; } = new();

    public event EventHandler? StateChanged;

    public FlowExecutionState GetState()
    {
        lock (_syncRoot)
        {
            return new FlowExecutionState
            {
                IsRunning = _currentRunSource is not null,
                PlanId = _currentPlanId,
                PlanName = _currentPlanName,
                IsTriggerMonitoring = _isTriggerMonitoring
            };
        }
    }

    public IReadOnlyList<AutomationPlan> GetQuickLaunchPlans(int maxCount = 5)
    {
        return PlanStore.Load().Plans
            .Where(plan => plan.IsEnabled)
            .Take(Math.Max(0, maxCount))
            .ToList();
    }

    public FlowExecutionStartResult Start(AutomationPlan sourcePlan)
    {
        ArgumentNullException.ThrowIfNull(sourcePlan);

        if (!sourcePlan.IsEnabled)
        {
            return new FlowExecutionStartResult(false, $"流程“{sourcePlan.Name}”已禁用。", null);
        }

        var storedPlan = PlanStore.Load().Plans.FirstOrDefault(plan =>
            string.Equals(plan.Id, sourcePlan.Id, StringComparison.Ordinal));
        if (storedPlan is { IsEnabled: false })
        {
            return new FlowExecutionStartResult(false, $"流程“{storedPlan.Name}”已禁用。", null);
        }

        lock (_syncRoot)
        {
            if (_currentRunSource is not null)
            {
                var runningName = string.IsNullOrWhiteSpace(_currentPlanName) ? "当前流程" : _currentPlanName;
                return new FlowExecutionStartResult(false, $"{runningName} 正在执行，请先急停。", null);
            }

            var plan = FlowDslSerializer.Clone(sourcePlan);
            var cancellationSource = new CancellationTokenSource();
            _currentRunSource = cancellationSource;
            _currentPlanId = plan.Id;
            _currentPlanName = plan.Name;
            _isTriggerMonitoring = plan.Trigger is { Enabled: true };
            _currentRunTask = Task.Run(() => RunCoreAsync(plan, cancellationSource));
            NotifyStateChanged();
            return new FlowExecutionStartResult(true, $"已开始执行“{plan.Name}”。", _currentRunTask);
        }
    }

    public bool CancelCurrent()
    {
        lock (_syncRoot)
        {
            if (_currentRunSource is null)
            {
                return false;
            }

            _currentRunSource.Cancel();
            return true;
        }
    }

    private async Task<AutomationExecutionResult> RunCoreAsync(AutomationPlan plan, CancellationTokenSource cancellationSource)
    {
        AutomationExecutionResult result;
        try
        {
            if (plan.Trigger is { Enabled: true } trigger)
            {
                var detector = new FlowTriggerDetector(trigger);
                await FlowTriggerMonitor.RunAsync(
                    trigger.Repeat,
                    trigger.IntervalMilliseconds,
                    detector.IsMatchedAsync,
                    async token =>
                    {
                        var executionResult = await _runner.RunAsync(plan, new AndroidAutomationRuntime(), token);
                        ExecutionLogStore.Append(plan.Name, executionResult);
                        token.ThrowIfCancellationRequested();
                        if (!executionResult.Succeeded)
                        {
                            throw new InvalidOperationException(string.Join(" ", executionResult.Messages));
                        }
                    },
                    cancellationSource.Token);
                result = new AutomationExecutionResult(true, [new AutomationExecutionDetail("触发执行完成。")]);
            }
            else
            {
                result = await _runner.RunAsync(plan, new AndroidAutomationRuntime(), cancellationSource.Token);
            }
            ExecutionLogStore.Append(plan.Name, result);
        }
        catch (OperationCanceledException) when (cancellationSource.IsCancellationRequested)
        {
            result = new AutomationExecutionResult(false, [new AutomationExecutionDetail("流程监听或执行已取消。")]);
            ExecutionLogStore.Append(plan.Name, result);
        }
        catch (Exception ex)
        {
            var detail = $"编排执行失败：{ex.Message}";
            result = new AutomationExecutionResult(false, [new AutomationExecutionDetail(detail)]);
            ExecutionLogStore.Append(plan.Name, result.Succeeded, result.Details);
        }
        finally
        {
            lock (_syncRoot)
            {
                if (ReferenceEquals(_currentRunSource, cancellationSource))
                {
                    _currentRunSource.Dispose();
                    _currentRunSource = null;
                    _currentRunTask = null;
                    _currentPlanId = null;
                    _currentPlanName = null;
                    _isTriggerMonitoring = false;
                }
            }

            NotifyStateChanged();
        }

        return result;
    }

    private void NotifyStateChanged()
    {
        if (!MainThread.IsMainThread)
        {
            MainThread.BeginInvokeOnMainThread(NotifyStateChanged);
            return;
        }

        StateChanged?.Invoke(this, EventArgs.Empty);

        try
        {
            FlowBotForegroundService.Start(Android.App.Application.Context, FlowBotForegroundService.ActionRefreshNotification);
        }
        catch
        {
        }

        try
        {
            FlowBotFloatingMenu.Refresh();
        }
        catch
        {
        }
    }
}