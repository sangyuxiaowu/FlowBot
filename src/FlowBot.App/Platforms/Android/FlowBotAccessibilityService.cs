using Android.AccessibilityServices;
using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Provider;
using Android.Views;
using Android.Views.Accessibility;
using FlowBot.Core;
using Java.Util.Concurrent;
using System.Runtime.Versioning;

namespace FlowBot.App;

[Service(Permission = "android.permission.BIND_ACCESSIBILITY_SERVICE", Exported = true, Label = "FlowBot Automation")]
[IntentFilter(new[] { "android.accessibilityservice.AccessibilityService" })]
[MetaData("android.accessibilityservice", Resource = "@xml/accessibility_service_config")]
public class FlowBotAccessibilityService : AccessibilityService
{
    private const int ScreenshotErrorIntervalTimeShort = 3;
    private const int ScreenshotRetryDelayMilliseconds = 350;
    private const int ScreenshotMaxAttempts = 4;
    private static readonly SemaphoreSlim ScreenshotGate = new(1, 1);

    public static FlowBotAccessibilityService? Current { get; private set; }

    public override void OnAccessibilityEvent(AccessibilityEvent? e)
    {
    }

    public override void OnInterrupt()
    {
    }

    protected override void OnServiceConnected()
    {
        base.OnServiceConnected();
        Current = this;
    }

    public override bool OnUnbind(Intent? intent)
    {
        if (ReferenceEquals(Current, this))
        {
            Current = null;
        }

        return base.OnUnbind(intent);
    }

    public string GetTextInRegion(ScreenRegion region)
    {
        using var root = RootInActiveWindow ?? throw new InvalidOperationException("当前没有可读取的活动窗口。");
        var values = new List<string>();
        CollectText(root, region, values);
        return string.Join(" ", values.Distinct(StringComparer.OrdinalIgnoreCase));
    }

    public AccessibilityNodeSnapshot GetNodeTree()
    {
        using var root = RootInActiveWindow ?? throw new InvalidOperationException("当前没有可读取的活动窗口。");
        return SnapshotNode(root, 0);
    }

    public bool TryFindFirstNode(ScreenRegion region, string? className, string? text, out AccessibilityNodeSnapshot match)
    {
        using var root = RootInActiveWindow ?? throw new InvalidOperationException("当前没有可读取的活动窗口。");
        return TryFindFirstNode(root, region, className, text, out match);
    }

    public async Task<Bitmap> TakeScreenshotBitmapAsync(CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            throw new NotSupportedException("PP-OCR 截图识别需要 Android 11 或更高版本。");
        }

        await ScreenshotGate.WaitAsync(cancellationToken);
        try
        {
            for (var attempt = 1; attempt <= ScreenshotMaxAttempts; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    return await TakeScreenshotBitmapOnceAsync(cancellationToken);
                }
                catch (ScreenshotFailedException ex) when (ex.ErrorCode == ScreenshotErrorIntervalTimeShort && attempt < ScreenshotMaxAttempts)
                {
                    await Task.Delay(ScreenshotRetryDelayMilliseconds * attempt, cancellationToken);
                }
            }
        }
        finally
        {
            ScreenshotGate.Release();
        }

        throw new InvalidOperationException("系统截图失败，请稍后重试。");
    }

    private Task<Bitmap> TakeScreenshotBitmapOnceAsync(CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            throw new NotSupportedException("PP-OCR 截图识别需要 Android 11 或更高版本。");
        }

        var completion = new TaskCompletionSource<Bitmap>(TaskCreationOptions.RunContinuationsAsynchronously);
        var registration = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
        completion.Task.ContinueWith(_ => registration.Dispose(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        TakeScreenshot((int)Display.DefaultDisplay, DirectExecutor.Instance, new ScreenshotCallback(completion));
        return completion.Task;
    }

    public Task TapAsync(int x, int y, CancellationToken cancellationToken)
    {
        var path = new Android.Graphics.Path();
        path.MoveTo(x, y);

        var stroke = new GestureDescription.StrokeDescription(path, 0, 120);
        var builder = new GestureDescription.Builder();
        builder.AddStroke(stroke);
        var gesture = builder.Build()
            ?? throw new InvalidOperationException("无法创建点击手势。");
        return DispatchGestureAsync(gesture, cancellationToken);
    }

    public Task SwipeAsync(int startX, int startY, int endX, int endY, int durationMilliseconds, CancellationToken cancellationToken)
    {
        var path = new Android.Graphics.Path();
        path.MoveTo(startX, startY);
        path.LineTo(endX, endY);

        var stroke = new GestureDescription.StrokeDescription(path, 0, Math.Max(100, durationMilliseconds));
        var builder = new GestureDescription.Builder();
        builder.AddStroke(stroke);
        var gesture = builder.Build()
            ?? throw new InvalidOperationException("无法创建滑动手势。");
        return DispatchGestureAsync(gesture, cancellationToken);
    }

    public Task SendSystemKeyAsync(SystemKeyKind systemKeyKind, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var completed = PerformGlobalAction(MapGlobalAction(systemKeyKind));
        if (!completed)
        {
            throw new InvalidOperationException($"系统拒绝执行按键动作：{AutomationDisplayNames.ToDisplayName(systemKeyKind)}。");
        }

        return Task.CompletedTask;
    }

    public Task LaunchAppAsync(string packageName, string? action, string? dataUri, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(packageName))
        {
            throw new InvalidOperationException("启动应用时包名不能为空。");
        }

        var context = Android.App.Application.Context;
        var intent = BuildLaunchIntent(context, packageName.Trim(), action, dataUri);
        intent.AddFlags(ActivityFlags.NewTask | ActivityFlags.ResetTaskIfNeeded);
        context.StartActivity(intent);
        return Task.CompletedTask;
    }

    private static Intent BuildLaunchIntent(Context context, string packageName, string? action, string? dataUri)
    {
        Intent? intent = null;
        var hasAction = !string.IsNullOrWhiteSpace(action);
        var hasDataUri = !string.IsNullOrWhiteSpace(dataUri);

        if (hasAction || hasDataUri)
        {
            intent = new Intent(string.IsNullOrWhiteSpace(action) ? Intent.ActionView : action!.Trim());
            if (hasDataUri)
            {
                intent.SetData(Android.Net.Uri.Parse(dataUri!.Trim()));
            }

            intent.SetPackage(packageName);
        }
        else
        {
            intent = context.PackageManager?.GetLaunchIntentForPackage(packageName);
        }

        if (intent is null)
        {
            throw new InvalidOperationException($"未找到可启动的应用：{packageName}。");
        }

        return intent;
    }

    private static GlobalAction MapGlobalAction(SystemKeyKind systemKeyKind)
    {
        return systemKeyKind switch
        {
            SystemKeyKind.Home => GlobalAction.Home,
            SystemKeyKind.Recents => GlobalAction.Recents,
            SystemKeyKind.Notifications => GlobalAction.Notifications,
            SystemKeyKind.QuickSettings => GlobalAction.QuickSettings,
            SystemKeyKind.PowerDialog => GlobalAction.PowerDialog,
            _ => GlobalAction.Back
        };
    }

    private async Task DispatchGestureAsync(GestureDescription gesture, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));

        var dispatched = DispatchGesture(gesture, new GestureCallback(
            () => completion.TrySetResult(),
            () => completion.TrySetException(new InvalidOperationException("手势分发失败。"))), null);

        if (!dispatched)
        {
            completion.TrySetException(new InvalidOperationException("系统拒绝执行自动化手势。"));
        }

        await completion.Task;
    }

    private static void CollectText(AccessibilityNodeInfo node, ScreenRegion region, ICollection<string> values)
    {
        using var bounds = new Android.Graphics.Rect();
        node.GetBoundsInScreen(bounds);

        if (region.Intersects(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom))
        {
            var text = node.Text?.ToString();
            if (!string.IsNullOrWhiteSpace(text))
            {
                values.Add(text.Trim());
            }

            var description = node.ContentDescription?.ToString();
            if (!string.IsNullOrWhiteSpace(description))
            {
                values.Add(description.Trim());
            }
        }

        for (var index = 0; index < node.ChildCount; index++)
        {
            using var child = node.GetChild(index);
            if (child is null)
            {
                continue;
            }
            CollectText(child, region, values);
        }
    }

    private static AccessibilityNodeSnapshot SnapshotNode(AccessibilityNodeInfo node, int depth, bool includeChildren = true)
    {
        using var bounds = new Android.Graphics.Rect();
        node.GetBoundsInScreen(bounds);
        var children = new List<AccessibilityNodeSnapshot>();
        for (var index = 0; includeChildren && index < node.ChildCount; index++)
        {
            using var child = node.GetChild(index);
            if (child is null)
            {
                continue;
            }

            children.Add(SnapshotNode(child, depth + 1));
        }

        return new AccessibilityNodeSnapshot(
            depth,
            node.ClassName?.ToString() ?? string.Empty,
            node.PackageName?.ToString() ?? string.Empty,
            node.ViewIdResourceName ?? string.Empty,
            node.Text?.ToString() ?? string.Empty,
            node.ContentDescription?.ToString() ?? string.Empty,
            new AccessibilityNodeBounds(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom, bounds.Width(), bounds.Height()),
            node.Clickable,
            node.LongClickable,
            node.Enabled,
            node.Focusable,
            node.Focused,
            node.Checkable,
#pragma warning disable CA1422
            node.Checked,
#pragma warning restore CA1422
            node.Scrollable,
            node.Selected,
            children);
    }

    private static bool TryFindFirstNode(AccessibilityNodeInfo node, ScreenRegion region, string? className, string? text, out AccessibilityNodeSnapshot match)
    {
        using var bounds = new Android.Graphics.Rect();
        node.GetBoundsInScreen(bounds);
        if (IsInSearchRegion(region, bounds)
            && Matches(className, node.ClassName?.ToString())
            && MatchesNodeText(text, node))
        {
            match = SnapshotNode(node, 0, false);
            return true;
        }

        for (var index = 0; index < node.ChildCount; index++)
        {
            using var child = node.GetChild(index);
            if (child is null)
            {
                continue;
            }

            if (TryFindFirstNode(child, region, className, text, out match))
            {
                return true;
            }
        }

        match = new AccessibilityNodeSnapshot(0, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, new AccessibilityNodeBounds(0, 0, 0, 0, 0, 0), false, false, false, false, false, false, false, false, false, []);
        return false;
    }

    private static bool IsInSearchRegion(ScreenRegion region, Android.Graphics.Rect bounds)
    {
        if (region.Left == 0 && region.Top == 0 && region.Width == 0 && region.Height == 0)
        {
            return true;
        }

        return region.Intersects(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
    }

    private static bool Matches(string? expected, string? actual)
    {
        return string.IsNullOrWhiteSpace(expected) || string.Equals(actual, expected.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static bool MatchesNodeText(string? expected, AccessibilityNodeInfo node)
    {
        if (string.IsNullOrWhiteSpace(expected))
        {
            return true;
        }

        var value = expected.Trim();
        return Contains(node.Text?.ToString(), value) || Contains(node.ContentDescription?.ToString(), value);
    }

    private static bool Contains(string? actual, string expected)
    {
        return !string.IsNullOrWhiteSpace(actual) && actual.Contains(expected, StringComparison.OrdinalIgnoreCase);
    }

    public sealed record AccessibilityNodeSnapshot(
        int Depth,
        string ClassName,
        string PackageName,
        string ResourceId,
        string Text,
        string ContentDescription,
        AccessibilityNodeBounds Bounds,
        bool Clickable,
        bool LongClickable,
        bool Enabled,
        bool Focusable,
        bool Focused,
        bool Checkable,
        bool Checked,
        bool Scrollable,
        bool Selected,
        IReadOnlyList<AccessibilityNodeSnapshot> Children);

    public sealed record AccessibilityNodeBounds(int Left, int Top, int Right, int Bottom, int Width, int Height);

    private sealed class GestureCallback(System.Action onCompleted, System.Action onCancelled) : GestureResultCallback
    {
        public override void OnCompleted(GestureDescription? gestureDescription)
        {
            base.OnCompleted(gestureDescription);
            onCompleted();
        }

        public override void OnCancelled(GestureDescription? gestureDescription)
        {
            base.OnCancelled(gestureDescription);
            onCancelled();
        }
    }

    private sealed class ScreenshotCallback(TaskCompletionSource<Bitmap> completion) : Java.Lang.Object, ITakeScreenshotCallback
    {
        [SupportedOSPlatform("android30.0")]
        public void OnSuccess(ScreenshotResult screenshot)
        {
            try
            {
                var bitmap = CopyScreenshotBitmap(screenshot);
                if (!completion.TrySetResult(bitmap))
                {
                    bitmap.Dispose();
                }
            }
            catch (Exception ex)
            {
                completion.TrySetException(ex);
            }
        }

        [SupportedOSPlatform("android30.0")]
        private static Bitmap CopyScreenshotBitmap(ScreenshotResult screenshot)
        {
            using var hardwareBuffer = screenshot.HardwareBuffer;
            using var bitmap = Bitmap.WrapHardwareBuffer(hardwareBuffer, screenshot.ColorSpace)
                ?? throw new InvalidOperationException("无法从系统截图创建位图。");
            return bitmap.Copy(Bitmap.Config.Argb8888!, false)
                ?? throw new InvalidOperationException("无法复制系统截图位图。");
        }

        public void OnFailure(int errorCode)
        {
            completion.TrySetException(new ScreenshotFailedException(errorCode));
        }
    }

    private sealed class ScreenshotFailedException(int errorCode) : InvalidOperationException($"系统截图失败，错误码：{errorCode}。")
    {
        public int ErrorCode { get; } = errorCode;
    }

    private sealed class DirectExecutor : Java.Lang.Object, IExecutor
    {
        public static DirectExecutor Instance { get; } = new();

        public void Execute(Java.Lang.IRunnable? command)
        {
            command?.Run();
        }
    }
}
