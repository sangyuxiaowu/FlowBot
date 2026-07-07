namespace FlowBot.App;

public sealed class AboutPage : ContentPage
{
    public AboutPage()
    {
        SecondaryPageNavigation.Apply(this);
        Title = "关于";
        this.SetAppThemeColor(BackgroundColorProperty, GetColor("PageBackground"), GetColor("PageBackgroundDark"));

        var display = DeviceDisplay.MainDisplayInfo;
        var version = AppInfo.Current.VersionString;
        var build = AppInfo.Current.BuildString;
        var density = display.Density;
        var pixelWidth = display.Width;
        var pixelHeight = display.Height;
        var dipWidth = pixelWidth / density;
        var dipHeight = pixelHeight / density;

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(20, 24, 20, 28),
                Spacing = 16,
                Children =
                {
                    new Image
                    {
                        Source = "appiconfg.png",
                        WidthRequest = 112,
                        HeightRequest = 112,
                        HorizontalOptions = LayoutOptions.Center
                    },
                    new Label
                    {
                        Text = AppInfo.Current.Name,
                        FontSize = 24,
                        FontAttributes = FontAttributes.Bold,
                        HorizontalTextAlignment = TextAlignment.Center,
                        TextColor = GetThemedTextPrimary()
                    },
                    CreateInfoRow("版本", $"{version} ({build})"),
                    CreateInfoRow("包名", AppInfo.Current.PackageName),
                    CreateInfoRow("设备", DeviceInfo.Current.Manufacturer + " " + DeviceInfo.Current.Model),
                    CreateInfoRow("系统", DeviceInfo.Current.Platform + " " + DeviceInfo.Current.VersionString),
                    CreateInfoRow("屏幕像素", $"{pixelWidth:0} x {pixelHeight:0}"),
                    CreateInfoRow("屏幕逻辑尺寸", $"{dipWidth:0} x {dipHeight:0} dp"),
                    CreateInfoRow("屏幕密度", density.ToString("0.##")),
                    CreateInfoRow("方向", display.Orientation.ToString())
                }
            }
        };
    }

    private static Grid CreateInfoRow(string label, string value)
    {
        var textSecondary = GetThemedTextSecondary();
        return new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(94) },
                new ColumnDefinition { Width = GridLength.Star }
            },
            ColumnSpacing = 12,
            Children =
            {
                new Label
                {
                    Text = label,
                    FontSize = 13,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = textSecondary,
                    VerticalTextAlignment = TextAlignment.Center
                },
                new Label
                {
                    Text = value,
                    FontSize = 14,
                    TextColor = GetThemedTextPrimary(),
                    LineBreakMode = LineBreakMode.WordWrap,
                    VerticalTextAlignment = TextAlignment.Center
                }.AssignGridColumn(1)
            }
        };
    }

    private static Color GetColor(string key) => (Color)Application.Current!.Resources[key];

    private static Color GetThemedTextPrimary() =>
        Application.Current?.RequestedTheme == AppTheme.Dark ? GetColor("TextPrimaryDarkTheme") : Color.FromArgb("#111827");

    private static Color GetThemedTextSecondary() =>
        Application.Current?.RequestedTheme == AppTheme.Dark ? GetColor("TextSecondaryDarkTheme") : GetColor("TextSecondary");
}

internal static class ViewGridExtensions
{
    public static T AssignGridColumn<T>(this T view, int column) where T : View
    {
        Grid.SetColumn(view, column);
        return view;
    }
}
