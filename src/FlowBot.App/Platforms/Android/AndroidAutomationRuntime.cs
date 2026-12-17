using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Android.Graphics;
using Android.Media;
using Android.OS;
using FlowBot.Core;
using Sdcb.SimdPaddleOCR;
using Sdcb.SimdPaddleOCR.Models.ChineseV6Small;
using Bitmap = Android.Graphics.Bitmap;
using Color = Android.Graphics.Color;
using Paint = Android.Graphics.Paint;
using PaintFlags = Android.Graphics.PaintFlags;
using PointF = Android.Graphics.PointF;

namespace FlowBot.App;

public sealed class AndroidAutomationRuntime : IAutomationRuntime, IAutomationRuntimeDiagnostics
{
    private static readonly Lazy<PpOcrDetector> PpOcrDetectorInstance = new(CreatePpOcrDetector);
    private static readonly Lazy<PpOcrRecognizer> PpOcrRecognizerInstance = new(CreatePpOcrRecognizer);
    private static readonly SemaphoreSlim OcrGate = new(1, 1);

    private readonly bool _saveRecognitionSnapshots;
    private int? _savedMediaVolume;
    private bool _savedMediaMuted;

    public AndroidAutomationRuntime(bool saveRecognitionSnapshots = true)
    {
        _saveRecognitionSnapshots = saveRecognitionSnapshots;
    }

    public string? LastTextRecognitionBackend { get; private set; }

    public string? LastRecognitionSnapshotPath { get; private set; }

    public Task<string> GetTextInRegionAsync(ScreenRegion region, TextRecognitionMode recognitionMode, CancellationToken cancellationToken)
    {
        LastRecognitionSnapshotPath = null;
        return recognitionMode switch
        {
            TextRecognitionMode.PpOcrV6Small => GetTextWithPpOcrV6Async(region, cancellationToken),
            _ => GetTextWithAccessibilityAsync(region, cancellationToken)
        };
    }

    private async Task<string> GetTextWithAccessibilityAsync(ScreenRegion region, CancellationToken cancellationToken)
    {
        var service = RequireService();
        LastTextRecognitionBackend = "Android 无障碍节点";
        var text = service.GetTextInRegion(region);
        if (_saveRecognitionSnapshots && ExecutionLogSettings.SaveRecognitionSnapshots)
        {
            using var screenshot = await service.TakeScreenshotBitmapAsync(cancellationToken);
            using var cropped = CropBitmap(screenshot, region);
            LastRecognitionSnapshotPath = _saveRecognitionSnapshots ? SaveRecognitionSnapshot(cropped) : null;
        }

        return text;
    }

    private async Task<string> GetTextWithPpOcrV6Async(ScreenRegion region, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var service = RequireService();
        using var screenshot = await service.TakeScreenshotBitmapAsync(cancellationToken);
        using var cropped = CropBitmap(screenshot, region);
        LastRecognitionSnapshotPath = SaveRecognitionSnapshot(cropped);
        return RunOcr(() =>
        {
            var recognizer = PpOcrRecognizerInstance.Value;
            LastTextRecognitionBackend = recognizer.ExecutionBackend;
            return recognizer.Recognize(cropped, cancellationToken);
        }, cancellationToken);
    }

    private static PpOcrRecognizer CreatePpOcrRecognizer()
    {
        return new PpOcrRecognizer();
    }

    private static PpOcrDetector CreatePpOcrDetector()
    {
        return new PpOcrDetector();
    }

    public string RecognizeTextInImageRegion(string imagePath, ScreenRegion region, TextRecognitionMode recognitionMode, CancellationToken cancellationToken = default)
    {
        if (recognitionMode != TextRecognitionMode.PpOcrV6Small)
        {
            throw new InvalidOperationException("图片识别测试目前仅支持 PP-OCRv6 小模型。");
        }

        using var source = BitmapFactory.DecodeFile(imagePath)
            ?? throw new InvalidOperationException("无法读取流程测试截图。");
        using var cropped = CropBitmap(source, region);
        return RunOcr(() =>
        {
            var recognizer = PpOcrRecognizerInstance.Value;
            LastTextRecognitionBackend = recognizer.ExecutionBackend;
            return recognizer.Recognize(cropped, cancellationToken);
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<OcrTextCandidate>> DetectTextCandidatesAsync(ScreenRegion region, TextRecognitionMode recognitionMode, bool useDetection, CancellationToken cancellationToken)
    {
        LastRecognitionSnapshotPath = null;
        if (recognitionMode != TextRecognitionMode.PpOcrV6Small)
        {
            throw new InvalidOperationException("OCR 多分支判断目前仅支持 PP-OCRv6 小模型。");
        }

        var service = RequireService();
        using var screenshot = await service.TakeScreenshotBitmapAsync(cancellationToken);
        using var searchBitmap = CropBitmapWithOffset(screenshot, region, out var offsetX, out var offsetY);
        LastRecognitionSnapshotPath = _saveRecognitionSnapshots ? SaveRecognitionSnapshot(searchBitmap) : null;
        return DetectOcrCandidates(searchBitmap, offsetX, offsetY, useDetection, cancellationToken: cancellationToken);
    }

    public FindAndTapImagePreviewResult PreviewFindAndTapInImage(string imagePath, ScreenRegion region, string? text, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new InvalidOperationException("查找并点击使用 OCR 时，文本/描述不能为空。");
        }

        using var source = BitmapFactory.DecodeFile(imagePath)
            ?? throw new InvalidOperationException("无法读取流程测试截图。");
        using var searchBitmap = CropBitmapWithOffset(source, region, out var offsetX, out var offsetY);
        var expectedText = text.Trim();
        var detectedCandidates = DetectOcrCandidates(searchBitmap, offsetX, offsetY, true, expectedText, cancellationToken);
        var candidates = new List<FindAndTapImagePreviewCandidate>();
        foreach (var detectedCandidate in detectedCandidates)
        {
            var globalQuad = detectedCandidate.QuadPoints
                .Select(point => new ScreenshotPreviewPoint(point.X, point.Y))
                .ToArray();
            var matched = ContainsText(detectedCandidate.Text, expectedText);
            var candidate = new FindAndTapImagePreviewCandidate(detectedCandidate.Text, globalQuad, detectedCandidate.CenterX, detectedCandidate.CenterY, matched);
            candidates.Add(candidate);
            if (matched)
            {
                return FindAndTapImagePreviewResult.FromCandidates(expectedText, candidates, candidate, LastTextRecognitionBackend ?? string.Empty);
            }
        }

        return FindAndTapImagePreviewResult.FromCandidates(expectedText, candidates, null, LastTextRecognitionBackend ?? string.Empty);
    }

    public IReadOnlyList<OcrTextCandidate> PreviewOcrCandidatesInImage(string imagePath, ScreenRegion region, bool useDetection, CancellationToken cancellationToken = default)
    {
        using var source = BitmapFactory.DecodeFile(imagePath)
            ?? throw new InvalidOperationException("无法读取流程测试截图。");
        using var searchBitmap = CropBitmapWithOffset(source, region, out var offsetX, out var offsetY);
        return DetectOcrCandidates(searchBitmap, offsetX, offsetY, useDetection, cancellationToken: cancellationToken);
    }

    private static T RunOcr<T>(Func<T> action, CancellationToken cancellationToken)
    {
        OcrGate.Wait(cancellationToken);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            return action();
        }
        finally
        {
            OcrGate.Release();
        }
    }

    private static Bitmap CropBitmap(Bitmap source, ScreenRegion region)
    {
        var left = Math.Clamp(region.Left, 0, Math.Max(0, source.Width - 1));
        var top = Math.Clamp(region.Top, 0, Math.Max(0, source.Height - 1));
        var right = Math.Clamp(region.Left + region.Width, left + 1, source.Width);
        var bottom = Math.Clamp(region.Top + region.Height, top + 1, source.Height);
        return Bitmap.CreateBitmap(source, left, top, right - left, bottom - top)
            ?? throw new InvalidOperationException("无法裁剪识别区域截图。");
    }

    private static Bitmap CropBitmapWithOffset(Bitmap source, ScreenRegion region, out int left, out int top)
    {
        if (region.Left == 0 && region.Top == 0 && region.Width == 0 && region.Height == 0)
        {
            left = 0;
            top = 0;
            return source.Copy(source.GetConfig() ?? Bitmap.Config.Argb8888!, false)
                ?? throw new InvalidOperationException("无法复制 OCR 搜索截图。");
        }

        left = Math.Clamp(region.Left, 0, Math.Max(0, source.Width - 1));
        top = Math.Clamp(region.Top, 0, Math.Max(0, source.Height - 1));
        var right = Math.Clamp(region.Left + region.Width, left + 1, source.Width);
        var bottom = Math.Clamp(region.Top + region.Height, top + 1, source.Height);
        return Bitmap.CreateBitmap(source, left, top, right - left, bottom - top)
            ?? throw new InvalidOperationException("无法裁剪 OCR 搜索区域截图。");
    }

    private static Bitmap CropQuadBitmap(Bitmap source, IReadOnlyList<PointF> quad)
    {
        var ordered = OrderQuad(quad);
        var topWidth = Distance(ordered[0], ordered[1]);
        var bottomWidth = Distance(ordered[3], ordered[2]);
        var leftHeight = Distance(ordered[0], ordered[3]);
        var rightHeight = Distance(ordered[1], ordered[2]);
        var cropWidth = Math.Max(1, (int)Math.Round(Math.Max(topWidth, bottomWidth)));
        var cropHeight = Math.Max(1, (int)Math.Round(Math.Max(leftHeight, rightHeight)));

        float[] sourcePoints =
        [
            ordered[0].X, ordered[0].Y,
            ordered[1].X, ordered[1].Y,
            ordered[2].X, ordered[2].Y,
            ordered[3].X, ordered[3].Y
        ];
        float[] destinationPoints =
        [
            0f, 0f,
            cropWidth - 1f, 0f,
            cropWidth - 1f, cropHeight - 1f,
            0f, cropHeight - 1f
        ];

        using var matrix = new Matrix();
        matrix.SetPolyToPoly(sourcePoints, 0, destinationPoints, 0, 4);
        var cropped = Bitmap.CreateBitmap(cropWidth, cropHeight, Bitmap.Config.Argb8888!);
        using var canvas = new Canvas(cropped);
        canvas.DrawColor(Color.White);
        using var paint = new Paint(PaintFlags.FilterBitmap);
        canvas.DrawBitmap(source, matrix, paint);

        if (cropHeight > cropWidth * 1.5f)
        {
            using var rotationMatrix = new Matrix();
            rotationMatrix.PostRotate(90f);
            var rotated = Bitmap.CreateBitmap(cropped, 0, 0, cropped.Width, cropped.Height, rotationMatrix, true)
                ?? throw new InvalidOperationException("无法旋转 OCR 裁剪图像。");
            cropped.Dispose();
            return rotated;
        }

        return cropped;
    }

    private static PointF[] OrderQuad(IReadOnlyList<PointF> points)
    {
        if (points.Count != 4)
        {
            throw new InvalidOperationException($"期望 4 个点，实际为 {points.Count} 个。");
        }

        var topLeft = points.OrderBy(point => point.X + point.Y).First();
        var bottomRight = points.OrderByDescending(point => point.X + point.Y).First();
        var topRight = points.OrderByDescending(point => point.X - point.Y).First();
        var bottomLeft = points.OrderBy(point => point.X - point.Y).First();
        return [topLeft, topRight, bottomRight, bottomLeft];
    }

    private static float Distance(PointF pointA, PointF pointB)
    {
        var deltaX = pointA.X - pointB.X;
        var deltaY = pointA.Y - pointB.Y;
        return MathF.Sqrt((deltaX * deltaX) + (deltaY * deltaY));
    }

    private static bool ContainsText(string actual, string expected)
    {
        return !string.IsNullOrWhiteSpace(actual) && actual.Contains(expected, StringComparison.OrdinalIgnoreCase);
    }

    private static IReadOnlyList<OcrTextCandidate> BuildOcrCandidates(
        Bitmap searchBitmap,
        int offsetX,
        int offsetY,
        PpOcrDetector detector,
        PpOcrRecognizer recognizer,
        string? stopAfterTextMatch,
        CancellationToken cancellationToken)
    {
        var results = new List<OcrTextCandidate>();
        foreach (var quad in detector.Detect(searchBitmap, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var quadBitmap = CropQuadBitmap(searchBitmap, quad);
            var actualText = recognizer.Recognize(quadBitmap, cancellationToken);
            var globalQuad = quad
                .Select(point => new ScreenPoint
                {
                    X = point.X + offsetX,
                    Y = point.Y + offsetY
                })
                .ToList();
            var centerX = (int)Math.Round(globalQuad.Average(point => point.X));
            var centerY = (int)Math.Round(globalQuad.Average(point => point.Y));
            results.Add(new OcrTextCandidate
            {
                Text = actualText,
                QuadPoints = globalQuad,
                CenterX = centerX,
                CenterY = centerY
            });
            if (!string.IsNullOrWhiteSpace(stopAfterTextMatch) && ContainsText(actualText, stopAfterTextMatch))
            {
                break;
            }
        }

        return results;
    }

    private IReadOnlyList<OcrTextCandidate> DetectOcrCandidates(
        Bitmap searchBitmap,
        int offsetX,
        int offsetY,
        bool useDetection,
        string? stopAfterTextMatch = null,
        CancellationToken cancellationToken = default)
    {
        return RunOcr(() =>
        {
            if (!useDetection)
            {
                var recognizerOnly = PpOcrRecognizerInstance.Value;
                LastTextRecognitionBackend = recognizerOnly.ExecutionBackend;
                return BuildSingleOcrCandidate(searchBitmap, offsetX, offsetY, recognizerOnly, cancellationToken);
            }

            var detector = PpOcrDetectorInstance.Value;
            var recognizer = PpOcrRecognizerInstance.Value;
            LastTextRecognitionBackend = $"DET: {detector.ExecutionBackend}; REC: {recognizer.ExecutionBackend}";
            return BuildOcrCandidates(searchBitmap, offsetX, offsetY, detector, recognizer, stopAfterTextMatch, cancellationToken);
        }, cancellationToken);
    }

    private static IReadOnlyList<OcrTextCandidate> BuildSingleOcrCandidate(Bitmap searchBitmap, int offsetX, int offsetY, PpOcrRecognizer recognizer, CancellationToken cancellationToken)
    {
        var actualText = recognizer.Recognize(searchBitmap, cancellationToken);
        var quadPoints = new List<ScreenPoint>
        {
            new() { X = offsetX, Y = offsetY },
            new() { X = offsetX + searchBitmap.Width, Y = offsetY },
            new() { X = offsetX + searchBitmap.Width, Y = offsetY + searchBitmap.Height },
            new() { X = offsetX, Y = offsetY + searchBitmap.Height }
        };

        return
        [
            new OcrTextCandidate
            {
                Text = actualText,
                QuadPoints = quadPoints,
                CenterX = offsetX + (searchBitmap.Width / 2),
                CenterY = offsetY + (searchBitmap.Height / 2)
            }
        ];
    }

    private static string FormatQuad(IEnumerable<PointF> points)
    {
        return string.Join(" ", points.Select(point => $"{Math.Round(point.X):0},{Math.Round(point.Y):0}"));
    }

    private static string? SaveRecognitionSnapshot(Bitmap bitmap)
    {
        if (!ExecutionLogSettings.SaveRecognitionSnapshots)
        {
            return null;
        }

        var folder = System.IO.Path.Combine(FileSystem.AppDataDirectory, "execution-log-images");
        Directory.CreateDirectory(folder);
        var targetPath = System.IO.Path.Combine(folder, $"recognition-{Guid.NewGuid():N}.png");
        using var output = File.Create(targetPath);
        if (!bitmap.Compress(Bitmap.CompressFormat.Png!, 100, output))
        {
            throw new InvalidOperationException("无法保存识别区域截图。");
        }

        return targetPath;
    }

    public sealed record FindAndTapImagePreviewCandidate(
        string Text,
        IReadOnlyList<ScreenshotPreviewPoint> QuadPoints,
        int TapX,
        int TapY,
        bool Matched);

    public sealed record FindAndTapImagePreviewResult(
        string ExpectedText,
        string? MatchedText,
        int? TapX,
        int? TapY,
        string CandidateSummary,
        ScreenshotPreviewAnnotation? Annotation,
        string ExecutionBackend)
    {
        public bool Matched => Annotation is not null && !string.IsNullOrWhiteSpace(MatchedText) && TapX.HasValue && TapY.HasValue;

        public static FindAndTapImagePreviewResult FromCandidates(
            string expectedText,
            IReadOnlyList<FindAndTapImagePreviewCandidate> candidates,
            FindAndTapImagePreviewCandidate? matchedCandidate,
            string executionBackend)
        {
            var summary = candidates.Count == 0
                ? "无检测结果"
                : string.Join(" | ", candidates.Take(8).Select(candidate => candidate.Text));

            if (matchedCandidate is null)
            {
                return new FindAndTapImagePreviewResult(expectedText, null, null, null, summary, null, executionBackend);
            }

            return new FindAndTapImagePreviewResult(
                expectedText,
                matchedCandidate.Text,
                matchedCandidate.TapX,
                matchedCandidate.TapY,
                summary,
                new ScreenshotPreviewAnnotation(matchedCandidate.QuadPoints, new ScreenshotPreviewPoint(matchedCandidate.TapX, matchedCandidate.TapY)),
                executionBackend);
        }
    }


    public Task SwipeAsync(int startX, int startY, int endX, int endY, int durationMilliseconds, CancellationToken cancellationToken)
    {
        var service = RequireService();
        return service.SwipeAsync(startX, startY, endX, endY, durationMilliseconds, cancellationToken);
    }

    public Task TapAsync(int x, int y, CancellationToken cancellationToken)
    {
        var service = RequireService();
        return service.TapAsync(x, y, cancellationToken);
    }

    public Task<FindAndTapResult> FindAndTapAsync(ScreenRegion region, TextRecognitionMode recognitionMode, string? className, string? text, int timeoutMilliseconds, CancellationToken cancellationToken)
    {
        return recognitionMode switch
        {
            TextRecognitionMode.PpOcrV6Small => FindAndTapWithOcrAsync(region, text, timeoutMilliseconds, cancellationToken),
            _ => FindAndTapWithAccessibilityAsync(region, className, text, timeoutMilliseconds, cancellationToken)
        };
    }

    private async Task<FindAndTapResult> FindAndTapWithAccessibilityAsync(ScreenRegion region, string? className, string? text, int timeoutMilliseconds, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(className) && string.IsNullOrWhiteSpace(text))
        {
            throw new InvalidOperationException("查找并点击使用无障碍节点时，类名和文本/描述不能同时为空。");
        }

        var service = RequireService();
        var timeout = TimeSpan.FromMilliseconds(Math.Max(0, timeoutMilliseconds));
        var stopwatch = Stopwatch.StartNew();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (service.TryFindFirstNode(region, className, text, out var node))
            {
                var x = node.Bounds.Left + node.Bounds.Width / 2;
                var y = node.Bounds.Top + node.Bounds.Height / 2;
                await service.TapAsync(x, y, cancellationToken);
                return new FindAndTapResult(true, $"{DescribeNode(node)}，点击 ({x},{y})，耗时 {stopwatch.Elapsed.TotalMilliseconds:0.##} ms");
            }

            if (stopwatch.Elapsed >= timeout)
            {
                throw new InvalidOperationException($"未找到匹配的无障碍节点：类名={className ?? string.Empty}，文本/描述={text ?? string.Empty}。");
            }

            await Task.Delay(200, cancellationToken);
        }
    }

    private async Task<FindAndTapResult> FindAndTapWithOcrAsync(ScreenRegion region, string? text, int timeoutMilliseconds, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new InvalidOperationException("查找并点击使用 OCR 时，文本/描述不能为空。");
        }

        var service = RequireService();
        var timeout = TimeSpan.FromMilliseconds(Math.Max(0, timeoutMilliseconds));
        var stopwatch = Stopwatch.StartNew();
        var expectedText = text.Trim();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var screenshot = await service.TakeScreenshotBitmapAsync(cancellationToken);
            using var searchBitmap = CropBitmapWithOffset(screenshot, region, out var offsetX, out var offsetY);
            foreach (var candidate in DetectOcrCandidates(searchBitmap, offsetX, offsetY, true, expectedText, cancellationToken))
            {
                if (!ContainsText(candidate.Text, expectedText))
                {
                    continue;
                }

                var globalQuad = candidate.QuadPoints.Select(point => new PointF(point.X, point.Y)).ToArray();
                await service.TapAsync(candidate.CenterX, candidate.CenterY, cancellationToken);
                return new FindAndTapResult(
                    true,
                    $"OCR 命中“{candidate.Text}” 四点=({FormatQuad(globalQuad)}) 点击 ({candidate.CenterX},{candidate.CenterY})，耗时 {stopwatch.Elapsed.TotalMilliseconds:0.##} ms");
            }

            if (stopwatch.Elapsed >= timeout)
            {
                throw new InvalidOperationException($"未找到匹配的 OCR 文本：文本/描述={expectedText}。");
            }

            await Task.Delay(200, cancellationToken);
        }
    }

    private static string DescribeNode(FlowBotAccessibilityService.AccessibilityNodeSnapshot node)
    {
        var name = !string.IsNullOrWhiteSpace(node.Text) ? node.Text : !string.IsNullOrWhiteSpace(node.ContentDescription) ? node.ContentDescription : node.ResourceId;
        return $"节点“{name}” 类名={node.ClassName} 区域=({node.Bounds.Left},{node.Bounds.Top},{node.Bounds.Width},{node.Bounds.Height})";
    }

    public Task DelayAsync(int durationMilliseconds, CancellationToken cancellationToken)
    {
        return Task.Delay(durationMilliseconds, cancellationToken);
    }

    public Task PlayToneAsync(int durationMilliseconds, bool useSystemTone, ToneKind toneKind, CancellationToken cancellationToken)
    {
        if (!useSystemTone)
        {
            return Task.CompletedTask;
        }

        using var toneGenerator = new ToneGenerator(Android.Media.Stream.Notification, 100);
        toneGenerator.StartTone(MapTone(toneKind), Math.Max(100, durationMilliseconds));
        return Task.Delay(Math.Max(100, durationMilliseconds), cancellationToken);
    }

    public Task VibrateAsync(VibrationPattern pattern, int durationMilliseconds, CancellationToken cancellationToken)
    {
        var vibrator = GetVibrator();
        if (vibrator is null || !vibrator.HasVibrator)
        {
            return Task.CompletedTask;
        }

        var timings = CreateVibrationTimings(pattern, Math.Max(80, durationMilliseconds));
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            vibrator.Vibrate(VibrationEffect.CreateWaveform(timings, -1));
        }
        else
        {
            vibrator.Vibrate(timings, -1);
        }

        return Task.Delay((int)Math.Min(int.MaxValue, timings.Sum()), cancellationToken);
    }

    public Task LaunchAppAsync(string packageName, string? action, string? dataUri, CancellationToken cancellationToken)
    {
        var service = RequireService();
        return service.LaunchAppAsync(packageName, action, dataUri, cancellationToken);
    }

    public Task SendSystemKeyAsync(SystemKeyKind systemKeyKind, CancellationToken cancellationToken)
    {
        var service = RequireService();
        return service.SendSystemKeyAsync(systemKeyKind, cancellationToken);
    }

    public Task SetMediaMutedAsync(bool muted, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!muted && _savedMediaVolume is null)
        {
            return Task.CompletedTask;
        }

        var audioManager = Android.App.Application.Context.GetSystemService(Android.Content.Context.AudioService) as AudioManager
            ?? throw new InvalidOperationException("无法获取系统音量服务。");
        if (audioManager.IsVolumeFixed)
        {
            throw new InvalidOperationException("当前设备不允许调整媒体音量。");
        }

        if (muted)
        {
            if (_savedMediaVolume is null)
            {
                _savedMediaVolume = audioManager.GetStreamVolume(Android.Media.Stream.Music);
                _savedMediaMuted = audioManager.IsStreamMute(Android.Media.Stream.Music);
            }

            audioManager.SetStreamVolume(Android.Media.Stream.Music, 0, VolumeNotificationFlags.RemoveSoundAndVibrate);
            audioManager.AdjustStreamVolume(Android.Media.Stream.Music, Adjust.Mute, VolumeNotificationFlags.RemoveSoundAndVibrate);
            if (audioManager.GetStreamVolume(Android.Media.Stream.Music) != 0)
            {
                throw new InvalidOperationException("系统未将媒体音量设为 0，请检查系统音量设置及应用权限。");
            }
        }
        else
        {
            var originalVolume = Math.Clamp(_savedMediaVolume!.Value, 0,
                audioManager.GetStreamMaxVolume(Android.Media.Stream.Music));
            audioManager.AdjustStreamVolume(Android.Media.Stream.Music, Adjust.Unmute, VolumeNotificationFlags.RemoveSoundAndVibrate);
            audioManager.SetStreamVolume(Android.Media.Stream.Music, originalVolume,
                VolumeNotificationFlags.RemoveSoundAndVibrate);
            if (_savedMediaMuted)
            {
                audioManager.AdjustStreamVolume(Android.Media.Stream.Music, Adjust.Mute, VolumeNotificationFlags.RemoveSoundAndVibrate);
            }

            if (audioManager.GetStreamVolume(Android.Media.Stream.Music) != originalVolume
                || audioManager.IsStreamMute(Android.Media.Stream.Music) != _savedMediaMuted)
            {
                throw new InvalidOperationException("系统未恢复原媒体音量或静音状态，请检查系统音量设置。");
            }

            _savedMediaVolume = null;
        }

        return Task.CompletedTask;
    }

    private static Tone MapTone(ToneKind toneKind)
    {
        return toneKind switch
        {
            ToneKind.Confirm => Tone.PropAck,
            ToneKind.Alert => Tone.SupPip,
            ToneKind.Error => Tone.PropNack,
            _ => Tone.PropBeep
        };
    }

    private static long[] CreateVibrationTimings(VibrationPattern pattern, int durationMilliseconds)
    {
        return pattern switch
        {
            VibrationPattern.Double => [0, 90, 80, 120],
            VibrationPattern.Long => [0, Math.Max(350, durationMilliseconds)],
            VibrationPattern.Success => [0, 70, 60, 150],
            VibrationPattern.Warning => [0, 180, 90, 180, 90, 260],
            _ => [0, Math.Max(80, durationMilliseconds)]
        };
    }

    private static Vibrator? GetVibrator()
    {
        var context = Android.App.Application.Context;
        if (OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            return (context.GetSystemService(Android.Content.Context.VibratorManagerService) as VibratorManager)?.DefaultVibrator;
        }

        return context.GetSystemService(Android.Content.Context.VibratorService) as Vibrator;
    }

    private static FlowBotAccessibilityService RequireService()
    {
        return FlowBotAccessibilityService.Current
            ?? throw new InvalidOperationException("请先在系统无障碍设置中启用 FlowBot Automation 服务。");
    }

    private sealed class PpOcrRecognizer : IDisposable
    {
        private int[] _pixels = [];
        private byte[] _bgr = [];

        public string ExecutionBackend => "SimdPaddleOCR 3.0 / small（Auto CPU/Vulkan）";

        public string Recognize(Bitmap bitmap, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bgr = CopyBgr24(bitmap);
            var result = SimdPaddleOcrInstance.Value.Recognizer.Recognize(
                bgr,
                bitmap.Width,
                bitmap.Height,
                bitmap.Width * 3,
                ImagePixelFormat.Bgr24,
                new PaddleOcrRunOptions());
            cancellationToken.ThrowIfCancellationRequested();
            return result.Text;
        }

        public void Dispose()
        {
        }

        private byte[] CopyBgr24(Bitmap bitmap)
        {
            var width = bitmap.Width;
            var height = bitmap.Height;
            var pixelCount = width * height;
            if (_pixels.Length < pixelCount)
            {
                _pixels = new int[pixelCount];
            }
            if (_bgr.Length < pixelCount * 3)
            {
                _bgr = new byte[pixelCount * 3];
            }

            bitmap.GetPixels(_pixels, 0, width, 0, 0, width, height);
            for (var pixelIndex = 0; pixelIndex < pixelCount; pixelIndex++)
            {
                var pixel = _pixels[pixelIndex];
                var offset = pixelIndex * 3;
                _bgr[offset] = (byte)(pixel & 255);
                _bgr[offset + 1] = (byte)((pixel >> 8) & 255);
                _bgr[offset + 2] = (byte)((pixel >> 16) & 255);
            }

            return _bgr.AsSpan(0, pixelCount * 3).ToArray();
        }
    }

    private sealed class PpOcrDetector : IDisposable
    {
        private int[] _pixels = [];
        private byte[] _bgr = [];

        public string ExecutionBackend => "SimdPaddleOCR 3.0 / small（Auto CPU/Vulkan）";

        public IReadOnlyList<PointF[]> Detect(Bitmap bitmap, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bgr = CopyBgr24(bitmap);
            var result = SimdPaddleOcrInstance.Value.Detector.Detect(
                bgr,
                bitmap.Width,
                bitmap.Height,
                bitmap.Width * 3,
                ImagePixelFormat.Bgr24);
            cancellationToken.ThrowIfCancellationRequested();

            return result.Boxes
                .Select(box => new[]
                {
                    new PointF(box.X1, box.Y1),
                    new PointF(box.X2, box.Y2),
                    new PointF(box.X3, box.Y3),
                    new PointF(box.X4, box.Y4)
                })
                .ToList();
        }

        public void Dispose()
        {
        }

        private byte[] CopyBgr24(Bitmap bitmap)
        {
            var width = bitmap.Width;
            var height = bitmap.Height;
            var pixelCount = width * height;
            if (_pixels.Length < pixelCount)
            {
                _pixels = new int[pixelCount];
            }
            if (_bgr.Length < pixelCount * 3)
            {
                _bgr = new byte[pixelCount * 3];
            }

            bitmap.GetPixels(_pixels, 0, width, 0, 0, width, height);
            for (var pixelIndex = 0; pixelIndex < pixelCount; pixelIndex++)
            {
                var pixel = _pixels[pixelIndex];
                var offset = pixelIndex * 3;
                _bgr[offset] = (byte)(pixel & 255);
                _bgr[offset + 1] = (byte)((pixel >> 8) & 255);
                _bgr[offset + 2] = (byte)((pixel >> 16) & 255);
            }

            return _bgr.AsSpan(0, pixelCount * 3).ToArray();
        }
    }

    private static readonly Lazy<PaddleOcrAll> SimdPaddleOcrInstance = new(() =>
        PaddleOcrAll.Load(ChineseV6SmallModels.Default, new PaddleOcrOptions
        {
            LineWorkerCount = 2,
            DetIntraOpThreads = 2
        }));

#if false
    private sealed class LegacyPpOcrRecognizer : IDisposable
    {
        private readonly InferenceSession _session;
        private readonly IReadOnlyList<string> _characters;
        private readonly string _inputName;
        private readonly string _outputName;
        private int[] _pixels = [];
        private float[] _inputBuffer = [];

        public string ExecutionBackend { get; }

        public PpOcrRecognizer(string modelPath, IReadOnlyList<string> characters)
        {
            (_session, ExecutionBackend) = CreateOcrSession(modelPath);
            _characters = characters;
            _inputName = _session.InputMetadata.Keys.First();
            _outputName = _session.OutputMetadata.Keys.First();
        }

        public string Recognize(Bitmap bitmap, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var inputBitmap = ResizeForPpOcr(bitmap);
            var tensor = CreateInputTensor(inputBitmap);
            var input = NamedOnnxValue.CreateFromTensor(_inputName, tensor);
            using var results = _session.Run([input]);
            cancellationToken.ThrowIfCancellationRequested();
            var output = results.First(result => result.Name == _outputName).AsTensor<float>();
            return Decode(output, cancellationToken);
        }

        public void Dispose() => _session.Dispose();

        private Bitmap ResizeForPpOcr(Bitmap source)
        {
            var ratio = source.Width / (float)Math.Max(1, source.Height);
            var width = Math.Min(PpOcrMaxInputWidth, Math.Max(1, (int)Math.Ceiling(PpOcrInputHeight * ratio)));
            return Bitmap.CreateScaledBitmap(source, width, PpOcrInputHeight, true)
                ?? throw new InvalidOperationException("无法缩放 OCR 输入图像。");
        }

        private DenseTensor<float> CreateInputTensor(Bitmap bitmap)
        {
            var width = bitmap.Width;
            var height = bitmap.Height;
            var pixelCount = width * height;
            if (_pixels.Length < pixelCount) _pixels = new int[pixelCount];
            if (_inputBuffer.Length < pixelCount * 3) _inputBuffer = new float[pixelCount * 3];
            bitmap.GetPixels(_pixels, 0, width, 0, 0, width, height);
            for (var pixelIndex = 0; pixelIndex < pixelCount; pixelIndex++)
            {
                var pixel = _pixels[pixelIndex];
                _inputBuffer[pixelIndex] = NormalizeChannel((pixel >> 16) & 255);
                _inputBuffer[pixelCount + pixelIndex] = NormalizeChannel((pixel >> 8) & 255);
                _inputBuffer[(pixelCount * 2) + pixelIndex] = NormalizeChannel(pixel & 255);
            }

            return new DenseTensor<float>(_inputBuffer.AsMemory(0, pixelCount * 3), [1, 3, height, width]);
        }

        private static float NormalizeChannel(int value) => ((value / 255f) - 0.5f) / 0.5f;

        private string Decode(Tensor<float> output, CancellationToken cancellationToken)
        {
            var dimensions = output.Dimensions.ToArray();
            if (dimensions.Length != 3 || dimensions[0] != 1)
            {
                throw new InvalidOperationException($"PP-OCRv6 输出形状异常：{string.Join(',', dimensions)}。");
            }

            var timeSteps = dimensions[1];
            var classCount = dimensions[2];
            var characters = _characters;
            var hasImplicitSpace = characters.Count + 2 == classCount;

            var result = new List<string>();
            var lastIndex = 0;
            var scores = output is DenseTensor<float> dense ? dense.Buffer.Span : output.ToArray().AsSpan();
            for (var step = 0; step < timeSteps; step++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var bestIndex = 0;
                var bestScore = float.NegativeInfinity;
                for (var classIndex = 0; classIndex < classCount; classIndex++)
                {
                    var score = scores[(step * classCount) + classIndex];
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestIndex = classIndex;
                    }
                }

                if (bestIndex != 0 && bestIndex != lastIndex)
                {
                    var characterIndex = bestIndex - 1;
                    if (characterIndex >= 0 && characterIndex < characters.Count)
                    {
                        result.Add(characters[characterIndex]);
                    }
                    else if (hasImplicitSpace && characterIndex == characters.Count)
                    {
                        result.Add(" ");
                    }
                }

                lastIndex = bestIndex;
            }

            return string.Concat(result);
        }
    }

    private sealed class PpOcrDetector : IDisposable
    {
        private readonly InferenceSession _session;
        private readonly string _inputName;
        private readonly string _outputName;
        private int[] _pixels = [];
        private float[] _inputBuffer = [];
        private byte[] _mask = [];
        private readonly Queue<int> _queue = new();
        private readonly List<int> _component = [];

        public PpOcrDetector(string modelPath)
        {
            (_session, ExecutionBackend) = CreateOcrSession(modelPath);
            _inputName = _session.InputMetadata.Keys.First();
            _outputName = _session.OutputMetadata.Keys.First();
        }

        public string ExecutionBackend { get; }

        public IReadOnlyList<PointF[]> Detect(Bitmap bitmap, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var resized = ResizeForDetection(bitmap, out var originalWidth, out var originalHeight);
            var tensor = CreateInputTensor(resized);
            var input = NamedOnnxValue.CreateFromTensor(_inputName, tensor);
            using var results = _session.Run([input]);
            cancellationToken.ThrowIfCancellationRequested();
            var output = results.First(result => result.Name == _outputName).AsTensor<float>();
            return Decode(output, originalWidth, originalHeight, cancellationToken);
        }

        public void Dispose() => _session.Dispose();

        private static Bitmap ResizeForDetection(Bitmap source, out int originalWidth, out int originalHeight)
        {
            originalWidth = source.Width;
            originalHeight = source.Height;
            var maxSide = Math.Max(source.Width, source.Height);
            var ratio = maxSide <= PpOcrDetLimitSideLen ? 1f : PpOcrDetLimitSideLen / (float)maxSide;
            var resizedWidth = Math.Max(32, (int)Math.Round((source.Width * ratio) / 32f) * 32);
            var resizedHeight = Math.Max(32, (int)Math.Round((source.Height * ratio) / 32f) * 32);
            return Bitmap.CreateScaledBitmap(source, resizedWidth, resizedHeight, true)
                ?? throw new InvalidOperationException("无法缩放 OCR 检测输入图像。");
        }

        private DenseTensor<float> CreateInputTensor(Bitmap bitmap)
        {
            var width = bitmap.Width;
            var height = bitmap.Height;
            var pixelCount = width * height;
            if (_pixels.Length < pixelCount) _pixels = new int[pixelCount];
            if (_inputBuffer.Length < pixelCount * 3) _inputBuffer = new float[pixelCount * 3];
            bitmap.GetPixels(_pixels, 0, width, 0, 0, width, height);
            for (var pixelIndex = 0; pixelIndex < pixelCount; pixelIndex++)
            {
                var pixel = _pixels[pixelIndex];
                _inputBuffer[pixelIndex] = NormalizeChannel((pixel >> 16) & 255, 0.485f, 0.229f);
                _inputBuffer[pixelCount + pixelIndex] = NormalizeChannel((pixel >> 8) & 255, 0.456f, 0.224f);
                _inputBuffer[(pixelCount * 2) + pixelIndex] = NormalizeChannel(pixel & 255, 0.406f, 0.225f);
            }

            return new DenseTensor<float>(_inputBuffer.AsMemory(0, pixelCount * 3), [1, 3, height, width]);
        }

        private static float NormalizeChannel(int value, float mean, float std)
        {
            return ((value / 255f) - mean) / std;
        }

        private IReadOnlyList<PointF[]> Decode(Tensor<float> output, int originalWidth, int originalHeight, CancellationToken cancellationToken)
        {
            var dimensions = output.Dimensions.ToArray();
            if (dimensions.Length != 4 || dimensions[0] != 1 || dimensions[1] != 1)
            {
                throw new InvalidOperationException($"PP-OCR det 输出形状异常：{string.Join(',', dimensions)}。");
            }

            var height = dimensions[2];
            var width = dimensions[3];
            var pixelCount = height * width;
            if (_mask.Length < pixelCount) _mask = new byte[pixelCount];
            var mask = _mask;
            var probabilities = output is DenseTensor<float> dense ? dense.Buffer.Span : output.ToArray().AsSpan();
            for (var pixelIndex = 0; pixelIndex < pixelCount; pixelIndex++)
            {
                mask[pixelIndex] = probabilities[pixelIndex] >= PpOcrDetThreshold ? (byte)1 : (byte)0;
            }

            var queue = _queue;
            var component = _component;
            queue.Clear();
            component.Clear();
            var quads = new List<PointF[]>();
            var scaleX = originalWidth / (float)width;
            var scaleY = originalHeight / (float)height;
            for (var row = 0; row < height; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                for (var col = 0; col < width; col++)
                {
                    var startIndex = (row * width) + col;
                    if (mask[startIndex] != 1)
                    {
                        continue;
                    }

                    component.Clear();
                    Enqueue(startIndex);
                    while (queue.Count > 0)
                    {
                        var current = queue.Dequeue();
                        component.Add(current);
                        if ((component.Count & 1023) == 0)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                        }

                        var currentRow = current / width;
                        var currentCol = current % width;
                        if (currentRow > 0) Enqueue(current - width);
                        if (currentRow + 1 < height) Enqueue(current + width);
                        if (currentCol > 0) Enqueue(current - 1);
                        if (currentCol + 1 < width) Enqueue(current + 1);
                    }

                    if (component.Count < PpOcrDetMinArea)
                    {
                        continue;
                    }

                    var boundaryPoints = ExtractBoundaryPoints(component, mask, height, width, scaleX, scaleY);
                    if (boundaryPoints.Count == 0)
                    {
                        continue;
                    }

                    var hull = ConvexHull(boundaryPoints);
                    if (hull.Count == 0)
                    {
                        continue;
                    }

                    quads.Add(ToRoundedQuad(MinAreaQuad(ExpandPolygon(hull, PpOcrDetUnclipRatio), originalWidth, originalHeight)));
                }
            }

            return quads
                .OrderBy(quad => quad.Min(point => point.Y))
                .ThenBy(quad => quad.Min(point => point.X))
                .ToList();

            void Enqueue(int pixelIndex)
            {
                if (mask[pixelIndex] != 1) return;
                mask[pixelIndex] = 2;
                queue.Enqueue(pixelIndex);
            }
        }

        private static List<PointF> ExtractBoundaryPoints(IReadOnlyList<int> component, byte[] mask, int height, int width, float scaleX, float scaleY)
        {
            var points = new List<PointF>();
            foreach (var pixelIndex in component)
            {
                var row = pixelIndex / width;
                var col = pixelIndex % width;
                var left = col * scaleX;
                var top = row * scaleY;
                var right = (col + 1) * scaleX;
                var bottom = (row + 1) * scaleY;

                if (row == 0 || mask[pixelIndex - width] == 0)
                {
                    points.Add(new PointF(left, top));
                    points.Add(new PointF(right, top));
                }
                if (row == height - 1 || mask[pixelIndex + width] == 0)
                {
                    points.Add(new PointF(left, bottom));
                    points.Add(new PointF(right, bottom));
                }
                if (col == 0 || mask[pixelIndex - 1] == 0)
                {
                    points.Add(new PointF(left, top));
                    points.Add(new PointF(left, bottom));
                }
                if (col == width - 1 || mask[pixelIndex + 1] == 0)
                {
                    points.Add(new PointF(right, top));
                    points.Add(new PointF(right, bottom));
                }
            }

            return points;
        }

        private static List<PointF> ConvexHull(IReadOnlyList<PointF> points)
        {
            var uniquePoints = points
                .DistinctBy(point => (Math.Round(point.X, 4), Math.Round(point.Y, 4)))
                .OrderBy(point => point.X)
                .ThenBy(point => point.Y)
                .ToList();
            if (uniquePoints.Count <= 1)
            {
                return uniquePoints;
            }

            var lower = new List<PointF>();
            foreach (var point in uniquePoints)
            {
                while (lower.Count >= 2 && Cross(lower[^2], lower[^1], point) <= 0f)
                {
                    lower.RemoveAt(lower.Count - 1);
                }

                lower.Add(point);
            }

            var upper = new List<PointF>();
            for (var index = uniquePoints.Count - 1; index >= 0; index--)
            {
                var point = uniquePoints[index];
                while (upper.Count >= 2 && Cross(upper[^2], upper[^1], point) <= 0f)
                {
                    upper.RemoveAt(upper.Count - 1);
                }

                upper.Add(point);
            }

            lower.RemoveAt(lower.Count - 1);
            upper.RemoveAt(upper.Count - 1);
            lower.AddRange(upper);
            return lower;
        }

        private static float Cross(PointF origin, PointF pointA, PointF pointB)
        {
            return ((pointA.X - origin.X) * (pointB.Y - origin.Y)) - ((pointA.Y - origin.Y) * (pointB.X - origin.X));
        }

        private static List<PointF> ExpandPolygon(IReadOnlyList<PointF> points, float ratio)
        {
            if (ratio <= 1f)
            {
                return points.ToList();
            }

            var centerX = points.Average(point => point.X);
            var centerY = points.Average(point => point.Y);
            return points
                .Select(point => new PointF(centerX + ((point.X - centerX) * ratio), centerY + ((point.Y - centerY) * ratio)))
                .ToList();
        }

        private static PointF[] MinAreaQuad(IReadOnlyList<PointF> points, int originalWidth, int originalHeight)
        {
            if (points.Count == 1)
            {
                return [points[0], points[0], points[0], points[0]];
            }

            if (points.Count == 2)
            {
                return [points[0], points[1], points[1], points[0]];
            }

            PointF[]? bestQuad = null;
            var bestArea = float.MaxValue;
            for (var index = 0; index < points.Count; index++)
            {
                var start = points[index];
                var end = points[(index + 1) % points.Count];
                var deltaX = end.X - start.X;
                var deltaY = end.Y - start.Y;
                var edgeLength = MathF.Sqrt((deltaX * deltaX) + (deltaY * deltaY));
                if (edgeLength <= 0f)
                {
                    continue;
                }

                var axisX = deltaX / edgeLength;
                var axisY = deltaY / edgeLength;
                var orthoX = -axisY;
                var orthoY = axisX;

                var minX = float.MaxValue;
                var maxX = float.MinValue;
                var minY = float.MaxValue;
                var maxY = float.MinValue;
                foreach (var point in points)
                {
                    var projectionX = (point.X * axisX) + (point.Y * axisY);
                    var projectionY = (point.X * orthoX) + (point.Y * orthoY);
                    minX = Math.Min(minX, projectionX);
                    maxX = Math.Max(maxX, projectionX);
                    minY = Math.Min(minY, projectionY);
                    maxY = Math.Max(maxY, projectionY);
                }

                var area = (maxX - minX) * (maxY - minY);
                if (area >= bestArea)
                {
                    continue;
                }

                bestArea = area;
                bestQuad =
                [
                    new PointF((axisX * minX) + (orthoX * minY), (axisY * minX) + (orthoY * minY)),
                    new PointF((axisX * maxX) + (orthoX * minY), (axisY * maxX) + (orthoY * minY)),
                    new PointF((axisX * maxX) + (orthoX * maxY), (axisY * maxX) + (orthoY * maxY)),
                    new PointF((axisX * minX) + (orthoX * maxY), (axisY * minX) + (orthoY * maxY))
                ];
            }

            if (bestQuad is null)
            {
                throw new InvalidOperationException("无法计算 OCR 检测四点框。");
            }

            var ordered = OrderQuad(bestQuad);
            return ordered
                .Select(point => new PointF(Math.Clamp(point.X, 0f, originalWidth), Math.Clamp(point.Y, 0f, originalHeight)))
                .ToArray();
        }

        private static PointF[] ToRoundedQuad(IReadOnlyList<PointF> points)
        {
            return points
                .Select(point => new PointF((float)Math.Round(point.X), (float)Math.Round(point.Y)))
                .ToArray();
        }
    }
#endif
}
