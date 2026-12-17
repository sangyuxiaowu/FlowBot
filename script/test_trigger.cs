#:project ..\src\FlowBot.Core\FlowBot.Core.csproj
#:property JsonSerializerIsReflectionEnabledByDefault=true

using System.Threading.Channels;
using FlowBot.Core;

var trigger = new FlowTrigger
{
    Enabled = true,
    Repeat = true,
    RecognitionMode = TriggerRecognitionMode.Image,
    Region = new ScreenRegion { Left = 1, Top = 2, Width = 3, Height = 4 },
    TemplatePngBase64 = "AQID",
    SimilarityPercent = 93
};
var plan = new AutomationPlan { Trigger = trigger, Steps = [new AutomationStep { Kind = AutomationStepKind.Tap, X = 5, Y = 6 }] };
var source = FlowDslSerializer.Serialize(plan);
var parsed = FlowDslSerializer.Deserialize(source);
Check(parsed.Trigger is { Enabled: true, Repeat: true, TemplatePngBase64: "AQID", SimilarityPercent: 93 }, "Trigger survives DSL exchange");
parsed.Trigger!.Repeat = false;
var changed = FlowDslSerializer.Deserialize(FlowDslSerializer.Serialize(parsed));
Check(changed.Trigger is { Repeat: false }, "Updated trigger overrides source header");
changed.Trigger = null;
Check(FlowDslSerializer.Deserialize(FlowDslSerializer.Serialize(changed)).Trigger is null, "Removing trigger removes header");
Check(FlowDslSerializer.Deserialize("flow main() {\n  tap(1, 2)\n}").Trigger is null, "Existing flows remain untriggered");
var editable = FlowDslSerializer.Clone(parsed);
editable.SourceText = string.Empty;
editable.Steps.Add(new AutomationStep { Kind = AutomationStepKind.Tap, X = 8, Y = 9 });
Check(FlowDslSerializer.Deserialize(FlowDslSerializer.Serialize(editable)).Steps.Count == 2, "Regenerated easy flow keeps edited actions and trigger");

Check(ImageSimilarity.IsMatch([0, 0xFFFFFF], [0, 0xFFFFFF], 100), "Identical images match at 100%");
Check(!ImageSimilarity.IsMatch([0], [0xFFFFFF], 1), "Different images do not match");
Check(ImageSimilarity.IsMatch([0x0F0F0F], [0], 94), "Threshold accepts 94% similarity");
Check(!ImageSimilarity.IsMatch([0x0F0F0F], [0], 95), "Threshold rejects below 95% similarity");

using (var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
{
    var calls = 0;
    await FlowTriggerMonitor.RunAsync(false, 1, _ => Task.FromResult(true), _ =>
    {
        Interlocked.Increment(ref calls);
        return Task.CompletedTask;
    }, cancel.Token);
    Check(calls == 1, "Single trigger executes once");
}

using (var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
{
    var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var releaseAction = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var busyCheck = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var releaseCheck = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var observedAfterBusy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var checks = 0;
    var actions = 0;
    var monitor = FlowTriggerMonitor.RunAsync(true, 1, async token =>
    {
        switch (Interlocked.Increment(ref checks))
        {
            case 1: return true;
            case 2: return false;
            case 3:
                busyCheck.SetResult();
                await releaseCheck.Task.WaitAsync(token);
                return true;
            default:
                observedAfterBusy.TrySetResult();
                await Task.Delay(Timeout.Infinite, token);
                return true;
        }
    }, async token =>
    {
        Interlocked.Increment(ref actions);
        started.SetResult();
        await releaseAction.Task.WaitAsync(token);
    }, cancel.Token);

    await started.Task.WaitAsync(cancel.Token);
    await busyCheck.Task.WaitAsync(cancel.Token);
    releaseAction.SetResult();
    await Task.Delay(30, cancel.Token);
    releaseCheck.SetResult();
    await observedAfterBusy.Task.WaitAsync(cancel.Token);
    Check(actions == 1, "An observation begun while busy is not queued when execution ends");
    cancel.Cancel();
    try { await monitor; } catch (OperationCanceledException) { }
}

using (var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
{
    var observations = Channel.CreateUnbounded<bool>();
    var checks = Channel.CreateUnbounded<bool>();
    var starts = Channel.CreateUnbounded<int>();
    var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var count = 0;
    var monitor = FlowTriggerMonitor.RunAsync(true, 1, async token =>
    {
        var value = await observations.Reader.ReadAsync(token);
        await checks.Writer.WriteAsync(value, token);
        return value;
    }, async token =>
    {
        var number = Interlocked.Increment(ref count);
        await starts.Writer.WriteAsync(number, token);
        if (number == 1) await release.Task.WaitAsync(token);
    }, cancel.Token);

    async Task Observe(bool value)
    {
        await observations.Writer.WriteAsync(value, cancel.Token);
        await checks.Reader.ReadAsync(cancel.Token);
    }

    await Observe(true);
    Check(await starts.Reader.ReadAsync(cancel.Token) == 1, "First appearance executes");
    await Observe(false);
    await Observe(true);
    await Observe(true);
    release.SetResult();
    await Observe(true);
    await Observe(false);
    await Observe(true);
    Check(await starts.Reader.ReadAsync(cancel.Token) == 2, "Reappearance after completion executes again");
    Check(count == 2, "Busy and continuously visible events do not execute");
    cancel.Cancel();
    try { await monitor; } catch (OperationCanceledException) { }
}

using (var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
{
    var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var monitor = FlowTriggerMonitor.RunAsync(true, 1, _ => Task.FromResult(true), async token =>
    {
        started.SetResult();
        try { await Task.Delay(Timeout.Infinite, token); }
        finally { stopped.SetResult(); }
    }, cancel.Token);
    await started.Task.WaitAsync(cancel.Token);
    cancel.Cancel();
    try { await monitor; } catch (OperationCanceledException) { }
    Check(stopped.Task.IsCompleted, "Cancellation stops the executing action");
}

using (var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
{
    try
    {
        await FlowTriggerMonitor.RunAsync(true, 1, _ => Task.FromResult(true),
            _ => Task.FromException(new InvalidOperationException("action failed")), cancel.Token);
        throw new InvalidOperationException("Action failure was not reported");
    }
    catch (InvalidOperationException ex) when (ex.Message == "action failed")
    {
        Check(true, "Action failure stops the monitor");
    }
}

Console.WriteLine("All trigger checks passed.");

static void Check(bool condition, string description)
{
    if (!condition) throw new InvalidOperationException(description);
    Console.WriteLine($"PASS: {description}");
}
