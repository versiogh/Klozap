
using System.Drawing;

namespace CloseAllApps;

internal static class AppTheme
{
    public const string White = "White";
    public const string Light = "Light";
    public const string Dark = "Dark";
    public const string Dracula = "Dracula";
    
        //========== Dark ============

    public static readonly Color DarkBackColor =
        Color.FromArgb(39, 40, 34);       // #272822

    public static readonly Color DarkForeColor =
        Color.FromArgb(248, 248, 242);    // #F8F8F2
        
    public static readonly Color DarkProcessColor =
        Color.FromArgb(255, 167, 79);  // 

    public static readonly Color DarkWindowColor =
        Color.FromArgb(255, 255, 187);  // 

    public static readonly Color DarkGridBackColor =
        Color.FromArgb(48, 49, 43);       // #30312B

    public static readonly Color DarkSelectionBackColor =
        Color.FromArgb(73, 72, 62);       // #49483E

    public static readonly Color DarkBorderColor =
        Color.FromArgb(73, 72, 62);       // #49483E
        
        
        //========= Dracula ===========

    public static readonly Color DraculaBackColor =
        Color.FromArgb(40, 42, 54);       // #282A36
        
    public static readonly Color DraculaForeColor =
        Color.FromArgb(248, 248, 242);    // #F8F8F2

    public static readonly Color DraculaProcessColor =
        Color.FromArgb(129, 133, 158);       // #81859E

    public static readonly Color DraculaWindowColor =
        Color.FromArgb(153, 165, 196);     // #99A5C4

    public static readonly Color DraculaSelectionColor =
        Color.FromArgb(189, 147, 249);    // #BD93F9    

    public static readonly Color DraculaBorderColor =
        Color.FromArgb(68, 71, 90);       // #44475A
}
