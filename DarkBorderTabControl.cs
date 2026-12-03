
using System.Drawing;
using System.Windows.Forms;

namespace CloseAllApps;

internal sealed class DarkBorderTabControl : TabControl
{
    public Color BorderColor { get; set; } =
        SystemColors.ControlDark;

    protected override void WndProc(ref Message m)
    {
        const int WM_PAINT = 0x000F;

        base.WndProc(ref m);

        if (m.Msg != WM_PAINT || !IsHandleCreated)
            return;

        if (FindForm() is not ExclusionsForm form ||
            form.Tag is not string theme ||
            (theme != AppTheme.Dark &&
             theme != AppTheme.Dracula))
            return;

        Rectangle r = DisplayRectangle;

        // Le cadre extérieur est situé légèrement à l'extérieur
        // de la zone de contenu renvoyée par DisplayRectangle.
        r.Inflate(2, 2);

        using Graphics g = Graphics.FromHwnd(Handle);
        using Pen pen = new(BorderColor, 3);

        g.DrawRectangle(pen, r);
    }
}
