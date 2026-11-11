using Android.App;
using Android.Content;
using Android.Provider;
using FlowBot.Core;
using Microsoft.Maui.Controls;

namespace FlowBot.App;

public partial class MainPage : ContentPage
{
    private readonly List<AutomationPlan> _plans = [];
    private AutomationPlan? _currentPlan;
    private string? _defaultPlanId;
    private string? _draggedPlanId;
    private bool _isHandlingPendingImport;

    private CollectionView FlowCollectionViewControl => this.FindByName<CollectionView>("FlowCollectionView")!;

    private Border AccessibilityBannerView => this.FindByName<Border>("AccessibilityBanner")!;

    private Border OverlayBannerView => this.FindByName<Border>("OverlayBanner")!;

    private Border HomeMenuPanelView => this.FindByName<Border>("HomeMenuPanel")!;

    private BoxView HomeMenuDismissLayerView => this.FindByName<BoxView>("HomeMenuDismissLayer")!;

    public MainPage()
    {
        InitializeComponent();
        PendingFlowImportStore.PendingChanged += OnPendingFlowImportChanged;
        LoadPlans();
    }

    private void OnPendingFlowImportChanged()
    {
        MainThread.BeginInvokeOnMainThread(async () => await TryConsumePendingImportAsync());
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        LoadPlans();
        RefreshPermissionStatus();
        TryRefreshNotification();
        await TryConsumePendingImportAsync();
    }

    private void RefreshPermissionStatus()
    {
        var context = Android.App.Application.Context;
        var accessibilityOn = FlowBotAccessibilityService.Current is not null;
        AccessibilityBannerView.IsVisible = !accessibilityOn;

        var overlayOn = FlowBotOverlay.HasPermission(context);
        OverlayBannerView.IsVisible = !overlayOn;
    }

    private void LoadPlans()
    {
        var state = PlanStore.Load();
        _plans.Clear();
        _plans.AddRange(state.Plans);
        _defaultPlanId = ResolveDefaultPlanId(state.CurrentPlanId);
        _currentPlan = _plans.FirstOrDefault(p => string.Equals(p.Id, _defaultPlanId, StringComparison.Ordinal)) ?? _plans.FirstOrDefault();

        if (_currentPlan is null)
        {
            _currentPlan = AutomationPlanTemplates.CreateDefault();
            _currentPlan.Id = PlanIdentityService.CreateUniquePlanId(_plans);
            _plans.Add(_currentPlan);
            _defaultPlanId = _currentPlan.Id;
        }

        ApplyCurrentStateToUi();
    }

    private void SavePlans()
    {
        PlanStore.Save(_plans, ResolveDefaultPlanId(_defaultPlanId));
        RefreshNotification();
    }

    private string? ResolveDefaultPlanId(string? preferredId)
    {
        if (_plans.Count == 0)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(preferredId)
            && _plans.Any(plan => string.Equals(plan.Id, preferredId, StringComparison.Ordinal)))
        {
            return preferredId;
        }

        return _plans[0].Id;
    }

    private static void RefreshNotification()
    {
        TryRefreshNotification();
    }

    private static void TryRefreshNotification()
    {
        try
        {
            FlowBotForegroundService.Start(Android.App.Application.Context, FlowBotForegroundService.ActionRefreshNotification);
        }
        catch
        {
        }
    }

    private void ApplyCurrentStateToUi()
    {
        FlowCollectionViewControl.ItemsSource = _plans
            .Select(plan => new FlowListItem(
                plan.Id,
                plan.Name,
                BuildPlanSubtitle(plan),
                string.Equals(plan.Id, _defaultPlanId, StringComparison.Ordinal),
                plan.IsEnabled))
            .ToList();
    }

    private string BuildPlanSubtitle(AutomationPlan plan)
    {
        var defaultText = string.Equals(plan.Id, _defaultPlanId, StringComparison.Ordinal) ? " · 当前默认" : string.Empty;
        var enabledText = plan.IsEnabled ? string.Empty : " · 已禁用";
        var stepText = $"{plan.Steps.Count} 个步骤{defaultText}{enabledText}";
        return string.IsNullOrWhiteSpace(plan.Description) ? stepText : $"{CreateSingleLineDescription(plan.Description)} · {stepText}";
    }

    private void OnFlowEnabledToggled(object sender, ToggledEventArgs e)
    {
        if (sender is not Switch { BindingContext: FlowListItem item })
        {
            return;
        }

        var plan = FindPlan(item.Id);
        if (plan is null || plan.IsEnabled == e.Value)
        {
            return;
        }

        plan.IsEnabled = e.Value;
        SavePlans();
        FlowBotFloatingMenu.Refresh();
        ApplyCurrentStateToUi();
    }

    private static string CreateSingleLineDescription(string description)
    {
        return string.Join(' ', description.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private void OnOpenAccessibilitySettingsClicked(object sender, EventArgs e)
    {
        var intent = new Intent(Settings.ActionAccessibilitySettings);
        intent.AddFlags(ActivityFlags.NewTask);
        Android.App.Application.Context.StartActivity(intent);
    }

    private void OnRequestOverlayClicked(object sender, EventArgs e)
    {
        FlowBotOverlay.RequestPermission(Android.App.Application.Context);
    }

    private void OnHomeMenuClicked(object sender, EventArgs e) => ToggleHomeMenu();

    private void OnHomeMenuDismissTapped(object sender, TappedEventArgs e) => HideHomeMenu();

    private async void OnAddFlowMenuTapped(object sender, TappedEventArgs e)
    {
        HideHomeMenu();
        await AddFlowAsync();
    }

    private async void OnImportFlowMenuTapped(object sender, TappedEventArgs e)
    {
        HideHomeMenu();
        await ImportFlowFromPickerAsync();
    }

    private async void OnLogsMenuTapped(object sender, TappedEventArgs e)
    {
        HideHomeMenu();
        await Shell.Current.GoToAsync("ExecutionLogsPage");
    }

    private async void OnSettingsMenuTapped(object sender, TappedEventArgs e)
    {
        HideHomeMenu();
        await Shell.Current.GoToAsync(nameof(SettingsPage));
    }

    private async void OnAboutMenuTapped(object sender, TappedEventArgs e)
    {
        HideHomeMenu();
        await Shell.Current.GoToAsync(nameof(AboutPage));
    }

    private void ToggleHomeMenu()
    {
        var isVisible = !HomeMenuPanelView.IsVisible;
        HomeMenuDismissLayerView.IsVisible = isVisible;
        HomeMenuPanelView.IsVisible = isVisible;
    }

    private void HideHomeMenu()
    {
        HomeMenuDismissLayerView.IsVisible = false;
        HomeMenuPanelView.IsVisible = false;
    }

    private async Task AddFlowAsync()
    {
        var flowName = await DisplayPromptAsync("新增流程", "请输入流程名称：", "创建", "取消", placeholder: "例如：日常签到");
        flowName = flowName?.Trim();

        if (string.IsNullOrWhiteSpace(flowName))
        {
            return;
        }

        if (_plans.Any(plan => string.Equals(plan.Name, flowName, StringComparison.OrdinalIgnoreCase)))
        {
            await DisplayAlertAsync("提示", "流程名称已存在。", "确定");
            return;
        }

        var newPlan = new AutomationPlan { Id = PlanIdentityService.CreateUniquePlanId(_plans), Name = flowName, Mode = "easy" };
        _plans.Add(newPlan);
        _currentPlan = newPlan;
        SavePlans();
        ApplyCurrentStateToUi();
        await Shell.Current.GoToAsync($"FlowEditorPage?planId={System.Uri.EscapeDataString(newPlan.Id)}");
    }

    private async Task ImportFlowFromPickerAsync()
    {
        try
        {
            var fileType = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>>
            {
                [DevicePlatform.Android] = [FlowPlanFileService.MimeType, "application/octet-stream", "*/*"]
            });
            var file = await FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = "选择 FlowBot 流程文件",
                FileTypes = fileType
            });
            if (file is null)
            {
                return;
            }

            var content = await FlowPlanFileService.ReadAllTextAsync(file);
            await ImportFlowAsync(content);
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("导入失败", ex.Message, "确定");
        }
    }

    private async Task TryConsumePendingImportAsync()
    {
        if (_isHandlingPendingImport)
        {
            return;
        }

        var content = PendingFlowImportStore.Consume();
        if (string.IsNullOrWhiteSpace(content))
        {
            return;
        }

        try
        {
            _isHandlingPendingImport = true;
            await ImportFlowAsync(content);
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("导入失败", ex.Message, "确定");
        }
        finally
        {
            _isHandlingPendingImport = false;
        }
    }

    private async Task ImportFlowAsync(string content)
    {
        var plan = FlowPlanFileService.DeserializePlan(content);
        plan.Name = FlowPlanFileService.CreateUniquePlanName(_plans, plan.Name);
        FlowPlanFileService.AssignImportedPlanId(plan, _plans);
        _plans.Add(plan);
        _currentPlan = plan;
        SavePlans();
        ApplyCurrentStateToUi();
        await Shell.Current.GoToAsync($"FlowEditorPage?planId={System.Uri.EscapeDataString(plan.Id)}");
    }

    private async void OnFlowCardTapped(object sender, TappedEventArgs e)
    {
        if (e.Parameter is not string planId)
        {
            return;
        }

        await Shell.Current.GoToAsync($"FlowEditorPage?planId={System.Uri.EscapeDataString(planId)}");
    }

    private void OnFlowDragStarting(object sender, DragStartingEventArgs e)
    {
        if (sender is not Element { BindingContext: FlowListItem item })
        {
            return;
        }

        _draggedPlanId = item.Id;
        e.Data.Properties[nameof(FlowListItem.Id)] = item.Id;
    }

    private static void OnFlowDragOver(object sender, DragEventArgs e)
    {
        e.AcceptedOperation = DataPackageOperation.Copy;
    }

    private void OnFlowDrop(object sender, DropEventArgs e)
    {
        var draggedPlanId = _draggedPlanId;
        object? value = null;
        if (string.IsNullOrWhiteSpace(draggedPlanId)
            && !e.Data.Properties.TryGetValue(nameof(FlowListItem.Id), out value))
        {
            return;
        }

        draggedPlanId ??= value as string;
        if (string.IsNullOrWhiteSpace(draggedPlanId)
            || sender is not Element { BindingContext: FlowListItem targetItem })
        {
            return;
        }

        MovePlan(draggedPlanId, targetItem.Id);
    }

    private void OnFlowDropCompleted(object sender, DropCompletedEventArgs e)
    {
        _draggedPlanId = null;
    }

    private void MovePlan(string draggedPlanId, string targetPlanId)
    {
        if (string.Equals(draggedPlanId, targetPlanId, StringComparison.Ordinal))
        {
            return;
        }

        var sourceIndex = _plans.FindIndex(plan => string.Equals(plan.Id, draggedPlanId, StringComparison.Ordinal));
        var targetIndex = _plans.FindIndex(plan => string.Equals(plan.Id, targetPlanId, StringComparison.Ordinal));
        if (sourceIndex < 0 || targetIndex < 0)
        {
            return;
        }

        var plan = _plans[sourceIndex];
        _plans.RemoveAt(sourceIndex);
        if (sourceIndex < targetIndex)
        {
            targetIndex--;
        }

        _plans.Insert(targetIndex, plan);
        SavePlans();
        ApplyCurrentStateToUi();
    }

    private async void OnRunFlowClicked(object sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: string planId })
        {
            return;
        }

        var selectedPlan = FindPlan(planId);
        if (selectedPlan is null)
        {
            await DisplayAlertAsync("提示", "当前没有可执行流程。", "确定");
            return;
        }

        var startResult = FlowExecutionCoordinator.Instance.Start(selectedPlan);
        if (!startResult.Started)
        {
            await DisplayAlertAsync("提示", startResult.Message, "确定");
            return;
        }

        try
        {
            var result = startResult.Completion is null
                ? null
                : await startResult.Completion;

            if (result is { Succeeded: false })
            {
                await DisplayAlertAsync("执行失败", string.Join(System.Environment.NewLine, result.Messages), "确定");
            }
        }
        catch (Exception ex)
        {
            var errorMessage = $"编排执行失败：{ex.Message}";
            ExecutionLogStore.Append(selectedPlan.Name, false, [errorMessage]);
            await DisplayAlertAsync("执行失败", errorMessage, "确定");
        }
    }

    private AutomationPlan? FindPlan(string planId)
    {
        return _plans.FirstOrDefault(plan => string.Equals(plan.Id, planId, StringComparison.Ordinal));
    }

    private sealed record FlowListItem(string Id, string Name, string Subtitle, bool IsCurrent, bool IsEnabled);
}
