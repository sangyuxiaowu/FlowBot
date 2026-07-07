using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Provider;
using Android.Views;
using Android.Views.Animations;
using Android.Widget;
using FlowBot.Core;
using Color = Android.Graphics.Color;
using View = Android.Views.View;

namespace FlowBot.App;

/// <summary>
/// 屏幕悬浮提示层：在单步测试时，于真实坐标处闪烁一个圆点或矩形框，
/// 直观地展示点击位置 / 滑动路径 / 文字识别区域。
/// </summary>
public static class FlowBotOverlay
{
    private static readonly Handler MainHandler = new(Looper.MainLooper!);
    private const int FlashDurationMs = 1600;
    private const int MinimumRegionSize = 96;

    public static bool HasPermission(Context context) =>
        !OperatingSystem.IsAndroidVersionAtLeast(23) || Settings.CanDrawOverlays(context);

    public static void RequestPermission(Context context)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(23) || Settings.CanDrawOverlays(context))
        {
            return;
        }

        var intent = new Intent(Settings.ActionManageOverlayPermission,
            Android.Net.Uri.Parse("package:" + context.PackageName));
        intent.AddFlags(ActivityFlags.NewTask);
        context.StartActivity(intent);
    }

    /// <summary>在 (x, y) 处闪烁一个圆点。</summary>
    public static void FlashDot(int x, int y)
    {
        const int size = 80;
        ShowOverlay(BuildDot(size), x - size / 2, y - size / 2, size, size);
    }

    /// <summary>沿滑动路径在起点与终点各闪烁一个圆点。</summary>
    public static void FlashSwipe(int startX, int startY, int endX, int endY)
    {
        FlashDot(startX, startY);
        FlashDot(endX, endY);
    }

    /// <summary>在指定区域闪烁一个矩形框。</summary>
    public static void FlashRegion(ScreenRegion region)
    {
        var width = Math.Max(MinimumRegionSize, region.Width);
        var height = Math.Max(MinimumRegionSize, region.Height);
        ShowOverlay(BuildRectangle("识别区域"), region.Left, region.Top, width, height);
    }

    private static void ShowOverlay(View view, int x, int y, int width, int height)
    {
        MainHandler.Post(() =>
        {
            var context = Android.App.Application.Context;
            if (HasPermission(context) && TryShowSystemOverlay(context, view, x, y, width, height))
            {
                return;
            }

            TryShowActivityOverlay(view, x, y, width, height);
        });
    }

    private static bool TryShowSystemOverlay(Context context, View view, int x, int y, int width, int height)
    {
        var windowManager = context.GetSystemService(Context.WindowService) as IWindowManager;
        if (windowManager is null)
        {
            return false;
        }

        var type = OperatingSystem.IsAndroidVersionAtLeast(26)
            ? WindowManagerTypes.ApplicationOverlay
            : WindowManagerTypes.Phone;

        var layoutParams = new WindowManagerLayoutParams(
            width,
            height,
            type,
            WindowManagerFlags.NotFocusable | WindowManagerFlags.NotTouchable | WindowManagerFlags.LayoutNoLimits,
            Format.Translucent)
        {
            Gravity = GravityFlags.Top | GravityFlags.Left,
            X = x,
            Y = y
        };

        try
        {
            windowManager.AddView(view, layoutParams);
        }
        catch
        {
            return false;
        }

        StartBlinkAndRemove(view, () => windowManager.RemoveView(view));
        return true;
    }

    private static bool TryShowActivityOverlay(View view, int x, int y, int width, int height)
    {
        if (Microsoft.Maui.ApplicationModel.Platform.CurrentActivity?.Window?.DecorView is not ViewGroup rootView)
        {
            return false;
        }

        var displayMetrics = rootView.Resources?.DisplayMetrics ?? Android.App.Application.Context.Resources?.DisplayMetrics;
        var availableWidth = rootView.Width > 0 ? rootView.Width : displayMetrics?.WidthPixels ?? width;
        var availableHeight = rootView.Height > 0 ? rootView.Height : displayMetrics?.HeightPixels ?? height;
        var left = ClampToVisibleEdge(x, width, availableWidth);
        var top = ClampToVisibleEdge(y, height, availableHeight);
        var layoutParams = new FrameLayout.LayoutParams(width, height)
        {
            Gravity = GravityFlags.Top | GravityFlags.Left,
            LeftMargin = left,
            TopMargin = top
        };

        try
        {
            rootView.AddView(view, layoutParams);
        }
        catch
        {
            return false;
        }

        StartBlinkAndRemove(view, () => rootView.RemoveView(view));
        return true;
    }

    private static int ClampToVisibleEdge(int value, int size, int availableSize)
    {
        var max = Math.Max(0, availableSize - size);
        return Math.Clamp(value, 0, max);
    }

    private static void StartBlinkAndRemove(View view, Action removeView)
    {
        var blink = new AlphaAnimation(1f, 0.15f)
        {
            Duration = 350,
            RepeatCount = 4,
            RepeatMode = RepeatMode.Reverse
        };
        view.StartAnimation(blink);

        MainHandler.PostDelayed(() =>
        {
            try
            {
                view.ClearAnimation();
                removeView();
            }
            catch
            {
                // 视图可能已被移除，忽略。
            }
        }, FlashDurationMs);
    }

    private static View BuildDot(int size)
    {
        var drawable = new GradientDrawable();
        drawable.SetShape(ShapeType.Oval);
        drawable.SetColor(Color.Argb(160, 244, 67, 54));
        drawable.SetStroke(6, Color.Argb(230, 255, 255, 255));

        return new View(Android.App.Application.Context)
        {
            Background = drawable,
            LayoutParameters = new ViewGroup.LayoutParams(size, size)
        };
    }

    private static View BuildRectangle(string label)
    {
        var drawable = new GradientDrawable();
        drawable.SetShape(ShapeType.Rectangle);
        drawable.SetColor(Color.Argb(72, 255, 193, 7));
        drawable.SetStroke(10, Color.Argb(255, 255, 87, 34));
        drawable.SetCornerRadius(12);

        var container = new FrameLayout(Android.App.Application.Context)
        {
            Background = drawable
        };
        var textView = new TextView(Android.App.Application.Context)
        {
            Text = label,
            TextSize = 14,
            Gravity = GravityFlags.Center,
            TextAlignment = Android.Views.TextAlignment.Center,
            Background = new ColorDrawable(Color.Argb(210, 255, 87, 34))
        };
        textView.SetTextColor(Color.White);
        textView.SetPadding(12, 6, 12, 6);

        var textParams = new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.WrapContent,
            ViewGroup.LayoutParams.WrapContent,
            GravityFlags.Center);
        container.AddView(textView, textParams);

        return container;
    }
}
