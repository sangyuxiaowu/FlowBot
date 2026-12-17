using System.Diagnostics;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using FlowBot.Core;

namespace FlowBot.App;

[QueryProperty(nameof(PlanId), "planId")]
public partial class FlowEditorPage : ContentPage
{
    private const string MatchedBranchName = "命中时";
    private const string NotMatchedBranchName = "未命中时";
    private const int MaxEditableDepth = 3;
    private static readonly IReadOnlyList<string> OcrOnlyRecognitionModeDisplayNames =
        [AutomationDisplayNames.ToDisplayName(TextRecognitionMode.PpOcrV6Small)];

    private readonly AutomationPlanRunner _runner = new();
    private readonly IAutomationRuntime _runtime = new AndroidAutomationRuntime();
    private readonly List<AutomationPlan> _plans = [];

    private AutomationPlan? _currentPlan;
    private string? _defaultPlanId;
    private int _selectedStepIndex = -1;
    private int _selectedBranchOwnerIndex = -1;
    private int _selectedBranchStepIndex = -1;
    private int _selectedOcrBranchCaseIndex = -1;
    private int _selectedLoopOwnerIndex = -1;
    private int _selectedLoopStepIndex = -1;
    private BranchTarget _activeBranchTarget = BranchTarget.Matched;
    private string? _planId;
    private bool _isApplyingCurrentPlan;
    private bool _isAdvancedMode;
    private CancellationTokenSource? _descriptionSaveSource;

    public FlowEditorPage()
    {
        InitializeComponent();
        SecondaryPageNavigation.Apply(this);
        InitializeEditors();
    }

    public string? PlanId
    {
        get => _planId;
        set
        {
            _planId = System.Uri.UnescapeDataString(value ?? string.Empty);
            LoadPlans();
        }
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        LoadPlans();
    }

    protected override void OnDisappearing()
    {
        if (_descriptionSaveSource is not null)
        {
            _descriptionSaveSource.Cancel();
            _descriptionSaveSource = null;
            SavePlans();
        }

        base.OnDisappearing();
    }

    private void InitializeEditors()
    {
        _stepKindPicker.ItemsSource = AutomationDisplayNames.StepKindDisplayNames.ToList();
        RefreshRecognitionModePicker(AutomationStepKind.TextCondition, TextRecognitionMode.AccessibilityText);
        _matchModePicker.ItemsSource = AutomationDisplayNames.MatchModeDisplayNames.ToList();
        _ocrCaseMatchModePicker.ItemsSource = AutomationDisplayNames.MatchModeDisplayNames.ToList();
        _toneKindPicker.ItemsSource = AutomationDisplayNames.ToneKindDisplayNames.ToList();
        _vibrationPatternPicker.ItemsSource = AutomationDisplayNames.VibrationPatternDisplayNames.ToList();
        _systemKeyKindPicker.ItemsSource = AutomationDisplayNames.SystemKeyKindDisplayNames.ToList();
        _stepKindPicker.SelectedIndex = 0;
        _textRecognitionModePicker.SelectedIndex = 0;
        _matchModePicker.SelectedIndex = 0;
        _toneKindPicker.SelectedIndex = 0;
        _vibrationPatternPicker.SelectedIndex = 0;
        _systemKeyKindPicker.SelectedIndex = 0;
        InitializeTriggerEditor();
        UpdateStepFieldVisibility();
        RefreshBranchList();
        RefreshLoopList();
    }

    private void LoadPlans()
    {
        var state = PlanStore.Load();
        _plans.Clear();
        _plans.AddRange(state.Plans);
        _defaultPlanId = ResolveDefaultPlanId(state.CurrentPlanId);
        _currentPlan = !string.IsNullOrWhiteSpace(_planId)
            ? _plans.FirstOrDefault(plan => string.Equals(plan.Id, _planId, StringComparison.Ordinal))
            : _plans.FirstOrDefault(plan => string.Equals(plan.Id, _defaultPlanId, StringComparison.Ordinal));

        _currentPlan ??= _plans.FirstOrDefault();
        ApplyCurrentPlanToUi();
    }

    private void SavePlans(string? currentPlanId = null)
    {
        if (_currentPlan is { Trigger.Enabled: true } && !_isAdvancedMode)
        {
            var editablePlan = FlowDslSerializer.Clone(_currentPlan);
            editablePlan.SourceText = string.Empty;
            _currentPlan.SourceText = FlowDslSerializer.Serialize(editablePlan, "easy");
        }

        _defaultPlanId = ResolveDefaultPlanId(currentPlanId ?? _defaultPlanId ?? PlanStore.Load().CurrentPlanId);
        PlanStore.Save(_plans, _defaultPlanId);
        FlowBotForegroundService.Start(Android.App.Application.Context, FlowBotForegroundService.ActionRefreshNotification);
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

    private void ApplyCurrentPlanToUi()
    {
        if (_currentPlan is null)
        {
            _isApplyingCurrentPlan = true;
            _flowNameLabel.Text = "未找到流程";
            _flowMetaLabel.Text = "返回首页后重新选择流程。";
            _flowDescriptionEditor.Text = string.Empty;
            _screenshotImageLabel.Text = "未设置测试截图";
            _advancedSourceEditor.Text = string.Empty;
            ApplyTriggerToUi(null);
            _isApplyingCurrentPlan = false;
            _stepCollectionView.ItemsSource = null;
            _selectedBranchOwnerIndex = -1;
            _selectedLoopOwnerIndex = -1;
            RefreshBranchList();
            RefreshLoopList();
            RefreshEditorModeUi();
            return;
        }

        EnsurePlanSourceText(_currentPlan);
        _isAdvancedMode = string.Equals(_currentPlan.Mode, "advanced", StringComparison.OrdinalIgnoreCase);
        Title = _currentPlan.Name;
        _isApplyingCurrentPlan = true;
        _flowNameLabel.Text = _currentPlan.Name;
        _flowMetaLabel.Text = $"共 {_currentPlan.Steps.Count} 个步骤，编辑后会自动保存。";
        _flowDescriptionEditor.Text = _currentPlan.Description;
        _advancedSourceEditor.Text = _currentPlan.SourceText;
        ApplyTriggerToUi(_currentPlan.Trigger);
        UpdateScreenshotImageLabel();
        _isApplyingCurrentPlan = false;
        RefreshStepList();
        ClearStepEditor();
        _selectedBranchOwnerIndex = -1;
        _selectedLoopOwnerIndex = -1;
        RefreshBranchList();
        RefreshLoopList();
        RefreshEditorModeUi();
        _statusLabel.Text = "可直接编辑步骤，也可单独高亮区域、点击位置和滑动路径。";
    }

    private void RefreshEditorModeUi()
    {
        _easyScrollView.IsVisible = !_isAdvancedMode;
        _advancedEditorPanel.IsVisible = _isAdvancedMode;
        _toggleEditorModeMenuLabel.Text = _isAdvancedMode ? "切回普通模式" : "切换高级模式";
    }

    private static void EnsurePlanSourceText(AutomationPlan plan)
    {
        if (string.IsNullOrWhiteSpace(plan.SourceText))
        {
            plan.SourceText = FlowDslSerializer.Serialize(plan, string.IsNullOrWhiteSpace(plan.Mode) ? "easy" : plan.Mode);
        }

        if (string.IsNullOrWhiteSpace(plan.Mode))
        {
            plan.Mode = "easy";
        }
    }

    private async Task PreviewRegionAsync()
    {
        if (!TryReadRequiredInt(_leftEntry, "左 Left", out var left)
            || !TryReadRequiredInt(_topEntry, "上 Top", out var top)
            || !TryReadRequiredInt(_widthEntry, "宽 Width", out var width)
            || !TryReadRequiredInt(_heightEntry, "高 Height", out var height))
        {
            return;
        }

        if (!await EnsureOverlayPermissionAsync())
        {
            return;
        }

        FlowBotOverlay.FlashRegion(new ScreenRegion
        {
            Left = left,
            Top = top,
            Width = width,
            Height = height
        });
        ShowToast("已高亮识别区域");
        _statusLabel.Text = "已高亮识别区域。";
    }

    private async Task PreviewSwipeAsync()
    {
        if (!TryReadRequiredInt(_startXEntry, "起点 X", out var startX)
            || !TryReadRequiredInt(_startYEntry, "起点 Y", out var startY)
            || !TryReadRequiredInt(_endXEntry, "终点 X", out var endX)
            || !TryReadRequiredInt(_endYEntry, "终点 Y", out var endY))
        {
            return;
        }

        if (!await EnsureOverlayPermissionAsync())
        {
            return;
        }

        FlowBotOverlay.FlashSwipe(startX, startY, endX, endY);
        ShowToast("已高亮滑动起点和终点");
        _statusLabel.Text = "已高亮滑动起点和终点。";
    }

    private async Task PreviewTapAsync()
    {
        if (!TryReadRequiredInt(_tapXEntry, "点击 X", out var x)
            || !TryReadRequiredInt(_tapYEntry, "点击 Y", out var y))
        {
            return;
        }

        if (!await EnsureOverlayPermissionAsync())
        {
            return;
        }

        FlowBotOverlay.FlashDot(x, y);
        ShowToast("已高亮点击位置");
        _statusLabel.Text = "已高亮点击位置。";
    }

    private bool TryReadRequiredInt(Entry entry, string fieldName, out int value)
    {
        if (int.TryParse(entry.Text, out value))
        {
            return true;
        }

        ShowToast($"请先填写{fieldName}");
        _statusLabel.Text = $"请先填写{fieldName}。";
        entry.Focus();
        return false;
    }

    private static void ShowToast(string message)
    {
        Android.Widget.Toast.MakeText(Android.App.Application.Context, message, Android.Widget.ToastLength.Short)?.Show();
    }

    private async void OnPreviewRegionClicked(object? sender, EventArgs e) => await PreviewRegionAsync();

    private async void OnPreviewSwipeClicked(object? sender, EventArgs e) => await PreviewSwipeAsync();

    private async void OnPreviewTapClicked(object? sender, EventArgs e) => await PreviewTapAsync();

    private async void OnSelectScreenshotClicked(object? sender, EventArgs e) => await SelectScreenshotAsync();

    private void OnRemoveScreenshotClicked(object? sender, EventArgs e) => RemoveScreenshot();

    private void OnFlowMenuClicked(object? sender, EventArgs e) => ToggleFlowMenu();

    private void OnFlowMenuDismissTapped(object? sender, TappedEventArgs e) => HideFlowMenu();

    private async void OnRenameFlowMenuTapped(object? sender, TappedEventArgs e)
    {
        HideFlowMenu();
        await RenameFlowAsync();
    }

    private void OnDuplicateFlowMenuTapped(object? sender, TappedEventArgs e)
    {
        HideFlowMenu();
        DuplicateCurrentFlow();
    }

    private void OnSetDefaultFlowMenuTapped(object? sender, TappedEventArgs e)
    {
        HideFlowMenu();
        SetCurrentFlowAsDefault();
    }

    private async void OnExportFlowMenuTapped(object? sender, TappedEventArgs e)
    {
        HideFlowMenu();
        await ExportCurrentFlowAsync();
    }

    private async void OnDeleteFlowMenuTapped(object? sender, TappedEventArgs e)
    {
        HideFlowMenu();
        await DeleteCurrentFlowAsync();
    }

    private async void OnToggleEditorModeMenuTapped(object? sender, TappedEventArgs e)
    {
        HideFlowMenu();
        await ToggleEditorModeAsync();
    }

    private async void OnSaveAdvancedDslClicked(object? sender, EventArgs e) => await SaveAdvancedDslAsync();

    private async void OnFormatAdvancedDslClicked(object? sender, EventArgs e) => await FormatAdvancedDslAsync();

    private void OnReloadAdvancedDslClicked(object? sender, EventArgs e)
    {
        if (_currentPlan is null)
        {
            return;
        }

        _advancedSourceEditor.Text = _currentPlan.SourceText;
        _statusLabel.Text = "已重新载入当前保存的 DSL 源码。";
    }

    private async void OnAddStepClicked(object? sender, EventArgs e) => await AddStepAsync();

    private async void OnUpdateStepClicked(object? sender, EventArgs e) => await UpdateStepAsync();

    private async void OnMoveStepUpClicked(object? sender, EventArgs e) => await MoveStepUpAsync();

    private async void OnMoveStepDownClicked(object? sender, EventArgs e) => await MoveStepDownAsync();

    private async void OnDeleteStepClicked(object? sender, EventArgs e) => await DeleteStepAsync();

    private async void OnTestStepClicked(object? sender, EventArgs e) => await TestStepAsync();

    private async void OnFlowDescriptionChanged(object? sender, TextChangedEventArgs e)
    {
        if (_isApplyingCurrentPlan || _currentPlan is null || _isAdvancedMode)
        {
            return;
        }

        _currentPlan.Description = e.NewTextValue ?? string.Empty;
        _descriptionSaveSource?.Cancel();
        using var source = new CancellationTokenSource();
        _descriptionSaveSource = source;
        try
        {
            await Task.Delay(400, source.Token);
            SavePlans();
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            _statusLabel.Text = $"保存流程描述失败：{ex.Message}";
        }
        finally
        {
            if (ReferenceEquals(_descriptionSaveSource, source)) _descriptionSaveSource = null;
        }
    }

    private async Task ToggleEditorModeAsync()
    {
        if (_currentPlan is null)
        {
            return;
        }

        if (!_isAdvancedMode)
        {
            EnsurePlanSourceText(_currentPlan);
            _currentPlan.Mode = "advanced";
            _isAdvancedMode = true;
            _advancedSourceEditor.Text = _currentPlan.SourceText;
            SavePlans(_defaultPlanId);
            RefreshEditorModeUi();
            _statusLabel.Text = "已切换到高级模式，可直接编辑 DSL。";
            return;
        }

        var confirm = await DisplayAlertAsync("切回普通模式", "切回普通模式会按当前 DSL 重新编译并规范化源码。继续？", "切回", "取消");
        if (!confirm)
        {
            return;
        }

        var source = _advancedSourceEditor.Text ?? string.Empty;
        var compiled = CompileSourceIntoCurrentPlan(source, "easy");
        _currentPlan = compiled;
        ReplaceCurrentPlan(compiled);
        _isAdvancedMode = false;
        SavePlans(_defaultPlanId);
        ApplyCurrentPlanToUi();
        _statusLabel.Text = "已切回普通模式。";
    }

    private async Task SaveAdvancedDslAsync()
    {
        if (_currentPlan is null)
        {
            return;
        }

        try
        {
            var compiled = CompileSourceIntoCurrentPlan(_advancedSourceEditor.Text ?? string.Empty, "advanced");
            _currentPlan = compiled;
            ReplaceCurrentPlan(compiled);
            SavePlans(_defaultPlanId);
            _advancedSourceEditor.Text = compiled.SourceText;
            _statusLabel.Text = "高级 DSL 已保存并完成编译。";
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("DSL 编译失败", ex.Message, "确定");
        }
    }

    private async Task FormatAdvancedDslAsync()
    {
        if (_currentPlan is null)
        {
            return;
        }

        try
        {
            _advancedSourceEditor.Text = FlowDslSerializer.Format(_advancedSourceEditor.Text ?? string.Empty);
            _statusLabel.Text = "DSL 已格式化。";
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("DSL 格式化失败", ex.Message, "确定");
        }
    }

    private AutomationPlan CompileSourceIntoCurrentPlan(string source, string targetMode)
    {
        if (_currentPlan is null)
        {
            throw new InvalidOperationException("当前没有可编辑流程。");
        }

        var parsed = FlowDslSerializer.Parse(source);
        if (targetMode == "easy" && !parsed.EasySubset.IsSupported)
        {
            throw new InvalidOperationException(BuildEasySubsetError(parsed.EasySubset));
        }

        var compiled = parsed.Plan;
        compiled.Id = _currentPlan.Id;
        compiled.ScreenshotImagePath = _currentPlan.ScreenshotImagePath;
        compiled.Mode = targetMode;
        compiled.SourceText = targetMode == "advanced"
            ? source
            : string.Empty;
        if (targetMode == "easy")
        {
            compiled.SourceText = FlowDslSerializer.Serialize(compiled, "easy");
        }

        return compiled;
    }

    private static string BuildEasySubsetError(FlowDslEasySubsetAnalysis analysis)
    {
        if (analysis.Reasons.Count == 0)
        {
            return "当前 DSL 不能切回普通模式。";
        }

        return "当前 DSL 不属于 Easy 可回编子集：\n- " + string.Join("\n- ", analysis.Reasons);
    }

    private void ReplaceCurrentPlan(AutomationPlan plan)
    {
        var index = _plans.FindIndex(item => string.Equals(item.Id, plan.Id, StringComparison.Ordinal));
        if (index >= 0)
        {
            _plans[index] = plan;
        }
    }

    private async Task SelectScreenshotAsync()
    {
        if (_currentPlan is null)
        {
            return;
        }

        try
        {
            var file = await FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = "选择流程测试截图",
                FileTypes = FilePickerFileType.Images
            });

            if (file is null)
            {
                return;
            }

            var targetPath = Path.Combine(FileSystem.AppDataDirectory, $"flow-screenshot-{Guid.NewGuid():N}{Path.GetExtension(file.FileName)}");
            await using (var input = await file.OpenReadAsync())
            await using (var output = File.Create(targetPath))
            {
                await input.CopyToAsync(output);
            }

            DeleteScreenshotFile(_currentPlan.ScreenshotImagePath);
            _currentPlan.ScreenshotImagePath = targetPath;
            SavePlans();
            UpdateScreenshotImageLabel();
            _statusLabel.Text = "已设置流程测试截图。测试文字、点击或滑动步骤时会优先打开截图预览。";
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("选择截图失败", ex.Message, "确定");
        }
    }

    private void RemoveScreenshot()
    {
        if (_currentPlan is null)
        {
            return;
        }

        DeleteScreenshotFile(_currentPlan.ScreenshotImagePath);
        _currentPlan.ScreenshotImagePath = string.Empty;
        SavePlans();
        UpdateScreenshotImageLabel();
        _statusLabel.Text = "已移除流程测试截图。";
    }

    private void UpdateScreenshotImageLabel()
    {
        if (_currentPlan is null || string.IsNullOrWhiteSpace(_currentPlan.ScreenshotImagePath))
        {
            _screenshotImageLabel.Text = "未设置测试截图";
            return;
        }

        _screenshotImageLabel.Text = File.Exists(_currentPlan.ScreenshotImagePath)
            ? Path.GetFileName(_currentPlan.ScreenshotImagePath)
            : "测试截图文件不存在，请重新选择";
    }

    private static void DeleteScreenshotFile(string? imagePath)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(imagePath) && File.Exists(imagePath))
            {
                File.Delete(imagePath);
            }
        }
        catch
        {
        }
    }

    private void OnBranchPickerChanged(object? sender, EventArgs e)
    {
        var owner = GetSelectedBranchOwner();
        if (owner?.Kind == AutomationStepKind.OcrBranchSwitch)
        {
            if (_branchPicker.SelectedIndex <= 0)
            {
                _activeBranchTarget = BranchTarget.OcrDefault;
                _selectedOcrBranchCaseIndex = -1;
            }
            else
            {
                _activeBranchTarget = BranchTarget.OcrCase;
                _selectedOcrBranchCaseIndex = _branchPicker.SelectedIndex - 1;
            }
        }
        else
        {
            _activeBranchTarget = _branchPicker.SelectedIndex == 1 ? BranchTarget.NotMatched : BranchTarget.Matched;
            _selectedOcrBranchCaseIndex = -1;
        }

        _selectedBranchStepIndex = -1;
        RefreshBranchList();
    }

    private void OnBranchStepItemTapped(object? sender, TappedEventArgs e)
    {
        if ((sender as BindableObject)?.BindingContext is not StepDisplayItem item)
        {
            _selectedBranchStepIndex = -1;
            return;
        }

        _selectedBranchStepIndex = item.Index;
        RefreshBranchList(_selectedBranchStepIndex);
        FillStepEditor(item.Step);
        _statusLabel.Text = $"正在编辑「{GetActiveBranchDisplayName()}」分支第 {item.Index + 1} 个步骤。";
    }

    private async void OnAddBranchStepClicked(object? sender, EventArgs e) => await AddBranchStepAsync();

    private void OnAddHitTapBranchStepClicked(object? sender, EventArgs e) => AddHitTapBranchStep();

    private async void OnUpdateBranchStepClicked(object? sender, EventArgs e) => await UpdateBranchStepAsync();

    private async void OnMoveBranchStepUpClicked(object? sender, EventArgs e) => await MoveBranchStepUpAsync();

    private async void OnMoveBranchStepDownClicked(object? sender, EventArgs e) => await MoveBranchStepDownAsync();

    private async void OnDeleteBranchStepClicked(object? sender, EventArgs e) => await DeleteBranchStepAsync();

    private void OnUseLastOcrMatchPointToggled(object? sender, ToggledEventArgs e)
    {
        RefreshTapEditorState();
    }

    private void OnAddOcrBranchCaseClicked(object? sender, EventArgs e)
    {
        var owner = GetSelectedBranchOwner();
        if (owner?.Kind != AutomationStepKind.OcrBranchSwitch)
        {
            return;
        }

        owner.OcrBranches.Add(new OcrBranchCase
        {
            Name = $"分支 {owner.OcrBranches.Count + 1}",
            MatchMode = TextMatchMode.Contains,
            Region = new ScreenRegion()
        });
        _activeBranchTarget = BranchTarget.OcrCase;
        _selectedOcrBranchCaseIndex = owner.OcrBranches.Count - 1;
        SavePlans();
        RefreshStepList(_selectedBranchOwnerIndex);
        RefreshBranchList();
        _statusLabel.Text = "已新增 OCR 分支。";
    }

    private void OnDeleteOcrBranchCaseClicked(object? sender, EventArgs e)
    {
        var owner = GetSelectedBranchOwner();
        if (owner?.Kind != AutomationStepKind.OcrBranchSwitch
            || _activeBranchTarget != BranchTarget.OcrCase
            || _selectedOcrBranchCaseIndex < 0
            || _selectedOcrBranchCaseIndex >= owner.OcrBranches.Count)
        {
            return;
        }

        owner.OcrBranches.RemoveAt(_selectedOcrBranchCaseIndex);
        _selectedOcrBranchCaseIndex = owner.OcrBranches.Count > 0 ? Math.Min(_selectedOcrBranchCaseIndex, owner.OcrBranches.Count - 1) : -1;
        _activeBranchTarget = _selectedOcrBranchCaseIndex >= 0 ? BranchTarget.OcrCase : BranchTarget.OcrDefault;
        SavePlans();
        RefreshStepList(_selectedBranchOwnerIndex);
        RefreshBranchList();
        _statusLabel.Text = "已删除当前 OCR 分支。";
    }

    private void OnOcrBranchCaseDefinitionChanged(object? sender, EventArgs e)
    {
        var branchCase = GetSelectedOcrBranchCase();
        if (branchCase is null)
        {
            return;
        }

        branchCase.Name = _ocrCaseNameEntry.Text?.Trim() ?? string.Empty;
        branchCase.MatchMode = AutomationDisplayNames.ToMatchMode(_ocrCaseMatchModePicker.SelectedItem as string);
        branchCase.ExpectedText = _ocrCaseExpectedTextEntry.Text?.Trim() ?? string.Empty;
        branchCase.Region.Left = ParseOrDefault(_ocrCaseLeftEntry.Text);
        branchCase.Region.Top = ParseOrDefault(_ocrCaseTopEntry.Text);
        branchCase.Region.Width = ParseOrDefault(_ocrCaseWidthEntry.Text);
        branchCase.Region.Height = ParseOrDefault(_ocrCaseHeightEntry.Text);
        SavePlans();
        RefreshStepList(_selectedBranchOwnerIndex);
        RefreshBranchList(_selectedBranchStepIndex);
    }

    private void OnLoopStepItemTapped(object? sender, TappedEventArgs e)
    {
        if ((sender as BindableObject)?.BindingContext is not StepDisplayItem item)
        {
            _selectedLoopStepIndex = -1;
            return;
        }

        _selectedLoopStepIndex = item.Index;
        _selectedBranchStepIndex = -1;
        RefreshLoopList(_selectedLoopStepIndex);
        FillStepEditor(item.Step);
        _statusLabel.Text = $"正在编辑循环体第 {item.Index + 1} 个步骤。";
    }

    private async void OnAddLoopStepClicked(object? sender, EventArgs e) => await AddLoopStepAsync();

    private async void OnUpdateLoopStepClicked(object? sender, EventArgs e) => await UpdateLoopStepAsync();

    private async void OnMoveLoopStepUpClicked(object? sender, EventArgs e) => await MoveLoopStepUpAsync();

    private async void OnMoveLoopStepDownClicked(object? sender, EventArgs e) => await MoveLoopStepDownAsync();

    private async void OnDeleteLoopStepClicked(object? sender, EventArgs e) => await DeleteLoopStepAsync();

    private async Task<bool> EnsureOverlayPermissionAsync()
    {
        var context = Android.App.Application.Context;
        if (FlowBotOverlay.HasPermission(context))
        {
            return true;
        }

        var grant = await DisplayAlertAsync("需要悬浮窗权限", "为了在屏幕上显示坐标点与区域提示，需要授予悬浮窗权限。现在去开启？", "去开启", "取消");
        if (grant)
        {
            FlowBotOverlay.RequestPermission(context);
        }

        return false;
    }

    private async Task RenameFlowAsync()
    {
        if (_currentPlan is null)
        {
            return;
        }

        var newName = await DisplayPromptAsync("重命名流程", "请输入新的流程名称：", "保存", "取消", _currentPlan.Name);
        newName = newName?.Trim();
        if (string.IsNullOrWhiteSpace(newName) || string.Equals(newName, _currentPlan.Name, StringComparison.Ordinal))
        {
            return;
        }

        if (_plans.Any(plan => !ReferenceEquals(plan, _currentPlan) && string.Equals(plan.Name, newName, StringComparison.OrdinalIgnoreCase)))
        {
            await DisplayAlertAsync("提示", "流程名称已存在。", "确定");
            return;
        }

        _currentPlan.Name = newName;
        _planId = _currentPlan.Id;

        SavePlans(_defaultPlanId);
        ApplyCurrentPlanToUi();
        _statusLabel.Text = $"流程已重命名为：{newName}";
    }

    private void ToggleFlowMenu()
    {
        if (_currentPlan is null)
        {
            _flowMenuPanel.IsVisible = false;
            return;
        }

        var isVisible = !_flowMenuPanel.IsVisible;
        _flowMenuDismissLayer.IsVisible = isVisible;
        _flowMenuPanel.IsVisible = isVisible;
    }

    private void HideFlowMenu()
    {
        _flowMenuDismissLayer.IsVisible = false;
        _flowMenuPanel.IsVisible = false;
    }

    private void SetCurrentFlowAsDefault()
    {
        if (_currentPlan is null)
        {
            return;
        }

        SavePlans(_currentPlan.Id);
        _statusLabel.Text = "已设为默认流程。";
    }

    private async Task DeleteCurrentFlowAsync()
    {
        if (_currentPlan is null)
        {
            return;
        }

        if (_plans.Count <= 1)
        {
            await DisplayAlertAsync("提示", "至少保留一个流程。", "确定");
            return;
        }

        var confirmed = await DisplayAlertAsync("确认删除", $"确定删除流程“{_currentPlan.Name}”吗？", "删除", "取消");
        if (!confirmed)
        {
            return;
        }

        var deletedPlanId = _currentPlan.Id;
        var nextPlan = _plans.FirstOrDefault(plan => !ReferenceEquals(plan, _currentPlan));
        _plans.Remove(_currentPlan);
        SavePlans(string.Equals(_defaultPlanId, deletedPlanId, StringComparison.Ordinal) ? nextPlan?.Id : _defaultPlanId);
        await Shell.Current.GoToAsync("..");
    }

    private void DuplicateCurrentFlow()
    {
        if (_currentPlan is null)
        {
            return;
        }

        var copyName = CreateUniquePlanName($"{_currentPlan.Name} 副本");
        var copy = FlowDslSerializer.Clone(_currentPlan);
        copy.Id = PlanIdentityService.CreateUniquePlanId(_plans);
        copy.Name = copyName;
        copy.ScreenshotImagePath = string.Empty;
        _plans.Add(copy);
        _currentPlan = copy;
        _planId = copy.Id;
        SavePlans(_defaultPlanId);
        ApplyCurrentPlanToUi();
        _statusLabel.Text = $"已创建副本：{copyName}";
    }

    private async Task ExportCurrentFlowAsync()
    {
        if (_currentPlan is null)
        {
            return;
        }

        try
        {
            var fileName = FlowPlanFileService.CreateExportFileName(_currentPlan.Name);
            var dsl = FlowPlanFileService.SerializePlanForExchange(_currentPlan);
            FlowPlanFileService.WriteTextToDownloads(fileName, dsl);
            await DisplayAlertAsync("导出完成", $"已导出到 Download 目录：{fileName}", "确定");
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("导出失败", ex.Message, "确定");
        }
    }

    private string CreateUniquePlanName(string baseName)
    {
        return FlowPlanFileService.CreateUniquePlanName(_plans, baseName);
    }

    private async Task AddStepAsync()
    {
        if (_currentPlan is null)
        {
            return;
        }

        try
        {
            var step = BuildStepFromEditor(_currentPlan.Steps.Count + 1);
            EnsureEditableDepth(step, 1);
            _currentPlan.Steps.Add(step);
            RefreshStepList(_currentPlan.Steps.Count - 1);
            ApplyStepCountToHeader();
            SavePlans();
            _statusLabel.Text = "步骤已新增。";
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("提示", ex.Message, "确定");
        }
    }

    private async Task UpdateStepAsync()
    {
        if (HasSelectedLoopStep())
        {
            await UpdateLoopStepAsync();
            return;
        }

        if (HasSelectedBranchStep())
        {
            await UpdateBranchStepAsync();
            return;
        }

        if (_currentPlan is null || _selectedStepIndex < 0 || _selectedStepIndex >= _currentPlan.Steps.Count)
        {
            await DisplayAlertAsync("提示", "请先选中一个步骤。", "确定");
            return;
        }

        try
        {
            var existingStep = _currentPlan.Steps[_selectedStepIndex];
            var updatedStep = BuildStepFromEditor(_selectedStepIndex + 1);
            PreserveNestedSteps(existingStep, updatedStep);
            EnsureEditableDepth(updatedStep, 1);

            _currentPlan.Steps[_selectedStepIndex] = updatedStep;
            _selectedBranchOwnerIndex = updatedStep.Kind is AutomationStepKind.TextCondition or AutomationStepKind.OcrBranchSwitch ? _selectedStepIndex : -1;
            _selectedOcrBranchCaseIndex = updatedStep.Kind == AutomationStepKind.OcrBranchSwitch && updatedStep.OcrBranches.Count > 0
                ? Math.Clamp(_selectedOcrBranchCaseIndex, 0, updatedStep.OcrBranches.Count - 1)
                : -1;
            _selectedLoopOwnerIndex = updatedStep.Kind == AutomationStepKind.RepeatUntilText ? _selectedStepIndex : -1;
            _selectedBranchStepIndex = -1;
            _selectedLoopStepIndex = -1;
            RefreshStepList(_selectedStepIndex);
            RefreshBranchList();
            RefreshLoopList();
            SavePlans();
            _statusLabel.Text = "步骤已更新。";
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("提示", ex.Message, "确定");
        }
    }

    private async Task DeleteStepAsync()
    {
        if (HasSelectedLoopStep())
        {
            await DeleteLoopStepAsync();
            return;
        }

        if (HasSelectedBranchStep())
        {
            await DeleteBranchStepAsync();
            return;
        }

        if (_currentPlan is null || _selectedStepIndex < 0 || _selectedStepIndex >= _currentPlan.Steps.Count)
        {
            await DisplayAlertAsync("提示", "请先选中一个步骤。", "确定");
            return;
        }

        _currentPlan.Steps.RemoveAt(_selectedStepIndex);
        RefreshStepList();
        ClearStepEditor();
        _selectedBranchOwnerIndex = -1;
        _selectedBranchStepIndex = -1;
        _selectedLoopOwnerIndex = -1;
        _selectedLoopStepIndex = -1;
        RefreshBranchList();
        RefreshLoopList();
        ApplyStepCountToHeader();
        SavePlans();
        _statusLabel.Text = "步骤已删除。";
    }

    private async Task MoveStepUpAsync()
    {
        if (HasSelectedLoopStep())
        {
            await MoveLoopStepUpAsync();
            return;
        }

        if (HasSelectedBranchStep())
        {
            await MoveBranchStepUpAsync();
            return;
        }

        if (_currentPlan is null || _selectedStepIndex <= 0 || _selectedStepIndex >= _currentPlan.Steps.Count)
        {
            await DisplayAlertAsync("提示", "无法上移该步骤。", "确定");
            return;
        }

        (_currentPlan.Steps[_selectedStepIndex - 1], _currentPlan.Steps[_selectedStepIndex]) = (_currentPlan.Steps[_selectedStepIndex], _currentPlan.Steps[_selectedStepIndex - 1]);
        _selectedStepIndex--;
        RefreshStepList(_selectedStepIndex);
        SavePlans();
        _statusLabel.Text = "步骤已上移。";
    }

    private async Task MoveStepDownAsync()
    {
        if (HasSelectedLoopStep())
        {
            await MoveLoopStepDownAsync();
            return;
        }

        if (HasSelectedBranchStep())
        {
            await MoveBranchStepDownAsync();
            return;
        }

        if (_currentPlan is null || _selectedStepIndex < 0 || _selectedStepIndex >= _currentPlan.Steps.Count - 1)
        {
            await DisplayAlertAsync("提示", "无法下移该步骤。", "确定");
            return;
        }

        (_currentPlan.Steps[_selectedStepIndex], _currentPlan.Steps[_selectedStepIndex + 1]) = (_currentPlan.Steps[_selectedStepIndex + 1], _currentPlan.Steps[_selectedStepIndex]);
        _selectedStepIndex++;
        RefreshStepList(_selectedStepIndex);
        SavePlans();
        _statusLabel.Text = "步骤已下移。";
    }

    private async Task AddBranchStepAsync()
    {
        var branchSteps = GetActiveBranchSteps();
        if (branchSteps is null)
        {
            await DisplayAlertAsync("提示", "请先选中一个支持子分支的步骤。", "确定");
            return;
        }

        try
        {
            var step = BuildStepFromEditor(branchSteps.Count + 1);
            EnsureEditableDepth(step, 2);
            branchSteps.Add(step);
            SavePlans();
            RefreshStepList(_selectedBranchOwnerIndex);
            RefreshBranchList(branchSteps.Count - 1);
            _statusLabel.Text = $"已新增到「{GetActiveBranchDisplayName()}」分支。";
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("提示", ex.Message, "确定");
        }
    }

    private void AddHitTapBranchStep()
    {
        var owner = GetSelectedBranchOwner();
        var branchSteps = GetActiveBranchSteps();
        if (owner?.Kind != AutomationStepKind.OcrBranchSwitch
            || _activeBranchTarget != BranchTarget.OcrCase
            || branchSteps is null)
        {
            _statusLabel.Text = "只有 OCR 多分支的命中分支支持新增点击命中步骤。";
            return;
        }

        branchSteps.Add(new AutomationStep
        {
            Name = "点击命中",
            Kind = AutomationStepKind.Tap,
            UseLastOcrMatchPoint = true
        });
        SavePlans();
        RefreshStepList(_selectedBranchOwnerIndex);
        RefreshBranchList(branchSteps.Count - 1);
        _statusLabel.Text = $"已向「{GetActiveBranchDisplayName()}」新增点击命中步骤。";
    }

    private async Task UpdateBranchStepAsync()
    {
        var branchSteps = GetActiveBranchSteps();
        if (branchSteps is null || _selectedBranchStepIndex < 0 || _selectedBranchStepIndex >= branchSteps.Count)
        {
            await DisplayAlertAsync("提示", "请先选中一个分支步骤。", "确定");
            return;
        }

        try
        {
            var existingStep = branchSteps[_selectedBranchStepIndex];
            var updatedStep = BuildStepFromEditor(_selectedBranchStepIndex + 1);
            PreserveNestedSteps(existingStep, updatedStep);
            EnsureEditableDepth(updatedStep, 2);

            branchSteps[_selectedBranchStepIndex] = updatedStep;
            SavePlans();
            RefreshStepList(_selectedBranchOwnerIndex);
            RefreshBranchList(_selectedBranchStepIndex);
            _statusLabel.Text = $"「{GetActiveBranchDisplayName()}」分支步骤已更新。";
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("提示", ex.Message, "确定");
        }
    }

    private async Task DeleteBranchStepAsync()
    {
        var branchSteps = GetActiveBranchSteps();
        if (branchSteps is null || _selectedBranchStepIndex < 0 || _selectedBranchStepIndex >= branchSteps.Count)
        {
            await DisplayAlertAsync("提示", "请先选中一个分支步骤。", "确定");
            return;
        }

        branchSteps.RemoveAt(_selectedBranchStepIndex);
        _selectedBranchStepIndex = -1;
        SavePlans();
        RefreshStepList(_selectedBranchOwnerIndex);
        RefreshBranchList();
        ClearStepEditor();
        _statusLabel.Text = $"「{GetActiveBranchDisplayName()}」分支步骤已删除。";
    }

    private async Task MoveBranchStepUpAsync()
    {
        var branchSteps = GetActiveBranchSteps();
        if (branchSteps is null || _selectedBranchStepIndex <= 0 || _selectedBranchStepIndex >= branchSteps.Count)
        {
            await DisplayAlertAsync("提示", "无法上移该分支步骤。", "确定");
            return;
        }

        (branchSteps[_selectedBranchStepIndex - 1], branchSteps[_selectedBranchStepIndex]) = (branchSteps[_selectedBranchStepIndex], branchSteps[_selectedBranchStepIndex - 1]);
        _selectedBranchStepIndex--;
        SavePlans();
        RefreshStepList(_selectedBranchOwnerIndex);
        RefreshBranchList(_selectedBranchStepIndex);
        _statusLabel.Text = $"「{GetActiveBranchDisplayName()}」分支步骤已上移。";
    }

    private async Task MoveBranchStepDownAsync()
    {
        var branchSteps = GetActiveBranchSteps();
        if (branchSteps is null || _selectedBranchStepIndex < 0 || _selectedBranchStepIndex >= branchSteps.Count - 1)
        {
            await DisplayAlertAsync("提示", "无法下移该分支步骤。", "确定");
            return;
        }

        (branchSteps[_selectedBranchStepIndex], branchSteps[_selectedBranchStepIndex + 1]) = (branchSteps[_selectedBranchStepIndex + 1], branchSteps[_selectedBranchStepIndex]);
        _selectedBranchStepIndex++;
        SavePlans();
        RefreshStepList(_selectedBranchOwnerIndex);
        RefreshBranchList(_selectedBranchStepIndex);
        _statusLabel.Text = $"「{GetActiveBranchDisplayName()}」分支步骤已下移。";
    }

    private async Task AddLoopStepAsync()
    {
        var loopSteps = GetActiveLoopSteps();
        if (loopSteps is null)
        {
            await DisplayAlertAsync("提示", "请先选中一个重复直到文字出现步骤。", "确定");
            return;
        }

        try
        {
            var step = BuildStepFromEditor(loopSteps.Count + 1);
            EnsureEditableDepth(step, 2);
            loopSteps.Add(step);
            SavePlans();
            RefreshStepList(_selectedLoopOwnerIndex);
            RefreshLoopList(loopSteps.Count - 1);
            _statusLabel.Text = "已新增到循环体。";
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("提示", ex.Message, "确定");
        }
    }

    private async Task UpdateLoopStepAsync()
    {
        var loopSteps = GetActiveLoopSteps();
        if (loopSteps is null || _selectedLoopStepIndex < 0 || _selectedLoopStepIndex >= loopSteps.Count)
        {
            await DisplayAlertAsync("提示", "请先选中一个循环体步骤。", "确定");
            return;
        }

        try
        {
            var existingStep = loopSteps[_selectedLoopStepIndex];
            var updatedStep = BuildStepFromEditor(_selectedLoopStepIndex + 1);
            PreserveNestedSteps(existingStep, updatedStep);
            EnsureEditableDepth(updatedStep, 2);

            loopSteps[_selectedLoopStepIndex] = updatedStep;
            SavePlans();
            RefreshStepList(_selectedLoopOwnerIndex);
            RefreshLoopList(_selectedLoopStepIndex);
            _statusLabel.Text = "循环体步骤已更新。";
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("提示", ex.Message, "确定");
        }
    }

    private async Task DeleteLoopStepAsync()
    {
        var loopSteps = GetActiveLoopSteps();
        if (loopSteps is null || _selectedLoopStepIndex < 0 || _selectedLoopStepIndex >= loopSteps.Count)
        {
            await DisplayAlertAsync("提示", "请先选中一个循环体步骤。", "确定");
            return;
        }

        loopSteps.RemoveAt(_selectedLoopStepIndex);
        _selectedLoopStepIndex = -1;
        SavePlans();
        RefreshStepList(_selectedLoopOwnerIndex);
        RefreshLoopList();
        ClearStepEditor();
        _statusLabel.Text = "循环体步骤已删除。";
    }

    private async Task MoveLoopStepUpAsync()
    {
        var loopSteps = GetActiveLoopSteps();
        if (loopSteps is null || _selectedLoopStepIndex <= 0 || _selectedLoopStepIndex >= loopSteps.Count)
        {
            await DisplayAlertAsync("提示", "无法上移该循环体步骤。", "确定");
            return;
        }

        (loopSteps[_selectedLoopStepIndex - 1], loopSteps[_selectedLoopStepIndex]) = (loopSteps[_selectedLoopStepIndex], loopSteps[_selectedLoopStepIndex - 1]);
        _selectedLoopStepIndex--;
        SavePlans();
        RefreshStepList(_selectedLoopOwnerIndex);
        RefreshLoopList(_selectedLoopStepIndex);
        _statusLabel.Text = "循环体步骤已上移。";
    }

    private async Task MoveLoopStepDownAsync()
    {
        var loopSteps = GetActiveLoopSteps();
        if (loopSteps is null || _selectedLoopStepIndex < 0 || _selectedLoopStepIndex >= loopSteps.Count - 1)
        {
            await DisplayAlertAsync("提示", "无法下移该循环体步骤。", "确定");
            return;
        }

        (loopSteps[_selectedLoopStepIndex], loopSteps[_selectedLoopStepIndex + 1]) = (loopSteps[_selectedLoopStepIndex + 1], loopSteps[_selectedLoopStepIndex]);
        _selectedLoopStepIndex++;
        SavePlans();
        RefreshStepList(_selectedLoopOwnerIndex);
        RefreshLoopList(_selectedLoopStepIndex);
        _statusLabel.Text = "循环体步骤已下移。";
    }

    private async Task TestStepAsync()
    {
        AutomationStep step;
        try
        {
            step = BuildStepFromEditor(_selectedStepIndex >= 0 ? _selectedStepIndex + 1 : 1);
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("提示", ex.Message, "确定");
            return;
        }

        if (await TryTestStepWithScreenshotAsync(step))
        {
            return;
        }

        var result = await Task.Run(() => _runner.TestStepAsync(step, _runtime));
        _statusLabel.Text = "单步测试：" + Environment.NewLine + string.Join(Environment.NewLine, result.Messages);
    }

    private async Task<bool> TryTestStepWithScreenshotAsync(AutomationStep step)
    {
        if (_currentPlan is null
            || step.Kind is not (AutomationStepKind.TextCondition or AutomationStepKind.RepeatUntilText or AutomationStepKind.Tap or AutomationStepKind.Swipe or AutomationStepKind.FindAndTap or AutomationStepKind.OcrBranchSwitch)
            || string.IsNullOrWhiteSpace(_currentPlan.ScreenshotImagePath)
            || !File.Exists(_currentPlan.ScreenshotImagePath))
        {
            return false;
        }

        var screenshotImagePath = _currentPlan.ScreenshotImagePath;
        var detailText = BuildScreenshotPreviewDetail(step, null, null);
        ScreenshotPreviewAnnotation? annotation = null;
        if (step.Kind is AutomationStepKind.TextCondition or AutomationStepKind.RepeatUntilText)
        {
            if (_runtime is not AndroidAutomationRuntime androidRuntime)
            {
                return false;
            }

            var stopwatch = Stopwatch.StartNew();
            try
            {
                var actualText = await Task.Run(() => androidRuntime.RecognizeTextInImageRegion(screenshotImagePath, step.Region, step.RecognitionMode));
                stopwatch.Stop();
                var matched = IsTextMatch(actualText, step.ExpectedText, step.MatchMode);
                detailText = BuildScreenshotPreviewDetail(step, actualText, $"耗时 {stopwatch.Elapsed.TotalMilliseconds:0.##} ms，结果 {(matched ? "命中" : "未命中")}");
                _statusLabel.Text = "截图文字测试：" + Environment.NewLine
                    + $"识别结果“{actualText}”" + Environment.NewLine
                    + $"匹配规则={AutomationDisplayNames.ToDisplayName(step.MatchMode)}“{step.ExpectedText}”，结果={(matched ? "命中" : "未命中")}，耗时={stopwatch.Elapsed.TotalMilliseconds:0.##} ms。";
            }
            catch (Exception ex)
            {
                stopwatch.Stop();
                detailText = BuildScreenshotPreviewDetail(step, null, ex.Message);
                _statusLabel.Text = "截图文字测试失败：" + ex.Message;
            }
        }
        else if (step.Kind == AutomationStepKind.FindAndTap)
        {
            if (step.RecognitionMode != TextRecognitionMode.PpOcrV6Small)
            {
                return false;
            }

            if (_runtime is not AndroidAutomationRuntime androidRuntime)
            {
                return false;
            }

            var stopwatch = Stopwatch.StartNew();
            try
            {
                var preview = await Task.Run(() => androidRuntime.PreviewFindAndTapInImage(screenshotImagePath, step.Region, step.FindText));
                stopwatch.Stop();
                annotation = preview.Annotation;
                var resultText = preview.Matched
                    ? $"耗时 {stopwatch.Elapsed.TotalMilliseconds:0.##} ms，命中“{preview.MatchedText}”，点击 ({preview.TapX},{preview.TapY})"
                    : $"耗时 {stopwatch.Elapsed.TotalMilliseconds:0.##} ms，未命中。候选={preview.CandidateSummary}";
                detailText = BuildScreenshotPreviewDetail(step, preview.CandidateSummary, resultText);
                _statusLabel.Text = preview.Matched
                    ? "截图查找并点击测试：" + Environment.NewLine + resultText
                    : "截图查找并点击未命中：" + Environment.NewLine + resultText;
            }
            catch (Exception ex)
            {
                stopwatch.Stop();
                detailText = BuildScreenshotPreviewDetail(step, null, ex.Message);
                _statusLabel.Text = "截图查找并点击测试失败：" + ex.Message;
            }
        }
        else if (step.Kind == AutomationStepKind.OcrBranchSwitch)
        {
            if (step.RecognitionMode != TextRecognitionMode.PpOcrV6Small)
            {
                return false;
            }

            if (_runtime is not AndroidAutomationRuntime androidRuntime)
            {
                return false;
            }

            var stopwatch = Stopwatch.StartNew();
            try
            {
                var candidates = await Task.Run(() => androidRuntime.PreviewOcrCandidatesInImage(screenshotImagePath, step.Region, step.UseOcrDetection));
                var selection = OcrBranchSwitchEvaluator.Evaluate(step, candidates);
                stopwatch.Stop();
                var matched = selection.Matched && selection.MatchedCandidate is not null;
                ScreenshotPreviewAnnotation? matchedAnnotation = null;
                if (matched)
                {
                    matchedAnnotation = new ScreenshotPreviewAnnotation(
                        selection.MatchedCandidate!.QuadPoints.Select(point => new ScreenshotPreviewPoint(point.X, point.Y)).ToArray(),
                        new ScreenshotPreviewPoint(selection.MatchedCandidate.CenterX, selection.MatchedCandidate.CenterY));
                }

                var resultText = matched
                    ? $"耗时 {stopwatch.Elapsed.TotalMilliseconds:0.##} ms，命中分支“{selection.MatchedBranch!.Name}”，文本“{selection.MatchedCandidate!.Text}”，坐标 ({selection.MatchedCandidate.CenterX},{selection.MatchedCandidate.CenterY})"
                    : $"耗时 {stopwatch.Elapsed.TotalMilliseconds:0.##} ms，未命中分支，候选={selection.CandidateSummary}";
                detailText = BuildScreenshotPreviewDetail(step, selection.CandidateSummary, resultText);
                annotation = matchedAnnotation;
                _statusLabel.Text = matched
                    ? "截图 OCR 多分支测试：" + Environment.NewLine + resultText
                    : "截图 OCR 多分支未命中：" + Environment.NewLine + resultText;
            }
            catch (Exception ex)
            {
                stopwatch.Stop();
                detailText = BuildScreenshotPreviewDetail(step, null, ex.Message);
                _statusLabel.Text = "截图 OCR 多分支测试失败：" + ex.Message;
            }
        }
        else
        {
            _statusLabel.Text = "已打开测试截图预览并高亮当前步骤。";
        }

        await Navigation.PushAsync(new ScreenshotPreviewPage(screenshotImagePath, step, detailText, annotation));
        return true;
    }

    private static string BuildScreenshotPreviewDetail(AutomationStep step, string? recognizedText, string? resultText)
    {
        var detail = BuildStepDetail(step);
        if (!string.IsNullOrWhiteSpace(recognizedText))
        {
            detail += Environment.NewLine + $"识别结果：{recognizedText}";
        }

        if (!string.IsNullOrWhiteSpace(resultText))
        {
            detail += Environment.NewLine + resultText;
        }

        return detail;
    }

    private static bool IsTextMatch(string actualText, string expectedText, TextMatchMode mode)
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

    private void OnStepItemTapped(object? sender, TappedEventArgs e)
    {
        if ((sender as BindableObject)?.BindingContext is not StepDisplayItem item)
        {
            _selectedStepIndex = -1;
            _selectedBranchOwnerIndex = -1;
            _selectedBranchStepIndex = -1;
            _selectedLoopOwnerIndex = -1;
            _selectedLoopStepIndex = -1;
            RefreshBranchList();
            RefreshLoopList();
            return;
        }

        _selectedStepIndex = item.Index;
        _selectedBranchOwnerIndex = item.Step.Kind is AutomationStepKind.TextCondition or AutomationStepKind.OcrBranchSwitch ? item.Index : -1;
        _selectedOcrBranchCaseIndex = item.Step.Kind == AutomationStepKind.OcrBranchSwitch && item.Step.OcrBranches.Count > 0 ? 0 : -1;
        _activeBranchTarget = item.Step.Kind == AutomationStepKind.OcrBranchSwitch
            ? (item.Step.OcrBranches.Count > 0 ? BranchTarget.OcrCase : BranchTarget.OcrDefault)
            : BranchTarget.Matched;
        _selectedLoopOwnerIndex = item.Step.Kind == AutomationStepKind.RepeatUntilText ? item.Index : -1;
        _selectedBranchStepIndex = -1;
        _selectedLoopStepIndex = -1;
        RefreshStepList(_selectedStepIndex);
        FillStepEditor(item.Step);
        RefreshBranchList();
        RefreshLoopList();
    }

    private void OnStepKindChanged(object? sender, EventArgs e)
    {
        RefreshRecognitionModePicker();
        UpdateStepFieldVisibility();
    }

    private void ApplyStepCountToHeader()
    {
        if (_currentPlan is not null)
        {
            _flowMetaLabel.Text = $"共 {_currentPlan.Steps.Count} 个步骤，编辑后会自动保存。";
        }
    }

    private bool HasSelectedBranchStep()
    {
        var branchSteps = GetActiveBranchSteps();
        return branchSteps is not null && _selectedBranchStepIndex >= 0 && _selectedBranchStepIndex < branchSteps.Count;
    }

    private bool HasSelectedLoopStep()
    {
        var loopSteps = GetActiveLoopSteps();
        return loopSteps is not null && _selectedLoopStepIndex >= 0 && _selectedLoopStepIndex < loopSteps.Count;
    }

    private AutomationStep? GetSelectedBranchOwner()
    {
        if (_currentPlan is null || _selectedBranchOwnerIndex < 0 || _selectedBranchOwnerIndex >= _currentPlan.Steps.Count)
        {
            return null;
        }

        var step = _currentPlan.Steps[_selectedBranchOwnerIndex];
        return step.Kind is AutomationStepKind.TextCondition or AutomationStepKind.OcrBranchSwitch ? step : null;
    }

    private List<AutomationStep>? GetActiveBranchSteps()
    {
        var owner = GetSelectedBranchOwner();
        if (owner is null)
        {
            return null;
        }

        if (owner.Kind == AutomationStepKind.OcrBranchSwitch)
        {
            if (_activeBranchTarget == BranchTarget.OcrDefault)
            {
                return owner.DefaultSteps;
            }

            if (_selectedOcrBranchCaseIndex < 0 || _selectedOcrBranchCaseIndex >= owner.OcrBranches.Count)
            {
                return null;
            }

            return owner.OcrBranches[_selectedOcrBranchCaseIndex].Steps;
        }

        return _activeBranchTarget == BranchTarget.Matched ? owner.WhenMatched : owner.WhenNotMatched;
    }

    private OcrBranchCase? GetSelectedOcrBranchCase()
    {
        var owner = GetSelectedBranchOwner();
        if (owner?.Kind != AutomationStepKind.OcrBranchSwitch
            || _activeBranchTarget != BranchTarget.OcrCase
            || _selectedOcrBranchCaseIndex < 0
            || _selectedOcrBranchCaseIndex >= owner.OcrBranches.Count)
        {
            return null;
        }

        return owner.OcrBranches[_selectedOcrBranchCaseIndex];
    }

    private AutomationStep? GetSelectedLoopOwner()
    {
        if (_currentPlan is null || _selectedLoopOwnerIndex < 0 || _selectedLoopOwnerIndex >= _currentPlan.Steps.Count)
        {
            return null;
        }

        var step = _currentPlan.Steps[_selectedLoopOwnerIndex];
        return step.Kind == AutomationStepKind.RepeatUntilText ? step : null;
    }

    private List<AutomationStep>? GetActiveLoopSteps()
    {
        return GetSelectedLoopOwner()?.LoopSteps;
    }

    private string GetActiveBranchDisplayName()
    {
        var owner = GetSelectedBranchOwner();
        if (owner?.Kind == AutomationStepKind.OcrBranchSwitch)
        {
            if (_activeBranchTarget == BranchTarget.OcrDefault)
            {
                return "默认分支";
            }

            if (_selectedOcrBranchCaseIndex >= 0 && _selectedOcrBranchCaseIndex < owner.OcrBranches.Count)
            {
                return owner.OcrBranches[_selectedOcrBranchCaseIndex].Name;
            }

            return "OCR 分支";
        }

        return _activeBranchTarget == BranchTarget.Matched ? MatchedBranchName : NotMatchedBranchName;
    }

    private void RefreshBranchList(int selectedIndex = -1)
    {
        RefreshBranchPickerItems();
        var branchSteps = GetActiveBranchSteps();
        _branchEditor.IsVisible = branchSteps is not null;
        if (branchSteps is null)
        {
            _branchCollectionView.ItemsSource = null;
            _selectedBranchStepIndex = -1;
            return;
        }

        var items = branchSteps.Select((step, index) => new StepDisplayItem(index, step, BuildStepSummary(step))).ToList();
        foreach (var item in items)
        {
            item.IsSelected = item.Index == selectedIndex;
        }

        _branchMetaLabel.Text = $"当前分支：{GetActiveBranchDisplayName()}，共 {items.Count} 个步骤。";
        _branchCollectionView.ItemsSource = items;
        if (selectedIndex >= 0 && selectedIndex < items.Count)
        {
            _selectedBranchStepIndex = selectedIndex;
        }
        else
        {
            _selectedBranchStepIndex = -1;
        }

        RefreshOcrCaseEditor();
    }

    private void RefreshBranchPickerItems()
    {
        var owner = GetSelectedBranchOwner();
        if (owner is null)
        {
            _branchPicker.ItemsSource = null;
            return;
        }

        if (owner.Kind == AutomationStepKind.OcrBranchSwitch)
        {
            var items = new List<string> { "默认分支" };
            items.AddRange(owner.OcrBranches.Select(branch => string.IsNullOrWhiteSpace(branch.Name) ? "未命名分支" : branch.Name));
            _branchPicker.ItemsSource = items;
            _branchPicker.SelectedIndex = _activeBranchTarget == BranchTarget.OcrDefault
                ? 0
                : Math.Clamp(_selectedOcrBranchCaseIndex + 1, 0, items.Count - 1);
            return;
        }

        _branchPicker.ItemsSource = new[] { MatchedBranchName, NotMatchedBranchName };
        _branchPicker.SelectedIndex = _activeBranchTarget == BranchTarget.NotMatched ? 1 : 0;
    }

    private void RefreshOcrCaseEditor()
    {
        var branchCase = GetSelectedOcrBranchCase();
        _ocrCaseEditor.IsVisible = branchCase is not null;
        if (branchCase is null)
        {
            _ocrCaseNameEntry.Text = string.Empty;
            _ocrCaseExpectedTextEntry.Text = string.Empty;
            _ocrCaseLeftEntry.Text = string.Empty;
            _ocrCaseTopEntry.Text = string.Empty;
            _ocrCaseWidthEntry.Text = string.Empty;
            _ocrCaseHeightEntry.Text = string.Empty;
            _ocrCaseMatchModePicker.SelectedIndex = 0;
            return;
        }

        _ocrCaseNameEntry.Text = branchCase.Name;
        _ocrCaseExpectedTextEntry.Text = branchCase.ExpectedText;
        _ocrCaseLeftEntry.Text = branchCase.Region.Left.ToString();
        _ocrCaseTopEntry.Text = branchCase.Region.Top.ToString();
        _ocrCaseWidthEntry.Text = branchCase.Region.Width.ToString();
        _ocrCaseHeightEntry.Text = branchCase.Region.Height.ToString();
        SetPickerValue(_ocrCaseMatchModePicker, AutomationDisplayNames.ToDisplayName(branchCase.MatchMode));
    }

    private void RefreshLoopList(int selectedIndex = -1)
    {
        var loopSteps = GetActiveLoopSteps();
        _loopEditor.IsVisible = loopSteps is not null;
        if (loopSteps is null)
        {
            _loopCollectionView.ItemsSource = null;
            _selectedLoopStepIndex = -1;
            return;
        }

        var owner = GetSelectedLoopOwner();
        var items = loopSteps.Select((step, index) => new StepDisplayItem(index, step, BuildStepSummary(step))).ToList();
        foreach (var item in items)
        {
            item.IsSelected = item.Index == selectedIndex;
        }

        _loopMetaLabel.Text = $"最多检查 {Math.Max(1, owner?.MaxAttempts ?? 1)} 次，未命中时执行循环体 {items.Count} 个步骤，间隔 {Math.Max(0, owner?.IntervalMilliseconds ?? 0)} ms。";
        _loopCollectionView.ItemsSource = items;
        if (selectedIndex >= 0 && selectedIndex < items.Count)
        {
            _selectedLoopStepIndex = selectedIndex;
        }
        else
        {
            _selectedLoopStepIndex = -1;
        }
    }

    private void UpdateStepFieldVisibility()
    {
        var kind = GetSelectedStepKind();
        _textRecognitionModePicker.Title = kind == AutomationStepKind.OcrBranchSwitch ? "OCR 方式固定为 PP-OCRv6 小模型" : "选择识别方式";
        _regionEditor.IsVisible = kind is AutomationStepKind.TextCondition or AutomationStepKind.RepeatUntilText or AutomationStepKind.FindAndTap or AutomationStepKind.OcrBranchSwitch;
        _textMatchEditor.IsVisible = kind is AutomationStepKind.TextCondition or AutomationStepKind.RepeatUntilText;
        _findTapSearchEditor.IsVisible = kind == AutomationStepKind.FindAndTap;
        _launchAppEditor.IsVisible = kind == AutomationStepKind.LaunchApp;
        _systemKeyEditor.IsVisible = kind == AutomationStepKind.SystemKey;
        _mediaMuteEditor.IsVisible = kind == AutomationStepKind.MediaMute;
        _ocrSwitchEditor.IsVisible = kind == AutomationStepKind.OcrBranchSwitch;
        _loopSettingsEditor.IsVisible = kind == AutomationStepKind.RepeatUntilText;
        _swipeEditor.IsVisible = kind == AutomationStepKind.Swipe;
        _tapEditor.IsVisible = kind == AutomationStepKind.Tap;
        _durationEditor.IsVisible = kind is AutomationStepKind.Swipe or AutomationStepKind.Delay or AutomationStepKind.Tone or AutomationStepKind.Vibrate;
        _toneEditor.IsVisible = kind == AutomationStepKind.Tone;
        _vibrationEditor.IsVisible = kind == AutomationStepKind.Vibrate;
        var canTestStep = kind != AutomationStepKind.Delay;
        _testStepButton.IsEnabled = canTestStep;
        _testBranchStepButton.IsEnabled = canTestStep;
        _testLoopStepButton.IsEnabled = canTestStep;
        _addHitTapBranchStepButton.IsVisible = IsOcrMatchedBranchActive();
        RefreshTapEditorState();
    }

    private void RefreshStepList(int selectedIndex = -1)
    {
        if (_currentPlan is null)
        {
            _stepCollectionView.ItemsSource = null;
            return;
        }

        var items = _currentPlan.Steps.Select((step, index) => new StepDisplayItem(index, step, BuildStepSummary(step))).ToList();
        foreach (var item in items)
        {
            item.IsSelected = item.Index == selectedIndex;
        }

        _stepCollectionView.ItemsSource = items;
        if (selectedIndex >= 0 && selectedIndex < items.Count)
        {
            _selectedStepIndex = selectedIndex;
        }
        else
        {
            _selectedStepIndex = -1;
        }
    }

    private static string BuildStepSummary(AutomationStep step)
    {
        var kindName = AutomationDisplayNames.ToDisplayName(step.Kind);
        return step.Kind switch
        {
            AutomationStepKind.TextCondition => $"{step.Name} | {kindName}：{AutomationDisplayNames.ToDisplayName(step.RecognitionMode)}，区域({step.Region.Left},{step.Region.Top},{step.Region.Width},{step.Region.Height}) {AutomationDisplayNames.ToDisplayName(step.MatchMode)} “{step.ExpectedText}”，命中 {step.WhenMatched.Count} 步，未命中 {step.WhenNotMatched.Count} 步",
            AutomationStepKind.RepeatUntilText => $"{step.Name} | {kindName}：{AutomationDisplayNames.ToDisplayName(step.RecognitionMode)}，最多 {step.MaxAttempts} 次，间隔 {step.IntervalMilliseconds}ms，循环体 {step.LoopSteps.Count} 步，直到 {AutomationDisplayNames.ToDisplayName(step.MatchMode)} “{step.ExpectedText}”",
            AutomationStepKind.Swipe => $"{step.Name} | {kindName}：({step.StartX},{step.StartY}) → ({step.EndX},{step.EndY})，{step.DurationMilliseconds}ms",
            AutomationStepKind.Tap => step.UseLastOcrMatchPoint
                ? $"{step.Name} | 点击命中：使用上一次 OCR 命中中心点"
                : $"{step.Name} | {kindName}：({step.X},{step.Y})",
            AutomationStepKind.Delay => $"{step.Name} | {kindName}：{step.DurationMilliseconds}ms",
            AutomationStepKind.Tone => $"{step.Name} | {kindName}：{AutomationDisplayNames.ToDisplayName(step.ToneKind)}，{step.DurationMilliseconds}ms，系统音={step.UseSystemTone}",
            AutomationStepKind.Vibrate => $"{step.Name} | {kindName}：{AutomationDisplayNames.ToDisplayName(step.VibrationPattern)}，{step.DurationMilliseconds}ms",
            AutomationStepKind.FindAndTap => $"{step.Name} | {kindName}：{AutomationDisplayNames.ToDisplayName(step.RecognitionMode)}，类名={step.FindClassName}，文本/描述={step.FindText}，区域({step.Region.Left},{step.Region.Top},{step.Region.Width},{step.Region.Height})，超时 {step.FindTimeoutMilliseconds}ms",
            AutomationStepKind.OcrBranchSwitch => $"{step.Name} | {kindName}：{AutomationDisplayNames.ToDisplayName(step.RecognitionMode)}，区域({step.Region.Left},{step.Region.Top},{step.Region.Width},{step.Region.Height})，分支 {step.OcrBranches.Count} 个，默认 {step.DefaultSteps.Count} 步，阈值 {step.OverlapThresholdPercent}% ，DET={(step.UseOcrDetection ? "开" : "关")}",
            AutomationStepKind.LaunchApp => $"{step.Name} | {kindName}：包名={step.PackageName}，Action={step.IntentAction}，Data={step.IntentDataUri}",
            AutomationStepKind.SystemKey => $"{step.Name} | {kindName}：{AutomationDisplayNames.ToDisplayName(step.SystemKeyKind)}",
            AutomationStepKind.MediaMute => $"{step.Name} | {kindName}：{(step.MediaMuted ? "静音并保存原音量" : "恢复原音量")}",
            _ => step.Name
        };
    }

    private static string BuildStepDetail(AutomationStep step)
    {
        var kindName = AutomationDisplayNames.ToDisplayName(step.Kind);
        return step.Kind switch
        {
            AutomationStepKind.TextCondition => $"{kindName} · {AutomationDisplayNames.ToDisplayName(step.RecognitionMode)} · 区域 {step.Region.Left},{step.Region.Top},{step.Region.Width},{step.Region.Height} · {AutomationDisplayNames.ToDisplayName(step.MatchMode)} “{step.ExpectedText}” · 命中 {step.WhenMatched.Count} 步 / 未命中 {step.WhenNotMatched.Count} 步",
            AutomationStepKind.RepeatUntilText => $"{kindName} · {AutomationDisplayNames.ToDisplayName(step.RecognitionMode)} · 最多 {step.MaxAttempts} 次 · 间隔 {step.IntervalMilliseconds}ms · 循环体 {step.LoopSteps.Count} 步 · 直到 {AutomationDisplayNames.ToDisplayName(step.MatchMode)} “{step.ExpectedText}”",
            AutomationStepKind.Swipe => $"{kindName} · {step.StartX},{step.StartY} 到 {step.EndX},{step.EndY} · {step.DurationMilliseconds}ms",
            AutomationStepKind.Tap => step.UseLastOcrMatchPoint
                ? "点击命中 · 使用上一次 OCR 命中中心点"
                : $"{kindName} · 坐标 {step.X},{step.Y}",
            AutomationStepKind.Delay => $"{kindName} · {step.DurationMilliseconds}ms",
            AutomationStepKind.Tone => $"{kindName} · {AutomationDisplayNames.ToDisplayName(step.ToneKind)} · {step.DurationMilliseconds}ms · 系统音={step.UseSystemTone}",
            AutomationStepKind.Vibrate => $"{kindName} · {AutomationDisplayNames.ToDisplayName(step.VibrationPattern)} · {step.DurationMilliseconds}ms",
            AutomationStepKind.FindAndTap => $"{kindName} · {AutomationDisplayNames.ToDisplayName(step.RecognitionMode)} · 类名={step.FindClassName} · 文本/描述={step.FindText} · 区域 {step.Region.Left},{step.Region.Top},{step.Region.Width},{step.Region.Height} · 超时 {step.FindTimeoutMilliseconds}ms",
            AutomationStepKind.OcrBranchSwitch => $"{kindName} · {AutomationDisplayNames.ToDisplayName(step.RecognitionMode)} · 区域 {step.Region.Left},{step.Region.Top},{step.Region.Width},{step.Region.Height} · 分支 {step.OcrBranches.Count} 个 · 默认 {step.DefaultSteps.Count} 步 · 阈值 {step.OverlapThresholdPercent}% · DET={(step.UseOcrDetection ? "开" : "关")}",
            AutomationStepKind.LaunchApp => $"{kindName} · 包名={step.PackageName} · Action={step.IntentAction} · Data={step.IntentDataUri}",
            AutomationStepKind.SystemKey => $"{kindName} · {AutomationDisplayNames.ToDisplayName(step.SystemKeyKind)}",
            AutomationStepKind.MediaMute => $"{kindName} · {(step.MediaMuted ? "静音并保存原音量" : "恢复原音量")}",
            _ => kindName
        };
    }

    private void FillStepEditor(AutomationStep step)
    {
        SetPickerValue(_stepKindPicker, AutomationDisplayNames.ToDisplayName(step.Kind));
        RefreshRecognitionModePicker(step.Kind, step.Kind == AutomationStepKind.OcrBranchSwitch ? TextRecognitionMode.PpOcrV6Small : step.RecognitionMode);
        SetPickerValue(_matchModePicker, AutomationDisplayNames.ToDisplayName(step.MatchMode));
        UpdateStepFieldVisibility();
        _stepNameEntry.Text = step.Name;
        _leftEntry.Text = step.Region.Left.ToString();
        _topEntry.Text = step.Region.Top.ToString();
        _widthEntry.Text = step.Region.Width.ToString();
        _heightEntry.Text = step.Region.Height.ToString();
        _expectedTextEntry.Text = step.ExpectedText;
        _startXEntry.Text = step.StartX.ToString();
        _startYEntry.Text = step.StartY.ToString();
        _endXEntry.Text = step.EndX.ToString();
        _endYEntry.Text = step.EndY.ToString();
        _tapXEntry.Text = step.X.ToString();
        _tapYEntry.Text = step.Y.ToString();
        _durationEntry.Text = step.DurationMilliseconds.ToString();
        _maxAttemptsEntry.Text = step.MaxAttempts.ToString();
        _intervalEntry.Text = step.IntervalMilliseconds.ToString();
        _useSystemToneSwitch.IsToggled = step.UseSystemTone;
        _mediaMutedSwitch.IsToggled = step.MediaMuted;
        _useLastOcrMatchPointSwitch.IsToggled = step.UseLastOcrMatchPoint;
        SetPickerValue(_toneKindPicker, AutomationDisplayNames.ToDisplayName(step.ToneKind));
        SetPickerValue(_vibrationPatternPicker, AutomationDisplayNames.ToDisplayName(step.VibrationPattern));
        SetPickerValue(_systemKeyKindPicker, AutomationDisplayNames.ToDisplayName(step.SystemKeyKind));
        _findClassNameEntry.Text = step.FindClassName;
        _findTextEntry.Text = step.FindText;
        _findTimeoutEntry.Text = step.FindTimeoutMilliseconds.ToString();
        _packageNameEntry.Text = step.PackageName;
        _intentActionEntry.Text = step.IntentAction;
        _intentDataUriEntry.Text = step.IntentDataUri;
        _overlapThresholdEntry.Text = step.OverlapThresholdPercent.ToString();
        _useOcrDetectionSwitch.IsToggled = step.UseOcrDetection;
    }

    private void ClearStepEditor()
    {
        _stepNameEntry.Text = string.Empty;
        _leftEntry.Text = string.Empty;
        _topEntry.Text = string.Empty;
        _widthEntry.Text = string.Empty;
        _heightEntry.Text = string.Empty;
        _expectedTextEntry.Text = string.Empty;
        _startXEntry.Text = string.Empty;
        _startYEntry.Text = string.Empty;
        _endXEntry.Text = string.Empty;
        _endYEntry.Text = string.Empty;
        _tapXEntry.Text = string.Empty;
        _tapYEntry.Text = string.Empty;
        _durationEntry.Text = "300";
        _maxAttemptsEntry.Text = "5";
        _intervalEntry.Text = "800";
        _useSystemToneSwitch.IsToggled = true;
        _mediaMutedSwitch.IsToggled = true;
        _useLastOcrMatchPointSwitch.IsToggled = false;
        _toneKindPicker.SelectedIndex = 0;
        _vibrationPatternPicker.SelectedIndex = 0;
        _systemKeyKindPicker.SelectedIndex = 0;
        _findClassNameEntry.Text = string.Empty;
        _findTextEntry.Text = string.Empty;
        _findTimeoutEntry.Text = "3000";
        _packageNameEntry.Text = string.Empty;
        _intentActionEntry.Text = string.Empty;
        _intentDataUriEntry.Text = string.Empty;
        _overlapThresholdEntry.Text = "70";
        _useOcrDetectionSwitch.IsToggled = true;
        _stepKindPicker.SelectedIndex = 0;
        _textRecognitionModePicker.SelectedIndex = 0;
        _matchModePicker.SelectedIndex = 0;
        UpdateStepFieldVisibility();
    }

    private AutomationStep BuildStepFromEditor(int sequence)
    {
        var kind = GetSelectedStepKind();
        var step = new AutomationStep
        {
            Kind = kind,
            Name = string.IsNullOrWhiteSpace(_stepNameEntry.Text) ? $"步骤 {sequence}" : _stepNameEntry.Text.Trim(),
            DurationMilliseconds = ParseOrDefault(_durationEntry.Text, 300),
            UseSystemTone = _useSystemToneSwitch.IsToggled,
            ToneKind = GetSelectedToneKind(),
            VibrationPattern = GetSelectedVibrationPattern(),
            SystemKeyKind = GetSelectedSystemKeyKind(),
            MediaMuted = _mediaMutedSwitch.IsToggled,
            UseLastOcrMatchPoint = _useLastOcrMatchPointSwitch.IsToggled
        };

        switch (kind)
        {
            case AutomationStepKind.TextCondition:
                step.Region = new ScreenRegion
                {
                    Left = ParseOrDefault(_leftEntry.Text),
                    Top = ParseOrDefault(_topEntry.Text),
                    Width = ParseOrDefault(_widthEntry.Text),
                    Height = ParseOrDefault(_heightEntry.Text)
                };
                step.RecognitionMode = GetSelectedRecognitionMode();
                step.MatchMode = GetSelectedMatchMode();
                step.ExpectedText = _expectedTextEntry.Text?.Trim() ?? string.Empty;
                break;
            case AutomationStepKind.RepeatUntilText:
                step.Region = new ScreenRegion
                {
                    Left = ParseOrDefault(_leftEntry.Text),
                    Top = ParseOrDefault(_topEntry.Text),
                    Width = ParseOrDefault(_widthEntry.Text),
                    Height = ParseOrDefault(_heightEntry.Text)
                };
                step.RecognitionMode = GetSelectedRecognitionMode();
                step.MatchMode = GetSelectedMatchMode();
                step.ExpectedText = _expectedTextEntry.Text?.Trim() ?? string.Empty;
                step.MaxAttempts = Math.Max(1, ParseOrDefault(_maxAttemptsEntry.Text, 5));
                step.IntervalMilliseconds = Math.Max(0, ParseOrDefault(_intervalEntry.Text, 800));
                break;
            case AutomationStepKind.Swipe:
                step.StartX = ParseOrDefault(_startXEntry.Text);
                step.StartY = ParseOrDefault(_startYEntry.Text);
                step.EndX = ParseOrDefault(_endXEntry.Text);
                step.EndY = ParseOrDefault(_endYEntry.Text);
                break;
            case AutomationStepKind.Tap:
                step.X = ParseOrDefault(_tapXEntry.Text);
                step.Y = ParseOrDefault(_tapYEntry.Text);
                break;
            case AutomationStepKind.FindAndTap:
                step.Region = new ScreenRegion
                {
                    Left = ParseOrDefault(_leftEntry.Text),
                    Top = ParseOrDefault(_topEntry.Text),
                    Width = ParseOrDefault(_widthEntry.Text),
                    Height = ParseOrDefault(_heightEntry.Text)
                };
                step.RecognitionMode = GetSelectedRecognitionMode();
                step.FindClassName = _findClassNameEntry.Text?.Trim() ?? string.Empty;
                step.FindText = _findTextEntry.Text?.Trim() ?? string.Empty;
                step.FindTimeoutMilliseconds = Math.Max(0, ParseOrDefault(_findTimeoutEntry.Text, 3000));

                if (step.RecognitionMode == TextRecognitionMode.PpOcrV6Small)
                {
                    if (string.IsNullOrWhiteSpace(step.FindText))
                    {
                        throw new InvalidOperationException("查找并点击使用 OCR 时，文本/描述不能为空。");
                    }
                }
                else if (string.IsNullOrWhiteSpace(step.FindClassName) && string.IsNullOrWhiteSpace(step.FindText))
                {
                    throw new InvalidOperationException("查找并点击使用无障碍节点时，类名和文本/描述不能同时为空。");
                }

                break;
            case AutomationStepKind.OcrBranchSwitch:
                step.Region = new ScreenRegion
                {
                    Left = ParseOrDefault(_leftEntry.Text),
                    Top = ParseOrDefault(_topEntry.Text),
                    Width = ParseOrDefault(_widthEntry.Text),
                    Height = ParseOrDefault(_heightEntry.Text)
                };
                step.RecognitionMode = TextRecognitionMode.PpOcrV6Small;
                step.OverlapThresholdPercent = Math.Clamp(ParseOrDefault(_overlapThresholdEntry.Text, 70), 0, 100);
                step.StoreLastOcrMatchPoint = true;
                step.UseOcrDetection = _useOcrDetectionSwitch.IsToggled;
                break;
            case AutomationStepKind.LaunchApp:
                step.PackageName = _packageNameEntry.Text?.Trim() ?? string.Empty;
                step.IntentAction = _intentActionEntry.Text?.Trim() ?? string.Empty;
                step.IntentDataUri = _intentDataUriEntry.Text?.Trim() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(step.PackageName))
                {
                    throw new InvalidOperationException("启动应用时包名不能为空。");
                }

                break;
            case AutomationStepKind.SystemKey:
                break;
        }

        return step;
    }

    private static void PreserveNestedSteps(AutomationStep existingStep, AutomationStep updatedStep)
    {
        if (existingStep.Kind == AutomationStepKind.TextCondition && updatedStep.Kind == AutomationStepKind.TextCondition)
        {
            updatedStep.WhenMatched = existingStep.WhenMatched;
            updatedStep.WhenNotMatched = existingStep.WhenNotMatched;
        }

        if (existingStep.Kind == AutomationStepKind.RepeatUntilText && updatedStep.Kind == AutomationStepKind.RepeatUntilText)
        {
            updatedStep.LoopSteps = existingStep.LoopSteps;
        }

        if (existingStep.Kind == AutomationStepKind.OcrBranchSwitch && updatedStep.Kind == AutomationStepKind.OcrBranchSwitch)
        {
            updatedStep.OcrBranches = existingStep.OcrBranches;
            updatedStep.DefaultSteps = existingStep.DefaultSteps;
        }
    }

    private static void EnsureEditableDepth(AutomationStep step, int currentDepth)
    {
        if (GetMaxDepth(step, currentDepth) > MaxEditableDepth)
        {
            throw new InvalidOperationException($"编辑器最多支持 {MaxEditableDepth} 层嵌套。可通过运行流程执行更深层结构，但当前编辑器不会继续保存超过限制的嵌套步骤。");
        }
    }

    private static int GetMaxDepth(AutomationStep step, int currentDepth)
    {
        var maxDepth = currentDepth;
        foreach (var child in step.WhenMatched
                     .Concat(step.WhenNotMatched)
                     .Concat(step.LoopSteps)
                     .Concat(step.DefaultSteps)
                     .Concat(step.OcrBranches.SelectMany(branch => branch.Steps)))
        {
            maxDepth = Math.Max(maxDepth, GetMaxDepth(child, currentDepth + 1));
        }

        return maxDepth;
    }

    private static int ParseOrDefault(string? value, int defaultValue = 0)
    {
        return int.TryParse(value, out var parsed) ? parsed : defaultValue;
    }

    private AutomationStepKind GetSelectedStepKind()
    {
        return AutomationDisplayNames.ToStepKind(_stepKindPicker.SelectedItem as string);
    }

    private TextMatchMode GetSelectedMatchMode()
    {
        return AutomationDisplayNames.ToMatchMode(_matchModePicker.SelectedItem as string);
    }

    private TextRecognitionMode GetSelectedRecognitionMode()
    {
        return AutomationDisplayNames.ToRecognitionMode(_textRecognitionModePicker.SelectedItem as string);
    }

    private void RefreshRecognitionModePicker(AutomationStepKind? kindOverride = null, TextRecognitionMode? preferredMode = null)
    {
        var kind = kindOverride ?? GetSelectedStepKind();
        var options = (kind == AutomationStepKind.OcrBranchSwitch
                ? OcrOnlyRecognitionModeDisplayNames
                : AutomationDisplayNames.RecognitionModeDisplayNames)
            .ToList();
        var selectedName = preferredMode.HasValue
            ? AutomationDisplayNames.ToDisplayName(preferredMode.Value)
            : _textRecognitionModePicker.SelectedItem as string;

        _textRecognitionModePicker.ItemsSource = options;
        if (options.Count == 0)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(selectedName) || !options.Contains(selectedName))
        {
            selectedName = options[0];
        }

        SetPickerValue(_textRecognitionModePicker, selectedName);
    }

    private bool IsOcrMatchedBranchActive()
    {
        var owner = GetSelectedBranchOwner();
        return owner?.Kind == AutomationStepKind.OcrBranchSwitch && _activeBranchTarget == BranchTarget.OcrCase;
    }

    private void RefreshTapEditorState()
    {
        var useLastOcrMatchPoint = _useLastOcrMatchPointSwitch.IsToggled;
        _tapModeLabel.Text = useLastOcrMatchPoint
            ? "点击命中（使用上一次 OCR 命中中心点）"
            : "点击坐标（屏幕坐标）";
        _tapCoordinateGrid.IsVisible = !useLastOcrMatchPoint;
    }

    private ToneKind GetSelectedToneKind()
    {
        return AutomationDisplayNames.ToToneKind(_toneKindPicker.SelectedItem as string);
    }

    private VibrationPattern GetSelectedVibrationPattern()
    {
        return AutomationDisplayNames.ToVibrationPattern(_vibrationPatternPicker.SelectedItem as string);
    }

    private SystemKeyKind GetSelectedSystemKeyKind()
    {
        return AutomationDisplayNames.ToSystemKeyKind(_systemKeyKindPicker.SelectedItem as string);
    }

    private static void SetPickerValue(Picker picker, string value)
    {
        if (picker.ItemsSource is not IEnumerable<string> items)
        {
            return;
        }

        var index = items.ToList().FindIndex(item => item == value);
        if (index >= 0)
        {
            picker.SelectedIndex = index;
        }
    }

    private sealed class StepDisplayItem(int index, AutomationStep step, string summary) : INotifyPropertyChanged
    {
        private bool _isSelected;

        public int Index { get; } = index;
        public AutomationStep Step { get; } = step;
        public string Summary { get; } = summary;
        public string Number { get; } = (index + 1).ToString();
        public string Name { get; } = step.Name;
        public string Detail { get; } = BuildStepDetail(step);
        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected == value)
                {
                    return;
                }

                _isSelected = value;
                OnPropertyChanged();
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        public override string ToString() => $"{Index + 1}. {Summary}";
    }

    private enum BranchTarget
    {
        Matched,
        NotMatched,
        OcrDefault,
        OcrCase
    }
}
