using System.Diagnostics;

namespace FlowBot.Core;

public interface IAutomationRuntime
{
    Task<string> GetTextInRegionAsync(ScreenRegion region, TextRecognitionMode recognitionMode, CancellationToken cancellationToken);

    Task<IReadOnlyList<OcrTextCandidate>> DetectTextCandidatesAsync(ScreenRegion region, TextRecognitionMode recognitionMode, bool useDetection, CancellationToken cancellationToken);

    Task SwipeAsync(int startX, int startY, int endX, int endY, int durationMilliseconds, CancellationToken cancellationToken);

    Task TapAsync(int x, int y, CancellationToken cancellationToken);

    Task<FindAndTapResult> FindAndTapAsync(ScreenRegion region, TextRecognitionMode recognitionMode, string? className, string? text, int timeoutMilliseconds, CancellationToken cancellationToken);

    Task DelayAsync(int durationMilliseconds, CancellationToken cancellationToken);

    Task PlayToneAsync(int durationMilliseconds, bool useSystemTone, ToneKind toneKind, CancellationToken cancellationToken);

    Task VibrateAsync(VibrationPattern pattern, int durationMilliseconds, CancellationToken cancellationToken);

    Task LaunchAppAsync(string packageName, string? action, string? dataUri, CancellationToken cancellationToken);

    Task SendSystemKeyAsync(SystemKeyKind systemKeyKind, CancellationToken cancellationToken);

    Task SetMediaMutedAsync(bool muted, CancellationToken cancellationToken);
}

public interface IAutomationRuntimeDiagnostics
{
    string? LastTextRecognitionBackend { get; }

    string? LastRecognitionSnapshotPath { get; }
}

public sealed class AutomationPlanRunner
{
    public async Task<AutomationExecutionResult> RunAsync(AutomationPlan plan, IAutomationRuntime runtime, CancellationToken cancellationToken = default)
    {
        var details = new List<AutomationExecutionDetail>();
        var context = new ExecutionContext();
        var succeeded = false;

        try
        {
            AddDetail(details, $"开始执行流程：{plan.Name}，主流程共 {plan.Steps.Count} 步。");
            await ExecuteStepsAsync(plan, plan.Steps, runtime, context, details, cancellationToken, "主流程");
            AddDetail(details, "流程执行完成。");
            succeeded = true;
        }
        catch (OperationCanceledException)
        {
            AddDetail(details, "流程执行已取消。");
        }
        catch (Exception ex)
        {
            AddDetail(details, $"流程执行失败：{ex.Message}");
        }

        try
        {
            await runtime.SetMediaMutedAsync(false, CancellationToken.None);
        }
        catch (Exception ex)
        {
            AddDetail(details, $"恢复媒体音量失败：{ex.Message}");
            succeeded = false;
        }

        return new AutomationExecutionResult(succeeded, details);
    }

    private async Task ExecuteStepsAsync(
        AutomationPlan plan,
        IReadOnlyList<AutomationStep> steps,
        IAutomationRuntime runtime,
        ExecutionContext context,
        ICollection<AutomationExecutionDetail> details,
        CancellationToken cancellationToken,
        string scope)
    {
        for (var index = 0; index < steps.Count; index++)
        {
            var step = steps[index];
            cancellationToken.ThrowIfCancellationRequested();
            AddDetail(details, $"进入{scope}第 {index + 1}/{steps.Count} 步：[{step.Name}] {AutomationDisplayNames.ToDisplayName(step.Kind)}。");

            switch (step.Kind)
            {
                case AutomationStepKind.TextCondition:
                    var textCheck = await CheckTextAsync(step, runtime, cancellationToken);
                    AddDetail(details, $"[{step.Name}] 条件判断：{BuildTextCheckSummary(textCheck)}", GetRecognitionSnapshotPath(runtime));
                    await ExecuteStepsAsync(
                        plan,
                        textCheck.Matched ? step.WhenMatched : step.WhenNotMatched,
                        runtime,
                        context,
                        details,
                        cancellationToken,
                        $"{scope} > [{step.Name}] > {(textCheck.Matched ? "命中时" : "未命中时")}");
                    break;

                case AutomationStepKind.RepeatUntilText:
                    await ExecuteRepeatUntilTextAsync(plan, step, runtime, context, details, cancellationToken, scope);
                    break;

                case AutomationStepKind.Swipe:
                    await runtime.SwipeAsync(step.StartX, step.StartY, step.EndX, step.EndY, step.DurationMilliseconds, cancellationToken);
                    AddDetail(details, $"[{step.Name}] 已滑动到 ({step.EndX}, {step.EndY})。");
                    break;

                case AutomationStepKind.Tap:
                    var (tapX, tapY) = ResolveTapPoint(step, context);
                    await runtime.TapAsync(tapX, tapY, cancellationToken);
                    AddDetail(details, $"[{step.Name}] 已点击 ({tapX}, {tapY}){(step.UseLastOcrMatchPoint ? "，坐标来自上一次 OCR 命中" : string.Empty)}。");
                    break;

                case AutomationStepKind.FindAndTap:
                    var findTap = await runtime.FindAndTapAsync(step.Region, step.RecognitionMode, step.FindClassName, step.FindText, step.FindTimeoutMilliseconds, cancellationToken);
                    AddDetail(details, $"[{step.Name}] 已查找并点击：{findTap.Summary}。");
                    break;

                case AutomationStepKind.OcrBranchSwitch:
                    await ExecuteOcrBranchSwitchAsync(plan, step, runtime, context, details, cancellationToken, scope);
                    break;

                case AutomationStepKind.Delay:
                    await runtime.DelayAsync(step.DurationMilliseconds, cancellationToken);
                    AddDetail(details, $"[{step.Name}] 已暂停 {step.DurationMilliseconds} ms。");
                    break;

                case AutomationStepKind.Tone:
                    await runtime.PlayToneAsync(step.DurationMilliseconds, step.UseSystemTone, step.ToneKind, cancellationToken);
                    AddDetail(details, $"[{step.Name}] 已播放{AutomationDisplayNames.ToDisplayName(step.ToneKind)}。");
                    break;

                case AutomationStepKind.Vibrate:
                    await runtime.VibrateAsync(step.VibrationPattern, step.DurationMilliseconds, cancellationToken);
                    AddDetail(details, $"[{step.Name}] 已执行{AutomationDisplayNames.ToDisplayName(step.VibrationPattern)}。");
                    break;

                case AutomationStepKind.LaunchApp:
                    await runtime.LaunchAppAsync(step.PackageName, step.IntentAction, step.IntentDataUri, cancellationToken);
                    AddDetail(details, $"[{step.Name}] 已启动应用：包名={step.PackageName}，Action={step.IntentAction}，Data={step.IntentDataUri}。");
                    break;

                case AutomationStepKind.SystemKey:
                    await runtime.SendSystemKeyAsync(step.SystemKeyKind, cancellationToken);
                    AddDetail(details, $"[{step.Name}] 已发送系统按键：{AutomationDisplayNames.ToDisplayName(step.SystemKeyKind)}。");
                    break;

                case AutomationStepKind.MediaMute:
                    await runtime.SetMediaMutedAsync(step.MediaMuted, cancellationToken);
                    AddDetail(details, $"[{step.Name}] {(step.MediaMuted ? "已静音系统媒体并保存原音量" : "已恢复原媒体音量")}。");
                    break;

                default:
                    throw new InvalidOperationException($"不支持的步骤类型：{step.Kind}");
            }
        }
    }

    /// <summary>
    /// 单独测试一个步骤（不递归执行 TextCondition 的子步骤），便于在编排时快速验证坐标/区域。
    /// </summary>
    public async Task<AutomationExecutionResult> TestStepAsync(AutomationStep step, IAutomationRuntime runtime, CancellationToken cancellationToken = default)
    {
        var details = new List<AutomationExecutionDetail>();
        var context = new ExecutionContext();
        try
        {
            switch (step.Kind)
            {
                case AutomationStepKind.TextCondition:
                    var textCheck = await CheckTextAsync(step, runtime, cancellationToken);
                    AddDetail(details, $"单步文字条件：{BuildTextCheckSummary(textCheck)}", GetRecognitionSnapshotPath(runtime));
                    break;

                case AutomationStepKind.RepeatUntilText:
                    var loopCheck = await CheckTextAsync(step, runtime, cancellationToken);
                    AddDetail(details, $"单步循环文字检查：{BuildTextCheckSummary(loopCheck)}", GetRecognitionSnapshotPath(runtime));
                    AddDetail(details, $"正式执行时最多检查 {Math.Max(1, step.MaxAttempts)} 次，未命中时执行循环体 {step.LoopSteps.Count} 个步骤，间隔 {Math.Max(0, step.IntervalMilliseconds)} ms。");
                    break;

                case AutomationStepKind.Swipe:
                    await runtime.SwipeAsync(step.StartX, step.StartY, step.EndX, step.EndY, step.DurationMilliseconds, cancellationToken);
                    AddDetail(details, $"已从 ({step.StartX},{step.StartY}) 滑动到 ({step.EndX},{step.EndY})。");
                    break;

                case AutomationStepKind.Tap:
                    var (tapX, tapY) = ResolveTapPoint(step, context);
                    await runtime.TapAsync(tapX, tapY, cancellationToken);
                    AddDetail(details, $"已点击 ({tapX},{tapY}){(step.UseLastOcrMatchPoint ? "，坐标来自上一次 OCR 命中" : string.Empty)}。");
                    break;

                case AutomationStepKind.FindAndTap:
                    var findTap = await runtime.FindAndTapAsync(step.Region, step.RecognitionMode, step.FindClassName, step.FindText, step.FindTimeoutMilliseconds, cancellationToken);
                    AddDetail(details, $"已查找并点击：{findTap.Summary}。");
                    break;

                case AutomationStepKind.OcrBranchSwitch:
                    var candidates = await runtime.DetectTextCandidatesAsync(step.Region, step.RecognitionMode, step.UseOcrDetection, cancellationToken);
                    var selection = OcrBranchSwitchEvaluator.Evaluate(step, candidates);
                    if (selection.Matched && selection.MatchedCandidate is not null)
                    {
                        context.LastOcrMatchPoint = new ScreenPoint
                        {
                            X = selection.MatchedCandidate.CenterX,
                            Y = selection.MatchedCandidate.CenterY
                        };
                    }

                    AddDetail(details, BuildOcrBranchSwitchSummary(step, selection), GetRecognitionSnapshotPath(runtime));
                    AddDetail(details, $"正式执行时命中分支后会执行 {selection.MatchedBranch?.Steps.Count ?? 0} 个步骤；未命中时执行默认分支 {step.DefaultSteps.Count} 个步骤。");
                    break;

                case AutomationStepKind.Delay:
                    await runtime.DelayAsync(step.DurationMilliseconds, cancellationToken);
                    AddDetail(details, $"已等待 {step.DurationMilliseconds} ms。");
                    break;

                case AutomationStepKind.Tone:
                    await runtime.PlayToneAsync(step.DurationMilliseconds, step.UseSystemTone, step.ToneKind, cancellationToken);
                    AddDetail(details, $"已播放{AutomationDisplayNames.ToDisplayName(step.ToneKind)}。");
                    break;

                case AutomationStepKind.Vibrate:
                    await runtime.VibrateAsync(step.VibrationPattern, step.DurationMilliseconds, cancellationToken);
                    AddDetail(details, $"已执行{AutomationDisplayNames.ToDisplayName(step.VibrationPattern)}。");
                    break;

                case AutomationStepKind.LaunchApp:
                    await runtime.LaunchAppAsync(step.PackageName, step.IntentAction, step.IntentDataUri, cancellationToken);
                    AddDetail(details, $"已启动应用：包名={step.PackageName}，Action={step.IntentAction}，Data={step.IntentDataUri}。");
                    break;

                case AutomationStepKind.SystemKey:
                    await runtime.SendSystemKeyAsync(step.SystemKeyKind, cancellationToken);
                    AddDetail(details, $"已发送系统按键：{AutomationDisplayNames.ToDisplayName(step.SystemKeyKind)}。");
                    break;

                case AutomationStepKind.MediaMute:
                    try
                    {
                        await runtime.SetMediaMutedAsync(step.MediaMuted, cancellationToken);
                        if (step.MediaMuted)
                        {
                            await runtime.DelayAsync(3000, cancellationToken);
                        }
                    }
                    finally
                    {
                        await runtime.SetMediaMutedAsync(false, CancellationToken.None);
                    }
                    AddDetail(details, step.MediaMuted
                        ? "媒体静音测试已保持 3 秒，现已恢复原音量。"
                        : "已恢复原媒体音量。");
                    break;

                default:
                    throw new InvalidOperationException($"不支持的步骤类型：{step.Kind}");
            }

            return new AutomationExecutionResult(true, details);
        }
        catch (OperationCanceledException)
        {
            AddDetail(details, "步骤测试已取消。");
            return new AutomationExecutionResult(false, details);
        }
        catch (Exception ex)
        {
            AddDetail(details, $"步骤测试失败：{ex.Message}");
            return new AutomationExecutionResult(false, details);
        }
    }

    private async Task ExecuteRepeatUntilTextAsync(
        AutomationPlan plan,
        AutomationStep step,
        IAutomationRuntime runtime,
        ExecutionContext context,
        ICollection<AutomationExecutionDetail> details,
        CancellationToken cancellationToken,
        string scope)
    {
        var maxAttempts = Math.Max(1, step.MaxAttempts);
        var intervalMilliseconds = Math.Max(0, step.IntervalMilliseconds);
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var textCheck = await CheckTextAsync(step, runtime, cancellationToken);
            AddDetail(details, $"[{step.Name}] 第 {attempt}/{maxAttempts} 次检查：{BuildTextCheckSummary(textCheck)}", GetRecognitionSnapshotPath(runtime));
            if (textCheck.Matched)
            {
                AddDetail(details, $"[{step.Name}] 已命中，退出循环。");
                return;
            }

            if (step.LoopSteps.Count > 0)
            {
                AddDetail(details, $"[{step.Name}] 未命中，执行循环体 {step.LoopSteps.Count} 个步骤。");
                await ExecuteStepsAsync(plan, step.LoopSteps, runtime, context, details, cancellationToken, $"{scope} > [{step.Name}] > 循环体");
            }

            if (attempt < maxAttempts && intervalMilliseconds > 0)
            {
                await runtime.DelayAsync(intervalMilliseconds, cancellationToken);
                AddDetail(details, $"[{step.Name}] 等待 {intervalMilliseconds} ms 后继续检查。");
            }
        }

        AddDetail(details, $"[{step.Name}] 达到最大检查次数，循环结束。");
    }

    private async Task ExecuteOcrBranchSwitchAsync(
        AutomationPlan plan,
        AutomationStep step,
        IAutomationRuntime runtime,
        ExecutionContext context,
        ICollection<AutomationExecutionDetail> details,
        CancellationToken cancellationToken,
        string scope)
    {
        var candidates = await runtime.DetectTextCandidatesAsync(step.Region, step.RecognitionMode, step.UseOcrDetection, cancellationToken);
        var selection = OcrBranchSwitchEvaluator.Evaluate(step, candidates);
        if (selection.Matched && selection.MatchedCandidate is not null)
        {
            context.LastOcrMatchPoint = new ScreenPoint
            {
                X = selection.MatchedCandidate.CenterX,
                Y = selection.MatchedCandidate.CenterY
            };
        }

        AddDetail(details, $"[{step.Name}] {BuildOcrBranchSwitchSummary(step, selection)}", GetRecognitionSnapshotPath(runtime));

        if (selection.Matched)
        {
            await ExecuteStepsAsync(
                plan,
                selection.MatchedBranch!.Steps,
                runtime,
                context,
                details,
                cancellationToken,
                $"{scope} > [{step.Name}] > [{selection.MatchedBranch.Name}]");
            return;
        }

        await ExecuteStepsAsync(
            plan,
            step.DefaultSteps,
            runtime,
            context,
            details,
            cancellationToken,
            $"{scope} > [{step.Name}] > 默认分支");
    }

    private static void AddDetail(ICollection<AutomationExecutionDetail> details, string text, string? imagePath = null)
    {
        details.Add(new AutomationExecutionDetail(text, imagePath));
    }

    private static string? GetRecognitionSnapshotPath(IAutomationRuntime runtime)
    {
        return (runtime as IAutomationRuntimeDiagnostics)?.LastRecognitionSnapshotPath;
    }

    private static async Task<TextCheckResult> CheckTextAsync(AutomationStep step, IAutomationRuntime runtime, CancellationToken cancellationToken)
    {
        var totalStopwatch = Stopwatch.StartNew();
        var recognitionStopwatch = Stopwatch.StartNew();
        var actualText = await runtime.GetTextInRegionAsync(step.Region, step.RecognitionMode, cancellationToken);
        recognitionStopwatch.Stop();
        var recognitionBackend = (runtime as IAutomationRuntimeDiagnostics)?.LastTextRecognitionBackend;

        var matchStopwatch = Stopwatch.StartNew();
        var matched = IsMatch(actualText, step.ExpectedText, step.MatchMode);
        matchStopwatch.Stop();
        totalStopwatch.Stop();

        return new TextCheckResult(
            step.Region,
            step.RecognitionMode,
            step.MatchMode,
            step.ExpectedText,
            actualText,
            recognitionBackend,
            matched,
            recognitionStopwatch.Elapsed,
            matchStopwatch.Elapsed,
            totalStopwatch.Elapsed);
    }

    private static string BuildTextCheckSummary(TextCheckResult result)
    {
        return $"区域({result.Region.Left},{result.Region.Top},{result.Region.Width},{result.Region.Height})，"
            + $"识别方式={AutomationDisplayNames.ToDisplayName(result.RecognitionMode)}，"
            + (string.IsNullOrWhiteSpace(result.RecognitionBackend) ? string.Empty : $"执行后端={result.RecognitionBackend}，")
            + $"识别耗时={FormatElapsed(result.RecognitionElapsed)}，"
            + $"匹配耗时={FormatElapsed(result.MatchElapsed)}，"
            + $"总耗时={FormatElapsed(result.TotalElapsed)}，"
            + $"识别结果“{result.ActualText}”，"
            + $"匹配规则={AutomationDisplayNames.ToDisplayName(result.MatchMode)}“{result.ExpectedText}”，"
            + $"结果={(result.Matched ? "命中" : "未命中")}。";
    }

    private static string BuildOcrBranchSwitchSummary(AutomationStep step, OcrBranchSelectionResult selection)
    {
        var baseText = $"OCR 区域({step.Region.Left},{step.Region.Top},{step.Region.Width},{step.Region.Height})，识别方式={AutomationDisplayNames.ToDisplayName(step.RecognitionMode)}，DET={(step.UseOcrDetection ? "开" : "关")}，"
            + $"重叠阈值={selection.OverlapThresholdPercent}% ，候选={selection.CandidateSummary}。";

        if (!selection.Matched || selection.MatchedBranch is null || selection.MatchedCandidate is null)
        {
            return baseText + $"未命中任何分支，将执行默认分支 {step.DefaultSteps.Count} 个步骤。";
        }

        return baseText
            + $"命中分支“{selection.MatchedBranch.Name}”，文本“{selection.MatchedCandidate.Text}”，坐标 ({selection.MatchedCandidate.CenterX},{selection.MatchedCandidate.CenterY})，"
            + $"将执行 {selection.MatchedBranch.Steps.Count} 个步骤，并记录坐标供后续步骤使用。";
    }

    private static string FormatElapsed(TimeSpan elapsed)
    {
        return $"{elapsed.TotalMilliseconds:0.##} ms";
    }

    private static (int X, int Y) ResolveTapPoint(AutomationStep step, ExecutionContext context)
    {
        if (!step.UseLastOcrMatchPoint)
        {
            return (step.X, step.Y);
        }

        if (context.LastOcrMatchPoint is null)
        {
            throw new InvalidOperationException("当前步骤要求使用上一次 OCR 命中坐标，但流程上下文里还没有可用坐标。");
        }

        return ((int)Math.Round(context.LastOcrMatchPoint.X), (int)Math.Round(context.LastOcrMatchPoint.Y));
    }

    private static bool IsMatch(string actualText, string expectedText, TextMatchMode mode)
    {
        var comparison = StringComparison.OrdinalIgnoreCase;
        return mode switch
        {
            TextMatchMode.Equals => string.Equals(actualText, expectedText, comparison),
            TextMatchMode.StartsWith => actualText.StartsWith(expectedText, comparison),
            TextMatchMode.EndsWith => actualText.EndsWith(expectedText, comparison),
            _ => actualText.Contains(expectedText, comparison)
        };
    }

    private sealed record TextCheckResult(
        ScreenRegion Region,
        TextRecognitionMode RecognitionMode,
        TextMatchMode MatchMode,
        string ExpectedText,
        string ActualText,
        string? RecognitionBackend,
        bool Matched,
        TimeSpan RecognitionElapsed,
        TimeSpan MatchElapsed,
        TimeSpan TotalElapsed);

    private sealed class ExecutionContext
    {
        public ScreenPoint? LastOcrMatchPoint { get; set; }
    }
}

    public sealed record FindAndTapResult(bool Succeeded, string Summary);
