namespace FlowBot.App;

internal static class IconFont
{
    public const string FontFamily = "IconFont";

    public const string Add = "\ue63c";
    public const string Run = "\uec61";
    public const string Back = "\ue6af";
    public const string Delete = "\ue6cd";
    public const string Hidden = "\ue600";
    public const string Visible = "\ue601";
    public const string Message = "\ue604";
    public const string Logs = "\ue613";
    public const string Settings = "\ue637";
    public const string Refresh = "\ue644";
    public const string Branch = "\ue632";
    public const string Favorite = "\ue602";
    public const string Menu = "\ue61b";
    public const string Edit = "\ue65d";
    public const string Import = "\ue645";
    public const string Copy = "\ue620";
    public const string Download = "\ue603";
    public const string About = "\ue65e";
    public const string WebService = "\ueb8e";

    public static FontImageSource Image(string glyph, Color color, double size = 24) => new()
    {
        Glyph = glyph,
        FontFamily = FontFamily,
        Color = color,
        Size = size
    };
}