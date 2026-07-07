using FlowBot.Core;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics.Platform;

namespace FlowBot.App;

public readonly record struct ScreenshotPreviewPoint(double X, double Y);

public sealed record ScreenshotPreviewAnnotation(IReadOnlyList<ScreenshotPreviewPoint>? QuadPoints, ScreenshotPreviewPoint? TapPoint);

public partial class ScreenshotPreviewPage : ContentPage
{
    private const string HighlightPulseAnimationName = "HighlightPulse";

    private readonly string _imagePath;
    private readonly AutomationStep _step;
    private readonly string _detailText;
    private readonly ScreenshotPreviewAnnotation? _annotation;
    private Microsoft.Maui.Graphics.IImage? _imageInfo;

    public ScreenshotPreviewPage(string imagePath, AutomationStep step, string detailText, ScreenshotPreviewAnnotation? annotation = null)
    {
        InitializeComponent();
        SecondaryPageNavigation.Apply(this);
        _imagePath = imagePath;
        _step = step;
        _detailText = detailText;
        _annotation = annotation;
        PreviewImage.Source = ImageSource.FromFile(imagePath);
        TitleLabel.Text = step.Name;
        DetailLabel.Text = detailText;
        SizeChanged += (_, _) => UpdateOverlay();
        StageGrid.SizeChanged += (_, _) => UpdateOverlay();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _imageInfo ??= await LoadImageInfoAsync(_imagePath);
        UpdateOverlay();
        StartHighlightPulse();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        StopHighlightPulse();
    }

    private static async Task<Microsoft.Maui.Graphics.IImage?> LoadImageInfoAsync(string imagePath)
    {
        await using var stream = File.OpenRead(imagePath);
        return PlatformImage.FromStream(stream);
    }

    private void UpdateOverlay()
    {
        if (_imageInfo is null || StageGrid.Width <= 0 || StageGrid.Height <= 0)
        {
            return;
        }

        RegionOverlay.IsVisible = false;
        RegionPulseOverlay.IsVisible = false;
        QuadOverlay.IsVisible = false;
        QuadPulseOverlay.IsVisible = false;
        SwipeLine.IsVisible = false;
        StartDot.IsVisible = false;
        EndDot.IsVisible = false;

        var imageBounds = GetImageBounds(_imageInfo.Width, _imageInfo.Height, StageGrid.Width, StageGrid.Height, 6);
        switch (_step.Kind)
        {
            case AutomationStepKind.TextCondition:
            case AutomationStepKind.RepeatUntilText:
                ShowRegion(imageBounds, _step.Region);
                break;
            case AutomationStepKind.FindAndTap:
                if (HasExplicitRegion(_step.Region))
                {
                    ShowRegion(imageBounds, _step.Region);
                }

                if (_annotation?.QuadPoints is { Count: >= 4 } quadPoints)
                {
                    ShowQuad(imageBounds, quadPoints);
                }

                if (_annotation?.TapPoint is ScreenshotPreviewPoint tapPoint)
                {
                    ShowDot(StartDot, MapPoint(imageBounds, tapPoint.X, tapPoint.Y));
                }

                break;
            case AutomationStepKind.Tap:
                ShowDot(StartDot, MapPoint(imageBounds, _step.X, _step.Y));
                break;
            case AutomationStepKind.Swipe:
                ShowSwipe(imageBounds, _step.StartX, _step.StartY, _step.EndX, _step.EndY);
                break;
        }
    }

    private void ShowRegion(Rect imageBounds, ScreenRegion region)
    {
        var scaleX = imageBounds.Width / Math.Max(1, _imageInfo!.Width);
        var scaleY = imageBounds.Height / Math.Max(1, _imageInfo.Height);
        RegionOverlay.HorizontalOptions = LayoutOptions.Start;
        RegionOverlay.VerticalOptions = LayoutOptions.Start;
        RegionOverlay.WidthRequest = Math.Max(2, region.Width * scaleX);
        RegionOverlay.HeightRequest = Math.Max(2, region.Height * scaleY);
        RegionOverlay.TranslationX = imageBounds.X + (region.Left * scaleX);
        RegionOverlay.TranslationY = imageBounds.Y + (region.Top * scaleY);
        RegionPulseOverlay.HorizontalOptions = LayoutOptions.Start;
        RegionPulseOverlay.VerticalOptions = LayoutOptions.Start;
        RegionPulseOverlay.WidthRequest = RegionOverlay.WidthRequest + 4;
        RegionPulseOverlay.HeightRequest = RegionOverlay.HeightRequest + 4;
        RegionPulseOverlay.TranslationX = RegionOverlay.TranslationX - 2;
        RegionPulseOverlay.TranslationY = RegionOverlay.TranslationY - 2;
        RegionPulseOverlay.IsVisible = true;
        RegionOverlay.IsVisible = true;
    }

    private void ShowSwipe(Rect imageBounds, int startX, int startY, int endX, int endY)
    {
        var start = MapPoint(imageBounds, startX, startY);
        var end = MapPoint(imageBounds, endX, endY);
        ShowDot(StartDot, start);
        ShowDot(EndDot, end);

        var length = Math.Sqrt(Math.Pow(end.X - start.X, 2) + Math.Pow(end.Y - start.Y, 2));
        SwipeLine.HorizontalOptions = LayoutOptions.Start;
        SwipeLine.VerticalOptions = LayoutOptions.Start;
        SwipeLine.WidthRequest = length;
        SwipeLine.TranslationX = start.X;
        SwipeLine.TranslationY = start.Y - 3;
        SwipeLine.Rotation = Math.Atan2(end.Y - start.Y, end.X - start.X) * 180 / Math.PI;
        SwipeLine.IsVisible = true;
    }

    private void ShowQuad(Rect imageBounds, IReadOnlyList<ScreenshotPreviewPoint> points)
    {
        var mappedPoints = points
            .Select(point => MapPoint(imageBounds, point.X, point.Y))
            .ToArray();
        QuadOverlay.Points = CreatePointCollection(mappedPoints);
        QuadPulseOverlay.Points = CreatePointCollection(mappedPoints);
        QuadPulseOverlay.IsVisible = true;
        QuadOverlay.IsVisible = true;
    }

    private void StartHighlightPulse()
    {
        StopHighlightPulse();
        var animation = new Animation(progress =>
        {
            var opacity = 0.35 + (0.65 * progress);
            var scale = 0.98 + (0.04 * progress);

            foreach (var view in GetVisibleHighlightViews())
            {
                view.Opacity = opacity;
                view.Scale = scale;
            }
        }, 0, 1, Easing.CubicInOut);

        animation.Commit(this, HighlightPulseAnimationName, 16, 720, Easing.CubicInOut, null, () => true);
    }

    private void StopHighlightPulse()
    {
        this.AbortAnimation(HighlightPulseAnimationName);
        foreach (var view in new View[] { RegionPulseOverlay, RegionOverlay, QuadPulseOverlay, QuadOverlay, SwipeLine, StartDot, EndDot })
        {
            view.Opacity = 1;
            view.Scale = 1;
        }
    }

    private IEnumerable<View> GetVisibleHighlightViews()
    {
        foreach (var view in new View[] { RegionPulseOverlay, RegionOverlay, QuadPulseOverlay, QuadOverlay, SwipeLine, StartDot, EndDot })
        {
            if (view.IsVisible)
            {
                yield return view;
            }
        }
    }

    private void ShowDot(Border dot, Point point)
    {
        dot.HorizontalOptions = LayoutOptions.Start;
        dot.VerticalOptions = LayoutOptions.Start;
        dot.TranslationX = point.X - 11;
        dot.TranslationY = point.Y - 11;
        dot.IsVisible = true;
    }

    private Point MapPoint(Rect imageBounds, int x, int y)
    {
        var scaleX = imageBounds.Width / Math.Max(1, _imageInfo!.Width);
        var scaleY = imageBounds.Height / Math.Max(1, _imageInfo.Height);
        return new Point(imageBounds.X + (x * scaleX), imageBounds.Y + (y * scaleY));
    }

    private Point MapPoint(Rect imageBounds, double x, double y)
    {
        var scaleX = imageBounds.Width / Math.Max(1, _imageInfo!.Width);
        var scaleY = imageBounds.Height / Math.Max(1, _imageInfo.Height);
        return new Point(imageBounds.X + (x * scaleX), imageBounds.Y + (y * scaleY));
    }

    private static bool HasExplicitRegion(ScreenRegion region)
    {
        return region.Left != 0 || region.Top != 0 || region.Width != 0 || region.Height != 0;
    }

    private static PointCollection CreatePointCollection(IEnumerable<Point> points)
    {
        var collection = new PointCollection();
        foreach (var point in points)
        {
            collection.Add(point);
        }

        return collection;
    }

    private static Rect GetImageBounds(float imageWidth, float imageHeight, double viewWidth, double viewHeight, double padding)
    {
        var availableWidth = Math.Max(1, viewWidth - (padding * 2));
        var availableHeight = Math.Max(1, viewHeight - (padding * 2));
        var scale = Math.Min(availableWidth / imageWidth, availableHeight / imageHeight);
        var width = imageWidth * scale;
        var height = imageHeight * scale;
        return new Rect((viewWidth - width) / 2, (viewHeight - height) / 2, width, height);
    }
}
