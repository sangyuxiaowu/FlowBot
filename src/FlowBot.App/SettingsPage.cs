namespace FlowBot.App;

public partial class SettingsPage : ContentPage
{
    private bool _isApplyingState;
    private bool _isApplyingLogSettings;
    private bool _isApplyingFloatingButtonSettings;

    public SettingsPage()
    {
        InitializeComponent();
        SecondaryPageNavigation.Apply(this);
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        if (FloatingButtonSettings.IsEnabled)
        {
            FlowBotFloatingMenu.EnsureVisible();
        }

        ApplyServerState();
        ApplyFloatingButtonState();
        ApplyExecutionToastState();
        ApplyExecutionLogState();
    }

    private async void OnFloatingButtonToggled(object? sender, ToggledEventArgs e)
    {
        if (_isApplyingFloatingButtonSettings)
        {
            return;
        }

        var context = Android.App.Application.Context;
        if (e.Value && !FlowBotOverlay.HasPermission(context))
        {
            _isApplyingFloatingButtonSettings = true;
            _floatingButtonSwitch.IsToggled = false;
            _isApplyingFloatingButtonSettings = false;

            var grant = await DisplayAlertAsync("需要悬浮窗权限", "悬浮按钮需要系统悬浮窗权限。现在去开启？", "去开启", "取消");
            if (grant)
            {
                FlowBotOverlay.RequestPermission(context);
            }

            ApplyFloatingButtonState();
            return;
        }

        FloatingButtonSettings.IsEnabled = e.Value;
        if (e.Value)
        {
            FlowBotFloatingMenu.EnsureVisible();
        }
        else
        {
            FlowBotFloatingMenu.Hide();
        }

        ApplyFloatingButtonState();
    }

    private async void OnResetFloatingButtonPositionClicked(object? sender, EventArgs e)
    {
        FlowBotFloatingMenu.ResetPosition();
        await DisplayAlertAsync("已重置", "悬浮按钮已恢复默认位置。", "确定");
    }

    private async void OnServerSwitchToggled(object? sender, ToggledEventArgs e)
    {
        if (_isApplyingState)
        {
            return;
        }

        try
        {
            if (e.Value)
            {
                RemoteEditorServer.Instance.Start();
                FlowBotForegroundService.Start(Android.App.Application.Context, FlowBotForegroundService.ActionRemoteEditorRunning);
                ApplyServerState();
                await DisplayAlertAsync("远程编辑已开启", $"请在电脑浏览器打开：{RemoteEditorServer.Instance.PrimaryUrl} 访问编辑流程。", "确定");
            }
            else
            {
                RemoteEditorServer.Instance.Stop();
                FlowBotForegroundService.Start(Android.App.Application.Context, FlowBotForegroundService.ActionRefreshNotification);
                ApplyServerState();
            }
        }
        catch (Exception ex)
        {
            RemoteEditorServer.Instance.Stop();
            ApplyServerState();
            await DisplayAlertAsync("远程编辑启动失败", ex.Message, "确定");
        }
    }

    private async void OnCopyUrlClicked(object? sender, EventArgs e)
    {
        if (!RemoteEditorServer.Instance.IsRunning)
        {
            await DisplayAlertAsync("提示", "请先开启远程编辑。", "确定");
            return;
        }

        await Clipboard.Default.SetTextAsync(RemoteEditorServer.Instance.PrimaryUrl);
        await DisplayAlertAsync("已复制", RemoteEditorServer.Instance.PrimaryUrl, "确定");
    }

    private void OnRefreshClicked(object? sender, EventArgs e)
    {
        ApplyServerState();
    }

    private void OnSaveRecognitionSnapshotsToggled(object? sender, ToggledEventArgs e)
    {
        if (_isApplyingLogSettings)
        {
            return;
        }

        ExecutionLogSettings.SaveRecognitionSnapshots = e.Value;
        ApplyExecutionLogState();
    }

    private void OnDisableExecutionToastsToggled(object? sender, ToggledEventArgs e)
    {
        ExecutionToastSettings.DisableExecutionToasts = e.Value;
        ApplyExecutionToastState();
    }

    private void ApplyServerState()
    {
        _isApplyingState = true;
        _serverSwitch.IsToggled = RemoteEditorServer.Instance.IsRunning;
        _isApplyingState = false;

        if (!RemoteEditorServer.Instance.IsRunning)
        {
            _stateLabel.Text = "未开启";
            _hintLabel.Text = "点击右侧开关启动远程编辑";
            _urlLabel.Text = "服务开启后显示";
            return;
        }

        var urls = RemoteEditorServer.Instance.GetAccessUrls();
        _stateLabel.Text = "已开启";
        _hintLabel.Text = "电脑和手机需要连接同一个 Wi-Fi 或热点";
        _urlLabel.Text = string.Join(Environment.NewLine, urls);
    }

    private void ApplyFloatingButtonState()
    {
        var hasPermission = FlowBotOverlay.HasPermission(Android.App.Application.Context);
        _isApplyingFloatingButtonSettings = true;
        _floatingButtonSwitch.IsToggled = FloatingButtonSettings.IsEnabled;
        _isApplyingFloatingButtonSettings = false;

        if (FloatingButtonSettings.IsEnabled)
        {
            _floatingButtonStateLabel.Text = FlowBotFloatingMenu.IsVisible ? "已开启" : "开启中";
            if (!hasPermission)
            {
                _floatingButtonHintLabel.Text = "缺少悬浮窗权限，暂时无法显示";
                return;
            }

            _floatingButtonHintLabel.Text = string.IsNullOrWhiteSpace(FlowBotFloatingMenu.LastErrorMessage)
                ? "长按按钮可拖动位置，位置会自动保存"
                : FlowBotFloatingMenu.LastErrorMessage;
            return;
        }

        _floatingButtonStateLabel.Text = "未开启";
        _floatingButtonHintLabel.Text = hasPermission ? "开启后可快速执行前 5 个流程" : "需要授予悬浮窗权限后才能显示";
    }

    private void ApplyExecutionLogState()
    {
        _isApplyingLogSettings = true;
        _saveRecognitionSnapshotsSwitch.IsToggled = ExecutionLogSettings.SaveRecognitionSnapshots;
        _isApplyingLogSettings = false;

        if (ExecutionLogSettings.SaveRecognitionSnapshots)
        {
            _logStateLabel.Text = "已保存识别小图";
            _logHintLabel.Text = $"识别步骤会把区域截图附到日志，最多保留 {ExecutionLogStore.MaxEntries} 条";
            return;
        }

        _logStateLabel.Text = "未保存识别小图";
        _logHintLabel.Text = "默认只保存文字日志，不附带截图";
    }

    private void ApplyExecutionToastState()
    {
        _disableExecutionToastsSwitch.IsToggled = ExecutionToastSettings.DisableExecutionToasts;
        _executionToastStateLabel.Text = ExecutionToastSettings.DisableExecutionToasts ? "已禁用" : "已启用";
        _executionToastHintLabel.Text = ExecutionToastSettings.DisableExecutionToasts
            ? "流程执行时不显示开始失败、完成或异常提示"
            : "流程执行结果会通过 Toast 提示";
    }
}