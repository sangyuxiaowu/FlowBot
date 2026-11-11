using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Util;
using Android.Views;
using Android.Widget;
using FlowBot.Core;
using Color = Android.Graphics.Color;
using Orientation = Android.Widget.Orientation;
using ImageButton = Android.Widget.ImageButton;
using View = Android.Views.View;

namespace FlowBot.App;

public static class FlowBotFloatingMenu
{
    private static readonly Handler MainHandler = new(Looper.MainLooper!);
    private static readonly object SyncRoot = new();
    private static bool _retryScheduled;
    private const float MenuTextSizeSp = 12f;

    private static IWindowManager? _windowManager;
    private static ViewGroup? _activityHostView;
    private static FrameLayout? _rootView;
    private static LinearLayout? _menuListView;
    private static ImageButton? _fabView;
    private static WindowManagerLayoutParams? _layoutParams;
    private static bool _isExpanded;

    public static bool IsVisible => _rootView is not null;

    public static string? LastErrorMessage { get; private set; }

    public static void EnsureVisible()
    {
        MainHandler.Post(() =>
        {
            var context = Android.App.Application.Context;
            if (!FloatingButtonSettings.IsEnabled || !FlowBotOverlay.HasPermission(context))
            {
                HideInternal();
                return;
            }

            EnsureInternal(context);
            RefreshInternal();
        });
    }

    public static void Hide()
    {
        MainHandler.Post(HideInternal);
    }

    public static void Refresh()
    {
        MainHandler.Post(() =>
        {
            if (_rootView is null)
            {
                if (FloatingButtonSettings.IsEnabled)
                {
                    EnsureVisible();
                }

                return;
            }

            RefreshInternal();
        });
    }

    private static void EnsureInternal(Context context)
    {
        lock (SyncRoot)
        {
            if (_rootView is not null)
            {
                return;
            }

            var currentActivity = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity;
            _windowManager = currentActivity?.WindowManager
                ?? currentActivity?.GetSystemService(Context.WindowService) as IWindowManager
                ?? context.GetSystemService(Context.WindowService) as IWindowManager;
            if (_windowManager is null)
            {
                LastErrorMessage = currentActivity is null
                    ? "当前页面尚未就绪，正在等待悬浮按钮初始化。"
                    : "无法获取系统窗口管理器。";
                ScheduleRetry();
                return;
            }

            _retryScheduled = false;

            var density = context.Resources?.DisplayMetrics?.Density ?? 1f;
            var fabSize = Dp(42, density);
            var bottomMargin = Dp(32, density) + GetNavigationBarHeight(context);
            var rightMargin = Dp(18, density);

            var layoutParams = new WindowManagerLayoutParams(
                ViewGroup.LayoutParams.WrapContent,
                ViewGroup.LayoutParams.WrapContent,
                OperatingSystem.IsAndroidVersionAtLeast(26) ? WindowManagerTypes.ApplicationOverlay : WindowManagerTypes.Phone,
                WindowManagerFlags.NotFocusable | WindowManagerFlags.LayoutInScreen,
                Format.Translucent)
            {
                Gravity = GravityFlags.Bottom | GravityFlags.End,
                X = rightMargin,
                Y = bottomMargin
            };

            var rootView = BuildRootView(context, fabSize);
            rootView.SetPadding(0, 0, 0, 0);
            if (OperatingSystem.IsAndroidVersionAtLeast(21))
            {
                rootView.Elevation = Dp(24, density);
            }

            if (TryAttachSystemOverlay(rootView, layoutParams))
            {
                _rootView = rootView;
                _layoutParams = layoutParams;
                _activityHostView = null;
                LastErrorMessage = null;
                return;
            }

            if (TryAttachActivityOverlay(rootView, rightMargin, bottomMargin))
            {
                _rootView = rootView;
                _layoutParams = null;
                LastErrorMessage = "系统级悬浮窗添加失败，已回退为应用内悬浮按钮。";
                Toast.MakeText(context, LastErrorMessage, ToastLength.Short)?.Show();
                return;
            }

            LastErrorMessage ??= "悬浮按钮添加失败。";
            Toast.MakeText(context, LastErrorMessage, ToastLength.Short)?.Show();
        }
    }

    private static void ScheduleRetry()
    {
        if (_retryScheduled)
        {
            return;
        }

        _retryScheduled = true;
        MainHandler.PostDelayed(() =>
        {
            _retryScheduled = false;
            if (FloatingButtonSettings.IsEnabled && _rootView is null)
            {
                EnsureVisible();
            }
        }, 600);
    }

    private static bool TryAttachSystemOverlay(FrameLayout rootView, WindowManagerLayoutParams layoutParams)
    {
        try
        {
            _windowManager?.AddView(rootView, layoutParams);
            return true;
        }
        catch (Exception ex)
        {
            LastErrorMessage = $"系统级悬浮窗显示失败：{ex.Message}";
            return false;
        }
    }

    private static bool TryAttachActivityOverlay(FrameLayout rootView, int rightMargin, int bottomMargin)
    {
        var host = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity?.Window?.DecorView as ViewGroup;
        if (host is null)
        {
            LastErrorMessage ??= "当前页面不可用，无法回退显示应用内悬浮按钮。";
            return false;
        }

        try
        {
            var layoutParams = new FrameLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
            {
                Gravity = GravityFlags.Bottom | GravityFlags.End,
                RightMargin = rightMargin,
                BottomMargin = bottomMargin
            };
            host.AddView(rootView, layoutParams);
            _activityHostView = host;
            return true;
        }
        catch (Exception ex)
        {
            LastErrorMessage ??= $"应用内悬浮按钮显示失败：{ex.Message}";
            return false;
        }
    }

    private static FrameLayout BuildRootView(Context context, int fabSize)
    {
        var density = context.Resources?.DisplayMetrics?.Density ?? 1f;

        var root = new FrameLayout(context)
        {
            LayoutParameters = new ViewGroup.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
        };

        var stack = new LinearLayout(context)
        {
            Orientation = Orientation.Vertical
        };
        stack.SetGravity(GravityFlags.Right);
        stack.SetPadding(0, Dp(6, density), 0, 0);

        _menuListView = new LinearLayout(context)
        {
            Orientation = Orientation.Vertical,
            Visibility = ViewStates.Gone
        };
        _menuListView.SetGravity(GravityFlags.Right);

        _fabView = new ImageButton(context);
        _fabView.Background = BuildIdleFabBackground();
        _fabView.SetScaleType(ImageView.ScaleType.CenterInside);
        _fabView.SetPadding(0, 0, 0, 0);
        _fabView.Click += (_, _) => OnFabClicked(context);

        var fabParams = new LinearLayout.LayoutParams(fabSize, fabSize)
        {
            Gravity = GravityFlags.Right
        };

        stack.AddView(_menuListView);
        stack.AddView(_fabView, fabParams);
        root.AddView(stack);
        return root;
    }

    private static async void OnFabClicked(Context context)
    {
        var state = FlowExecutionCoordinator.Instance.GetState();
        if (state.IsRunning)
        {
            if (FlowExecutionCoordinator.Instance.CancelCurrent())
            {
                if (!ExecutionToastSettings.DisableExecutionToasts)
                {
                    Toast.MakeText(context, "已发送急停请求", ToastLength.Short)?.Show();
                }
            }

            CollapseMenu();
            RefreshInternal();
            return;
        }

        var plans = FlowExecutionCoordinator.Instance.GetQuickLaunchPlans(2);
        if (plans.Count == 1)
        {
            var startResult = FlowExecutionCoordinator.Instance.Start(plans[0]);
            if (!startResult.Started)
            {
                if (!ExecutionToastSettings.DisableExecutionToasts)
                {
                    Toast.MakeText(context, startResult.Message, ToastLength.Short)?.Show();
                }
                RefreshInternal();
                return;
            }

            CollapseMenu();
            RefreshInternal();
            try
            {
                var result = startResult.Completion is null ? null : await startResult.Completion;
                if (result is not null)
                {
                    var summary = result.Messages.Count > 0 ? result.Messages[^1] : (result.Succeeded ? "流程执行完成。" : "流程执行失败。");
                    if (!ExecutionToastSettings.DisableExecutionToasts)
                    {
                        Toast.MakeText(context, summary, ToastLength.Short)?.Show();
                    }
                }
            }
            catch (Exception ex)
            {
                if (!ExecutionToastSettings.DisableExecutionToasts)
                {
                    Toast.MakeText(context, ex.Message, ToastLength.Short)?.Show();
                }
            }

            return;
        }

        _isExpanded = !_isExpanded;
        RefreshInternal();
    }

    private static void RefreshInternal()
    {
        if (_rootView is null || _fabView is null || _menuListView is null)
        {
            return;
        }

        var state = FlowExecutionCoordinator.Instance.GetState();
        if (state.IsRunning)
        {
            _isExpanded = false;
            _fabView.Background = BuildRunningFabBackground();
            _fabView.SetImageResource(Android.Resource.Drawable.IcMenuCloseClearCancel);
            _fabView.ContentDescription = "急停当前流程";
            _menuListView.Visibility = ViewStates.Gone;
            _menuListView.RemoveAllViews();
            UpdateOverlayBounds();
            return;
        }

        _fabView.Background = _isExpanded ? BuildExpandedFabBackground() : BuildIdleFabBackground();
        _fabView.SetImageResource(_isExpanded ? Android.Resource.Drawable.IcMenuCloseClearCancel : 0);
        _fabView.ContentDescription = _isExpanded ? "收起流程菜单" : "展开流程菜单";

        if (!_isExpanded)
        {
            _menuListView.Visibility = ViewStates.Gone;
            _menuListView.RemoveAllViews();
            UpdateOverlayBounds();
            return;
        }

        BindQuickLaunchItems(Android.App.Application.Context, _menuListView);
        _menuListView.Visibility = ViewStates.Visible;
        UpdateOverlayBounds();
    }

    private static void UpdateOverlayBounds()
    {
        if (_rootView is null)
        {
            return;
        }

        var widthSpec = View.MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Unspecified);
        var heightSpec = View.MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Unspecified);
        _rootView.Measure(widthSpec, heightSpec);

        var measuredWidth = Math.Max(1, _rootView.MeasuredWidth);
        var measuredHeight = Math.Max(1, _rootView.MeasuredHeight);

        if (_layoutParams is not null && _windowManager is not null)
        {
            _layoutParams.Width = measuredWidth;
            _layoutParams.Height = measuredHeight;
            try
            {
                _windowManager.UpdateViewLayout(_rootView, _layoutParams);
            }
            catch
            {
            }

            return;
        }

        if (_rootView.LayoutParameters is FrameLayout.LayoutParams frameLayoutParams)
        {
            frameLayoutParams.Width = measuredWidth;
            frameLayoutParams.Height = measuredHeight;
            _rootView.LayoutParameters = frameLayoutParams;
        }

        _rootView.RequestLayout();
    }

    private static void BindQuickLaunchItems(Context context, LinearLayout container)
    {
        container.RemoveAllViews();
        var density = context.Resources?.DisplayMetrics?.Density ?? 1f;
        var plans = FlowExecutionCoordinator.Instance.GetQuickLaunchPlans();
        var builtItems = new List<(View View, LinearLayout.LayoutParams LayoutParams, int Width)>();
        var maxItemWidth = 0;
        foreach (var plan in plans)
        {
            var builtItem = BuildMenuItem(context, plan, density);
            builtItems.Add(builtItem);
            maxItemWidth = Math.Max(maxItemWidth, builtItem.Width);
        }

        var containerLayoutParams = container.LayoutParameters as LinearLayout.LayoutParams
            ?? new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent);
        containerLayoutParams.Width = maxItemWidth;
        container.LayoutParameters = containerLayoutParams;
        container.SetMinimumWidth(maxItemWidth);

        foreach (var builtItem in builtItems)
        {
            container.AddView(builtItem.View, builtItem.LayoutParams);
        }
    }

    private static (View View, LinearLayout.LayoutParams LayoutParams, int Width) BuildMenuItem(Context context, AutomationPlan plan, float density)
    {
        var horizontalPadding = Dp(14, density);
        var verticalPadding = Dp(8, density);

        var measuredTextView = new TextView(context)
        {
            Text = plan.Name
        };
        measuredTextView.SetTextSize(ComplexUnitType.Sp, MenuTextSizeSp);
        measuredTextView.SetMaxLines(1);
        measuredTextView.SetSingleLine(true);
        measuredTextView.SetIncludeFontPadding(false);
        measuredTextView.Measure(
            View.MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Unspecified),
            View.MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Unspecified));

        var measuredTextWidth = Math.Max(1, measuredTextView.MeasuredWidth);
        var contentWidth = measuredTextWidth + (horizontalPadding * 2);
        var maxWidth = Math.Max(Dp(96, density), (context.Resources?.DisplayMetrics?.WidthPixels ?? contentWidth) - Dp(88, density));
        var itemWidth = Math.Min(Math.Max(Dp(48, density), contentWidth), maxWidth);

        var row = new FrameLayout(context)
        {
            Background = BuildMenuItemBackground()
        };
        row.SetMinimumWidth(itemWidth);
        row.SetPadding(horizontalPadding, verticalPadding, horizontalPadding, verticalPadding);

        var label = new TextView(context)
        {
            Text = plan.Name,
            Gravity = GravityFlags.CenterVertical | GravityFlags.Left
        };
        label.SetTextSize(ComplexUnitType.Sp, MenuTextSizeSp);
        label.SetMaxLines(1);
        label.SetSingleLine(true);
        label.SetIncludeFontPadding(false);
        label.SetTextColor(Color.Argb(255, 78, 82, 107));

        row.AddView(label, new FrameLayout.LayoutParams(itemWidth - (horizontalPadding * 2), ViewGroup.LayoutParams.WrapContent)
        {
            Gravity = GravityFlags.CenterVertical | GravityFlags.Left
        });

        var layoutParams = new LinearLayout.LayoutParams(itemWidth, ViewGroup.LayoutParams.WrapContent)
        {
            BottomMargin = Dp(8, density),
            Gravity = GravityFlags.Right
        };

        row.Click += async (_, _) =>
        {
            var startResult = FlowExecutionCoordinator.Instance.Start(plan);
            if (!startResult.Started)
            {
                if (!ExecutionToastSettings.DisableExecutionToasts)
                {
                    Toast.MakeText(context, startResult.Message, ToastLength.Short)?.Show();
                }
                RefreshInternal();
                return;
            }

            CollapseMenu();
            RefreshInternal();
            try
            {
                var result = startResult.Completion is null ? null : await startResult.Completion;
                if (result is not null)
                {
                    var summary = result.Messages.Count > 0 ? result.Messages[^1] : (result.Succeeded ? "流程执行完成。" : "流程执行失败。");
                    if (!ExecutionToastSettings.DisableExecutionToasts)
                    {
                        Toast.MakeText(context, summary, ToastLength.Short)?.Show();
                    }
                }
            }
            catch (Exception ex)
            {
                if (!ExecutionToastSettings.DisableExecutionToasts)
                {
                    Toast.MakeText(context, ex.Message, ToastLength.Short)?.Show();
                }
            }
        };

        return (row, layoutParams, itemWidth);
    }

    private static void CollapseMenu()
    {
        _isExpanded = false;
    }

    private static void HideInternal()
    {
        lock (SyncRoot)
        {
            if (_rootView is null)
            {
                return;
            }

            try
            {
                if (_activityHostView is not null)
                {
                    _activityHostView.RemoveView(_rootView);
                }
                else if (_windowManager is not null)
                {
                    _windowManager.RemoveView(_rootView);
                }
            }
            catch
            {
            }

            _activityHostView = null;
            _menuListView = null;
            _fabView = null;
            _layoutParams = null;
            _rootView = null;
            _windowManager = null;
            _isExpanded = false;
        }
    }

    private static Drawable BuildIdleFabBackground()
    {
        return BuildConcentricFabDrawable(
            Color.Argb(148, 104, 108, 132),
            Color.Argb(210, 242, 244, 252),
            Color.Argb(235, 116, 121, 148));
    }

    private static Drawable BuildExpandedFabBackground()
    {
        return BuildConcentricFabDrawable(
            Color.Argb(170, 104, 108, 132),
            Color.Argb(210, 238, 240, 249),
            Color.Argb(240, 86, 90, 112));
    }

    private static Drawable BuildRunningFabBackground()
    {
        return BuildConcentricFabDrawable(
            Color.Argb(188, 194, 62, 62),
            Color.Argb(225, 255, 230, 230),
            Color.Argb(245, 211, 72, 72));
    }

    private static Drawable BuildConcentricFabDrawable(Color outerColor, Color innerColor, Color strokeColor)
    {
        var outer = new GradientDrawable();
        outer.SetShape(ShapeType.Oval);
        outer.SetColor(outerColor);
        outer.SetStroke(1, Color.Argb(52, 255, 255, 255));

        var inner = new GradientDrawable();
        inner.SetShape(ShapeType.Oval);
        inner.SetColor(innerColor);
        inner.SetStroke(1, strokeColor);

        var layers = new LayerDrawable([outer, inner]);
        layers.SetLayerInset(1, 11, 11, 11, 11);
        return layers;
    }

    private static Drawable BuildMenuItemBackground()
    {
        var drawable = new GradientDrawable();
        drawable.SetShape(ShapeType.Rectangle);
        drawable.SetColor(Color.Argb(192, 235, 237, 248));
        drawable.SetCornerRadius(14f);
        drawable.SetStroke(1, Color.Argb(42, 78, 82, 107));
        return drawable;
    }

    private static int GetNavigationBarHeight(Context context)
    {
        var resourceId = context.Resources?.GetIdentifier("navigation_bar_height", "dimen", "android") ?? 0;
        return resourceId > 0 ? context.Resources!.GetDimensionPixelSize(resourceId) : 0;
    }

    private static int Dp(int value, float density)
    {
        return (int)TypedValue.ApplyDimension(ComplexUnitType.Dip, value, new DisplayMetrics { Density = density });
    }
}