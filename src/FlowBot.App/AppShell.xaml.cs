namespace FlowBot.App;

public partial class AppShell : Shell
{
    public AppShell()
    {
        InitializeComponent();
        Routing.RegisterRoute(nameof(FlowEditorPage), typeof(FlowEditorPage));
        Routing.RegisterRoute("ExecutionLogsPage", typeof(ExecutionLogsPage));
        Routing.RegisterRoute(nameof(SettingsPage), typeof(SettingsPage));
        Routing.RegisterRoute(nameof(AboutPage), typeof(AboutPage));
    }
}

internal static class SecondaryPageNavigation
{
    private static readonly Color BackButtonColor = Colors.White;

    public static void Apply(ContentPage page)
    {
        Shell.SetForegroundColor(page, BackButtonColor);
        Shell.SetBackButtonBehavior(page, new BackButtonBehavior
        {
            TextOverride = string.Empty,
            IconOverride = IconFont.Image(IconFont.Back, BackButtonColor, 24)
        });
    }
}
