using Android.Graphics;
using FlowBot.Core;

namespace FlowBot.App;

internal sealed class FlowTriggerDetector
{
    private readonly FlowTrigger _trigger;
    private readonly AndroidAutomationRuntime _runtime = new(saveRecognitionSnapshots: false);
    private readonly int[]? _templatePixels;
    private readonly int[]? _pixels;

    public FlowTriggerDetector(FlowTrigger trigger)
    {
        _trigger = trigger;
        if (trigger.IntervalMilliseconds < 100)
        {
            throw new InvalidOperationException("触发器检测间隔不能小于 100 毫秒。");
        }

        if (trigger.Region.Left < 0 || trigger.Region.Top < 0 || trigger.Region.Width <= 0 || trigger.Region.Height <= 0)
        {
            throw new InvalidOperationException("触发器区域必须是有效的屏幕区域。");
        }

        if (trigger.RecognitionMode == TriggerRecognitionMode.Image)
        {
            if (trigger.SimilarityPercent is < 1 or > 100)
            {
                throw new InvalidOperationException("图片相似度必须在 1 到 100 之间。");
            }

            var bytes = Convert.FromBase64String(trigger.TemplatePngBase64);
            using var bitmap = BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length)
                ?? throw new InvalidOperationException("无法读取触发器模板图片，请重新设置。");
            if (bitmap.Width != trigger.Region.Width || bitmap.Height != trigger.Region.Height)
            {
                throw new InvalidOperationException("模板图片尺寸与检测区域不一致，请重新截取模板。");
            }

            _templatePixels = new int[checked(bitmap.Width * bitmap.Height)];
            bitmap.GetPixels(_templatePixels, 0, bitmap.Width, 0, 0, bitmap.Width, bitmap.Height);
            _pixels = new int[_templatePixels.Length];
        }
        else if (string.IsNullOrWhiteSpace(trigger.ExpectedText))
        {
            throw new InvalidOperationException("触发器目标文字不能为空。");
        }
        else if (trigger.RecognitionMode is not (TriggerRecognitionMode.AccessibilityText or TriggerRecognitionMode.PpOcrV6Small))
        {
            throw new InvalidOperationException("不支持的触发器识别方式。");
        }
    }

    public async Task<bool> IsMatchedAsync(CancellationToken cancellationToken)
    {
        if (_templatePixels is null)
        {
            var mode = _trigger.RecognitionMode == TriggerRecognitionMode.PpOcrV6Small
                ? TextRecognitionMode.PpOcrV6Small : TextRecognitionMode.AccessibilityText;
            var text = await _runtime.GetTextInRegionAsync(_trigger.Region, mode, cancellationToken);
            return AutomationPlanRunner.IsMatch(text, _trigger.ExpectedText, _trigger.MatchMode);
        }

        var service = FlowBotAccessibilityService.Current
            ?? throw new InvalidOperationException("无障碍服务未连接。");
        using var screenshot = await service.TakeScreenshotBitmapAsync(cancellationToken);
        var region = _trigger.Region;
        if ((long)region.Left + region.Width > screenshot.Width || (long)region.Top + region.Height > screenshot.Height)
        {
            throw new InvalidOperationException("触发器区域超出当前屏幕，请重新设置。");
        }

        screenshot.GetPixels(_pixels!, 0, region.Width, region.Left, region.Top, region.Width, region.Height);
        return ImageSimilarity.IsMatch(_pixels!, _templatePixels, _trigger.SimilarityPercent, cancellationToken);
    }
}
