using System.Diagnostics;
using Android.Graphics;
using FlowBot.Core;

namespace FlowBot.App;

public partial class FlowEditorPage
{
    private string _triggerTemplatePngBase64 = string.Empty;

    private void InitializeTriggerEditor()
    {
        _triggerModePicker.ItemsSource = new[] { "无障碍文本", "PP-OCRv6 小模型", "图片相似度" };
        _triggerMatchPicker.ItemsSource = AutomationDisplayNames.MatchModeDisplayNames.ToList();
    }

    private void ApplyTriggerToUi(FlowTrigger? trigger)
    {
        trigger ??= new FlowTrigger();
        _triggerEnabledSwitch.IsToggled = trigger.Enabled;
        _triggerRepeatSwitch.IsToggled = trigger.Repeat;
        _triggerModePicker.SelectedIndex = (int)trigger.RecognitionMode;
        _triggerMatchPicker.SelectedIndex = (int)trigger.MatchMode;
        _triggerLeftEntry.Text = trigger.Region.Left.ToString();
        _triggerTopEntry.Text = trigger.Region.Top.ToString();
        _triggerWidthEntry.Text = trigger.Region.Width.ToString();
        _triggerHeightEntry.Text = trigger.Region.Height.ToString();
        _triggerTextEntry.Text = trigger.ExpectedText;
        _triggerIntervalEntry.Text = trigger.IntervalMilliseconds.ToString();
        _triggerSimilarityEntry.Text = trigger.SimilarityPercent.ToString();
        _triggerTemplatePngBase64 = trigger.TemplatePngBase64;
        UpdateTriggerTemplateLabel();
    }

    private void UpdateTriggerTemplateLabel()
    {
        _triggerTemplateLabel.Text = string.IsNullOrEmpty(_triggerTemplatePngBase64)
            ? "未设置图片模板；请先选择测试截图并填写区域。"
            : "已设置图片模板；修改区域后请重新截取。";
    }

    private ScreenRegion ReadTriggerRegion()
    {
        if (!int.TryParse(_triggerLeftEntry.Text, out var left) || left < 0
            || !int.TryParse(_triggerTopEntry.Text, out var top) || top < 0
            || !int.TryParse(_triggerWidthEntry.Text, out var width) || width <= 0
            || !int.TryParse(_triggerHeightEntry.Text, out var height) || height <= 0)
        {
            throw new InvalidOperationException("请填写有效的触发器区域。");
        }

        return new ScreenRegion { Left = left, Top = top, Width = width, Height = height };
    }

    private FlowTrigger ReadTriggerFromUi()
    {
        if (_triggerModePicker.SelectedIndex is < 0 or > 2 || _triggerMatchPicker.SelectedIndex is < 0 or > 3)
        {
            throw new InvalidOperationException("请选择识别方式和文字匹配方式。");
        }
        if (!int.TryParse(_triggerIntervalEntry.Text, out var interval) || interval < 100)
        {
            throw new InvalidOperationException("检测间隔不能小于 100 毫秒。");
        }
        if (!int.TryParse(_triggerSimilarityEntry.Text, out var similarity) || similarity is < 1 or > 100)
        {
            throw new InvalidOperationException("图片相似度必须在 1 到 100 之间。");
        }

        var trigger = new FlowTrigger
        {
            Enabled = _triggerEnabledSwitch.IsToggled,
            Repeat = _triggerRepeatSwitch.IsToggled,
            RecognitionMode = (TriggerRecognitionMode)_triggerModePicker.SelectedIndex,
            MatchMode = (TextMatchMode)_triggerMatchPicker.SelectedIndex,
            Region = ReadTriggerRegion(),
            ExpectedText = _triggerTextEntry.Text?.Trim() ?? string.Empty,
            IntervalMilliseconds = interval,
            SimilarityPercent = similarity,
            TemplatePngBase64 = _triggerTemplatePngBase64
        };
        _ = new FlowTriggerDetector(trigger);
        return trigger;
    }

    private async void OnCaptureTriggerTemplateClicked(object? sender, EventArgs e)
    {
        try
        {
            var path = _currentPlan?.ScreenshotImagePath;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                throw new InvalidOperationException("请先在流程概览中选择一张测试截图。");
            }

            var region = ReadTriggerRegion();
            using var screenshot = BitmapFactory.DecodeFile(path)
                ?? throw new InvalidOperationException("无法读取测试截图。");
            if ((long)region.Left + region.Width > screenshot.Width || (long)region.Top + region.Height > screenshot.Height)
            {
                throw new InvalidOperationException("触发器区域超出测试截图。");
            }

            using var cropped = Bitmap.CreateBitmap(screenshot, region.Left, region.Top, region.Width, region.Height)
                ?? throw new InvalidOperationException("无法截取模板图片。");
            using var output = new MemoryStream();
            if (!cropped.Compress(Bitmap.CompressFormat.Png!, 100, output))
            {
                throw new InvalidOperationException("无法编码模板图片。");
            }
            _triggerTemplatePngBase64 = Convert.ToBase64String(output.ToArray());
            UpdateTriggerTemplateLabel();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("截取模板失败", ex.Message, "确定");
        }
    }

    private async void OnSaveTriggerClicked(object? sender, EventArgs e)
    {
        if (_currentPlan is null) return;
        try
        {
            _currentPlan.Trigger = _triggerEnabledSwitch.IsToggled ? ReadTriggerFromUi() : null;
            _currentPlan.SourceText = FlowDslSerializer.Serialize(_currentPlan, _currentPlan.Mode);
            SavePlans();
            _advancedSourceEditor.Text = _currentPlan.SourceText;
            _statusLabel.Text = _currentPlan.Trigger is null ? "已关闭触发器。" : "触发器已保存。";
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("保存触发器失败", ex.Message, "确定");
        }
    }

    private async void OnTestTriggerClicked(object? sender, EventArgs e)
    {
        try
        {
            var detector = new FlowTriggerDetector(ReadTriggerFromUi());
            await DisplayAlertAsync("触发器测试", "点击确定后将在 5 秒后检测，请切换到目标界面；完成后返回 FlowBot 查看结果。", "确定");
            _statusLabel.Text = "触发器测试将在 5 秒后进行，请切换到目标界面。";
            await Task.Delay(5000);
            var stopwatch = Stopwatch.StartNew();
            var matched = await detector.IsMatchedAsync(CancellationToken.None);
            await DisplayAlertAsync("触发器测试", $"{(matched ? "命中" : "未命中")}，耗时 {stopwatch.Elapsed.TotalMilliseconds:0} 毫秒。", "确定");
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("触发器测试失败", ex.Message, "确定");
        }
    }
}
