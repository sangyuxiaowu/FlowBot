#:project ../src/FlowBot.Core/FlowBot.Core.csproj
#:property JsonSerializerIsReflectionEnabledByDefault=true

using FlowBot.Core;

var runner = new AutomationPlanRunner();
var mute = new AutomationStep { Kind = AutomationStepKind.MediaMute, MediaMuted = true };
var restore = new AutomationStep { Kind = AutomationStepKind.MediaMute, MediaMuted = false };
var delay = new AutomationStep { Kind = AutomationStepKind.Delay };
var plan = new AutomationPlan { Steps = [mute, delay, restore] };

var parsed = FlowDslSerializer.Parse(FlowDslSerializer.Serialize(plan));
Check(parsed.EasySubset.IsSupported, "DSL remains editable in Easy mode");
Check(parsed.Plan.Steps[0].Kind == AutomationStepKind.MediaMute && parsed.Plan.Steps[0].MediaMuted,
    "DSL preserves mute");
Check(parsed.Plan.Steps[2].Kind == AutomationStepKind.MediaMute && !parsed.Plan.Steps[2].MediaMuted,
    "DSL preserves restore");
foreach (var source in new[] { "mediaMute()", "mediaMute(true, false)", "mediaMute(1)" })
{
    var rejected = false;
    try { FlowDslSerializer.Parse($"flow main() {{\n  {source}\n}}"); }
    catch (Exception) { rejected = true; }
    Check(rejected, $"Rejects {source}");
}

var normal = new RecordingRuntime();
Check((await runner.RunAsync(plan, normal)).Succeeded, "Normal flow succeeds");
Check(normal.MediaChanges.SequenceEqual([true, false, false]), "Explicit restore and final cleanup");

var unpaired = new RecordingRuntime();
Check((await runner.RunAsync(new AutomationPlan { Steps = [mute, mute] }, unpaired)).Succeeded,
    "Repeated mute succeeds");
Check(unpaired.MediaChanges.SequenceEqual([true, true, false]), "Repeated mute gets final cleanup");

var failed = new RecordingRuntime { DelayFailure = new InvalidOperationException("failure") };
Check(!(await runner.RunAsync(plan, failed)).Succeeded, "Failure is reported");
Check(failed.MediaChanges.SequenceEqual([true, false]), "Failure restores volume");

using var cancellation = new CancellationTokenSource();
var cancelled = new RecordingRuntime { OnDelay = cancellation.Cancel };
Check(!(await runner.RunAsync(plan, cancelled, cancellation.Token)).Succeeded, "Cancellation is reported");
Check(cancelled.MediaChanges.SequenceEqual([true, false]), "Cancellation restores with uncancelled token");

var nested = new RecordingRuntime();
var nestedPlan = new AutomationPlan
{
    Steps = [new AutomationStep
    {
        Kind = AutomationStepKind.TextCondition,
        ExpectedText = "ad",
        WhenMatched = [mute]
    }]
};
Check((await runner.RunAsync(nestedPlan, nested)).Succeeded, "Nested mute succeeds");
Check(nested.MediaChanges.SequenceEqual([true, false]), "Nested mute gets final cleanup");

var observedMuteDuringTest = false;
RecordingRuntime? tested = null;
tested = new RecordingRuntime
{
    OnDelay = () => observedMuteDuringTest = tested!.MediaChanges.SequenceEqual([true])
};
Check((await runner.TestStepAsync(mute, tested)).Succeeded, "Single step succeeds");
Check(observedMuteDuringTest && tested.Delays.SequenceEqual([3000]), "Single step holds mute for 3 seconds");
Check(tested.MediaChanges.SequenceEqual([true, false]), "Single step restores after preview");

using var previewCancellation = new CancellationTokenSource();
var cancelledPreview = new RecordingRuntime { OnDelay = previewCancellation.Cancel };
Check(!(await runner.TestStepAsync(mute, cancelledPreview, previewCancellation.Token)).Succeeded,
    "Single step preview cancellation is reported");
Check(cancelledPreview.MediaChanges.SequenceEqual([true, false]), "Cancelled preview restores volume");

var testedRestore = new RecordingRuntime();
Check((await runner.TestStepAsync(restore, testedRestore)).Succeeded, "Restore single step succeeds");
Check(testedRestore.Delays.Count == 0, "Restore single step has no preview delay");

var failedTest = new RecordingRuntime { FailMute = true };
Check(!(await runner.TestStepAsync(mute, failedTest)).Succeeded, "Single step failure is reported");
Check(failedTest.MediaChanges.SequenceEqual([true, false]), "Single step failure still restores");

var restoreFailure = new RecordingRuntime { FailRestore = true };
var result = await runner.RunAsync(new AutomationPlan { Steps = [mute] }, restoreFailure);
Check(!result.Succeeded && result.Messages.Any(message => message.Contains("restore failure")),
    "Restore failure is reported");

Console.WriteLine("All media mute checks passed.");

static void Check(bool condition, string description)
{
    if (!condition) throw new InvalidOperationException(description);
    Console.WriteLine($"PASS: {description}");
}

sealed class RecordingRuntime : IAutomationRuntime
{
    public List<bool> MediaChanges { get; } = [];
    public List<int> Delays { get; } = [];
    public Exception? DelayFailure { get; init; }
    public Action? OnDelay { get; init; }
    public bool FailMute { get; init; }
    public bool FailRestore { get; init; }

    public Task SetMediaMutedAsync(bool muted, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        MediaChanges.Add(muted);
        if (muted && FailMute) throw new InvalidOperationException("mute failure");
        if (!muted && FailRestore) throw new InvalidOperationException("restore failure");
        return Task.CompletedTask;
    }

    public Task DelayAsync(int durationMilliseconds, CancellationToken cancellationToken)
    {
        Delays.Add(durationMilliseconds);
        OnDelay?.Invoke();
        cancellationToken.ThrowIfCancellationRequested();
        if (DelayFailure is not null) throw DelayFailure;
        return Task.CompletedTask;
    }

    public Task<string> GetTextInRegionAsync(ScreenRegion region, TextRecognitionMode recognitionMode, CancellationToken cancellationToken) => Task.FromResult("ad");
    public Task<IReadOnlyList<OcrTextCandidate>> DetectTextCandidatesAsync(ScreenRegion region, TextRecognitionMode recognitionMode, bool useDetection, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task SwipeAsync(int startX, int startY, int endX, int endY, int durationMilliseconds, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task TapAsync(int x, int y, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<FindAndTapResult> FindAndTapAsync(ScreenRegion region, TextRecognitionMode recognitionMode, string? className, string? text, int timeoutMilliseconds, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task PlayToneAsync(int durationMilliseconds, bool useSystemTone, ToneKind toneKind, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task VibrateAsync(VibrationPattern pattern, int durationMilliseconds, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task LaunchAppAsync(string packageName, string? action, string? dataUri, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task SendSystemKeyAsync(SystemKeyKind systemKeyKind, CancellationToken cancellationToken) => throw new NotSupportedException();
}