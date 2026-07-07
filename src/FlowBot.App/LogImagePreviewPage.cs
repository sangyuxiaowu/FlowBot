namespace FlowBot.App;

public sealed class LogImagePreviewPage : ContentPage
{
    public LogImagePreviewPage(string title, string imagePath)
    {
        Title = "识别截图";
        BackgroundColor = Colors.Black;

        var layout = new Grid
        {
            RowDefinitions =
            [
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Star)
            ]
        };

        layout.Children.Add(new VerticalStackLayout
        {
            Padding = new Thickness(18, 18, 18, 12),
            Spacing = 6,
            Children =
            {
                new Label
                {
                    Text = title,
                    FontSize = 16,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = Colors.White,
                    LineBreakMode = LineBreakMode.WordWrap
                },
                new Label
                {
                    Text = Path.GetFileName(imagePath),
                    FontSize = 12,
                    TextColor = Color.FromArgb("#C7D2FE")
                }
            }
        });

        var scrollView = new ScrollView
        {
            Content = new Image
            {
                Source = ImageSource.FromFile(imagePath),
                Aspect = Aspect.AspectFit,
                Margin = new Thickness(12)
            }
        };
        Grid.SetRow(scrollView, 1);
        layout.Children.Add(scrollView);

        Content = layout;
    }
}