using System.Drawing;
using System.Windows.Forms;

namespace CloseAllApps;

internal static class AppTheme
{
    public const string White = "White";
    public const string Light = "Light";
    public const string Dark = "Dark";
    public const string Dracula = "Dracula";
    public const string CustomPrefix = "Custom:";

    // Palette centrale : les rôles visuels sont définis ici afin que les thèmes
    // intégrés et les futurs thèmes personnalisés utilisent la même structure.
    public sealed class Palette
    {
        public Color FormBackColor { get; init; }
        public Color ForeColor { get; init; }
        public Color GridBackColor { get; init; }
        public Color RowBackColor { get; init; }
        public Color WindowTextColor { get; init; }
        public Color ProcessTextColor { get; init; }
        public Color SelectionBackColor { get; init; }
        public Color SelectionForeColor { get; init; }
        public Color HeaderBackColor { get; init; }
        public Color HeaderForeColor { get; init; }
        public Color HeaderSelectionBackColor { get; init; }
        public Color HeaderSelectionForeColor { get; init; }
        public Color BorderColor { get; init; }
        public bool UseSystemHeaderVisualStyles { get; init; }
        public bool IsDark { get; init; }
    }

    private static readonly Palette WhitePalette = new()
    {
        FormBackColor = SystemColors.Control,
        ForeColor = SystemColors.ControlText,
        GridBackColor = SystemColors.Window,
        RowBackColor = SystemColors.Window,
        WindowTextColor = SystemColors.WindowText,
        ProcessTextColor = SystemColors.WindowText,
        SelectionBackColor = SystemColors.Highlight,
        SelectionForeColor = SystemColors.HighlightText,
        HeaderBackColor = SystemColors.Control,
        HeaderForeColor = SystemColors.ControlText,
        HeaderSelectionBackColor = SystemColors.Highlight,
        HeaderSelectionForeColor = SystemColors.HighlightText,
        BorderColor = SystemColors.ControlLight,
        UseSystemHeaderVisualStyles = true
    };

    private static readonly Palette LightPalette = new()
    {
        FormBackColor = Color.FromArgb(225, 225, 225),
        ForeColor = SystemColors.ControlText,
        GridBackColor = Color.FromArgb(235, 235, 235),
        RowBackColor = Color.FromArgb(227, 227, 227),
        WindowTextColor = SystemColors.ControlText,
        ProcessTextColor = SystemColors.ControlText,
        SelectionBackColor = Color.FromArgb(188, 220, 244),
        SelectionForeColor = SystemColors.ControlText,
        HeaderBackColor = Color.FromArgb(225, 225, 225),
        HeaderForeColor = SystemColors.ControlText,
        HeaderSelectionBackColor = Color.FromArgb(121, 190, 250),
        HeaderSelectionForeColor = SystemColors.ControlText,
        BorderColor = SystemColors.ControlLight
    };

    private static readonly Palette DarkPalette = new()
    {
        FormBackColor = Color.FromArgb(39, 40, 34),       // #272822
        ForeColor = Color.FromArgb(248, 248, 242),        // #F8F8F2
        GridBackColor = Color.FromArgb(39, 40, 34),       // #272822
        RowBackColor = Color.FromArgb(48, 49, 43),        // #30312B
        WindowTextColor = Color.FromArgb(255, 255, 187),
        ProcessTextColor = Color.FromArgb(255, 167, 79),
        SelectionBackColor = Color.FromArgb(73, 72, 62),  // #49483E
        SelectionForeColor = Color.FromArgb(248, 248, 242),
        HeaderBackColor = Color.FromArgb(39, 40, 34),
        HeaderForeColor = Color.FromArgb(248, 248, 242),
        HeaderSelectionBackColor = Color.FromArgb(39, 40, 34),
        HeaderSelectionForeColor = Color.FromArgb(248, 248, 242),
        BorderColor = Color.FromArgb(73, 72, 62),         // #49483E
        IsDark = true
    };

    private static readonly Palette DraculaPalette = new()
    {
        FormBackColor = Color.FromArgb(40, 42, 54),       // #282A36
        ForeColor = Color.FromArgb(248, 248, 242),        // #F8F8F2
        GridBackColor = Color.FromArgb(40, 42, 54),
        RowBackColor = Color.FromArgb(40, 42, 54),
        WindowTextColor = Color.FromArgb(153, 165, 196),  // #99A5C4
        ProcessTextColor = Color.FromArgb(129, 133, 158), // #81859E
        SelectionBackColor = Color.FromArgb(189, 147, 249), // #BD93F9
        SelectionForeColor = Color.FromArgb(40, 42, 54),
        HeaderBackColor = Color.FromArgb(40, 42, 54),
        HeaderForeColor = Color.FromArgb(248, 248, 242),
        HeaderSelectionBackColor = Color.FromArgb(40, 42, 54),
        HeaderSelectionForeColor = Color.FromArgb(248, 248, 242),
        BorderColor = Color.FromArgb(68, 71, 90),        // #44475A
        IsDark = true
    };

    public static Palette GetPalette(string? theme, AppSettings? settings = null)
    {
        if (!string.IsNullOrEmpty(theme) &&
            theme.StartsWith(CustomPrefix, System.StringComparison.Ordinal) &&
            settings != null)
        {
            string id = theme.Substring(CustomPrefix.Length);
            if (settings.CustomPalettes.TryGetValue(id, out CustomPaletteSettings? custom))
            {
                return new Palette
                {
                    FormBackColor = Color.FromArgb(custom.FormBackColor),
                    ForeColor = Color.FromArgb(custom.ForeColor),
                    GridBackColor = Color.FromArgb(custom.GridBackColor),
                    RowBackColor = Color.FromArgb(custom.RowBackColor),
                    WindowTextColor = Color.FromArgb(custom.WindowTextColor),
                    ProcessTextColor = Color.FromArgb(custom.ProcessTextColor),
                    SelectionBackColor = Color.FromArgb(custom.SelectionBackColor),
                    SelectionForeColor = Color.FromArgb(custom.SelectionForeColor),
                    HeaderBackColor = Color.FromArgb(custom.HeaderBackColor),
                    HeaderForeColor = Color.FromArgb(custom.HeaderForeColor),
                    HeaderSelectionBackColor = Color.FromArgb(custom.HeaderSelectionBackColor),
                    HeaderSelectionForeColor = Color.FromArgb(custom.HeaderSelectionForeColor),
                    BorderColor = Color.FromArgb(custom.BorderColor),
                    UseSystemHeaderVisualStyles = false,
                    IsDark = IsDarkColor(Color.FromArgb(custom.FormBackColor))
                };
            }
        }

        return theme switch
        {
            White => WhitePalette,
            Dark => DarkPalette,
            Dracula => DraculaPalette,
            _ => LightPalette
        };
    }

    private static bool IsDarkColor(Color color) =>
        (0.299 * color.R + 0.587 * color.G + 0.114 * color.B) < 128;

    // Alias historiques conservés pendant la migration progressive des autres
    // fenêtres et contrôles vers la palette centrale.
    public static readonly Color DarkBackColor = Color.FromArgb(39, 40, 34);
    public static readonly Color DarkForeColor = Color.FromArgb(248, 248, 242);
    public static readonly Color DarkProcessColor = Color.FromArgb(255, 167, 79);
    public static readonly Color DarkWindowColor = Color.FromArgb(255, 255, 187);
    public static readonly Color DarkGridBackColor = Color.FromArgb(48, 49, 43);
    public static readonly Color DarkSelectionBackColor = Color.FromArgb(73, 72, 62);
    public static readonly Color DarkBorderColor = Color.FromArgb(73, 72, 62);

    public static readonly Color DraculaBackColor = Color.FromArgb(40, 42, 54);
    public static readonly Color DraculaForeColor = Color.FromArgb(248, 248, 242);
    public static readonly Color DraculaProcessColor = Color.FromArgb(129, 133, 158);
    public static readonly Color DraculaWindowColor = Color.FromArgb(153, 165, 196);
    public static readonly Color DraculaSelectionColor = Color.FromArgb(189, 147, 249);
    public static readonly Color DraculaBorderColor = Color.FromArgb(68, 71, 90);
}
