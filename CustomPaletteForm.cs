using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CloseAllApps;

internal sealed class CustomPaletteForm : Form
{
    private readonly AppSettings settings;
    private readonly string currentTheme;
    private readonly TextBox nameBox = new() { Dock = DockStyle.Fill };
    private readonly Dictionary<string, Button> colorButtons = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> labels = new(StringComparer.Ordinal);
    private readonly FlowLayoutPanel colorList = new()
    {
        Dock = DockStyle.Fill,
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        AutoScroll = true,
        Padding = new Padding(5)
    };

    private static readonly (string Key, string LabelKey)[] Roles =
    {
        (nameof(CustomPaletteSettings.FormBackColor), "PaletteRoleForm"),
        (nameof(CustomPaletteSettings.ForeColor), "PaletteRoleText"),
        (nameof(CustomPaletteSettings.GridBackColor), "PaletteRoleGrid"),
        (nameof(CustomPaletteSettings.RowBackColor), "PaletteRoleRow"),
        (nameof(CustomPaletteSettings.WindowTextColor), "PaletteRoleWindowText"),
        (nameof(CustomPaletteSettings.ProcessTextColor), "PaletteRoleProcessText"),
        (nameof(CustomPaletteSettings.SelectionBackColor), "PaletteRoleSelectionBack"),
        (nameof(CustomPaletteSettings.SelectionForeColor), "PaletteRoleSelectionText"),
        (nameof(CustomPaletteSettings.HeaderBackColor), "PaletteRoleHeaderBack"),
        (nameof(CustomPaletteSettings.HeaderForeColor), "PaletteRoleHeaderText"),
        (nameof(CustomPaletteSettings.HeaderSelectionBackColor), "PaletteRoleHeaderSelectionBack"),
        (nameof(CustomPaletteSettings.HeaderSelectionForeColor), "PaletteRoleHeaderSelectionText"),
        (nameof(CustomPaletteSettings.BorderColor), "PaletteRoleBorder")
    };

    private readonly CustomPaletteSettings working;

    private delegate IntPtr ChooseColorHookProc(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NativeChooseColor
    {
        public int lStructSize;
        public IntPtr hwndOwner;
        public IntPtr hInstance;
        public uint rgbResult;
        public IntPtr lpCustColors;
        public uint Flags;
        public IntPtr lCustData;
        [MarshalAs(UnmanagedType.FunctionPtr)]
        public ChooseColorHookProc? lpfnHook;
        public IntPtr lpTemplateName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("comdlg32.dll", EntryPoint = "ChooseColorW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ChooseColor(ref NativeChooseColor chooseColor);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect rect);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

    private const uint CcFullOpen = 0x00000002;
    private const uint CcEnableHook = 0x00000010;
    private const uint CcAnyColor = 0x00000100;
    private const uint WmInitDialog = 0x0110;
    private const uint SwpNoSize = 0x0001;
    private static readonly IntPtr HwndTop = IntPtr.Zero;
    private static readonly IntPtr HwndTopMost = new(-1);

    public CustomPaletteForm(AppSettings settings, string currentTheme)
    {
        this.settings = settings;
        this.currentTheme = currentTheme;

        Text = AppStrings.Get("PaletteEditorTitle");
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        MaximizeBox = false;
        MinimumSize = new Size(430, 500);
        Size = new Size(470, 620);
        ShowInTaskbar = false;

        if (currentTheme.StartsWith(AppTheme.CustomPrefix, StringComparison.Ordinal) &&
            settings.CustomPalettes.TryGetValue(currentTheme.Substring(AppTheme.CustomPrefix.Length), out CustomPaletteSettings? existing))
        {
            working = Clone(existing);
        }
        else
        {
            working = FromPalette(AppTheme.GetPalette(currentTheme, settings));
        }

        nameBox.Text = currentTheme.StartsWith(AppTheme.CustomPrefix, StringComparison.Ordinal) &&
            settings.CustomPalettes.TryGetValue(currentTheme.Substring(AppTheme.CustomPrefix.Length), out CustomPaletteSettings? named)
                ? named.Name
                : AppStrings.Get("PaletteDefaultName");

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(8)
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var namePanel = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, AutoSize = true };
        namePanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        namePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        namePanel.Controls.Add(new Label
        {
            Text = AppStrings.Get("PaletteNameLabel"),
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(3, 6, 6, 2)
        }, 0, 0);
        namePanel.Controls.Add(nameBox, 1, 0);
        root.Controls.Add(namePanel, 0, 0);

        colorList.Size = new Size(420, 440);
        foreach (var role in Roles)
        {
            string label = AppStrings.Get(role.LabelKey);
            var row = new TableLayoutPanel
            {
                ColumnCount = 2,
                RowCount = 1,
                Width = 420,
                Height = 34,
                Margin = new Padding(1),
                Padding = new Padding(1)
            };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
            row.Controls.Add(new Label
            {
                Text = label,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(3, 6, 3, 2)
            }, 0, 0);

            var button = new Button
            {
                Text = AppStrings.Get("PaletteChooseColor"),
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(GetColor(working, role.Key)),
                UseVisualStyleBackColor = false,
                Tag = role.Key
            };
            button.Click += ChooseColor;
            colorButtons.Add(role.Key, button);
            labels.Add(role.Key, label);
            row.Controls.Add(button, 1, 0);
            colorList.Controls.Add(row);
        }
        root.Controls.Add(colorList, 0, 1);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            WrapContents = false,
            Padding = new Padding(0, 8, 0, 0)
        };
        var save = new Button { Text = AppStrings.Get("PaletteSave"), AutoSize = true };
        var cancel = new Button { Text = AppStrings.Get("Cancel"), AutoSize = true, DialogResult = DialogResult.Cancel };
        save.Click += SavePalette;
        buttons.Controls.Add(save);
        buttons.Controls.Add(cancel);
        root.Controls.Add(buttons, 0, 2);

        Controls.Add(root);
        AcceptButton = save;
        CancelButton = cancel;
    }

    private void ChooseColor(object? sender, EventArgs e)
    {
        if (sender is not Button button || button.Tag is not string key)
            return;

        int customColorsSize = 16 * sizeof(int);
        IntPtr customColors = Marshal.AllocHGlobal(customColorsSize);
        try
        {
            for (int i = 0; i < 16; i++)
                Marshal.WriteInt32(customColors, i * sizeof(int), 0x00FFFFFF);

            Color initial = Color.FromArgb(GetColor(working, key));
            ChooseColorHookProc hook = (hWnd, message, _, _) =>
            {
                if (message == WmInitDialog && GetWindowRect(hWnd, out NativeRect rect))
                {
                    Point buttonLocation = button.PointToScreen(Point.Empty);
                    Rectangle area = Screen.FromControl(button).WorkingArea;
                    int width = rect.Right - rect.Left;
                    int height = rect.Bottom - rect.Top;
                    int x = buttonLocation.X;
                    int y = buttonLocation.Y + button.Height + 4;

                    if (y + height > area.Bottom)
                        y = buttonLocation.Y - height - 4;

                    x = Math.Clamp(x, area.Left, area.Right - width);
                    y = Math.Clamp(y, area.Top, area.Bottom - height);

                    SetWindowPos(
                        hWnd,
                        TopMost ? HwndTopMost : HwndTop,
                        x,
                        y,
                        0,
                        0,
                        SwpNoSize);
                }

                return IntPtr.Zero;
            };

            NativeChooseColor chooseColor = new()
            {
                lStructSize = Marshal.SizeOf<NativeChooseColor>(),
                hwndOwner = Handle,
                rgbResult = (uint)(initial.R | (initial.G << 8) | (initial.B << 16)),
                lpCustColors = customColors,
                Flags = CcFullOpen | CcAnyColor | CcEnableHook,
                lpfnHook = hook
            };

            if (!ChooseColor(ref chooseColor))
                return;

            Color selected = Color.FromArgb(
                (int)(chooseColor.rgbResult & 0xFF),
                (int)((chooseColor.rgbResult >> 8) & 0xFF),
                (int)((chooseColor.rgbResult >> 16) & 0xFF));

            SetColor(working, key, selected.ToArgb());
            button.BackColor = selected;
            button.ForeColor = selected.GetBrightness() < 0.5f ? Color.White : Color.Black;
        }
        finally
        {
            Marshal.FreeHGlobal(customColors);
        }
    }

    private void SavePalette(object? sender, EventArgs e)
    {
        string name = nameBox.Text.Trim();
        if (name.Length == 0)
        {
            MessageBox.Show(this, AppStrings.Get("PaletteNameRequired"),
                AppStrings.Get("PaletteEditorTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            nameBox.Focus();
            return;
        }

        string? id = null;
        if (currentTheme.StartsWith(AppTheme.CustomPrefix, StringComparison.Ordinal))
        {
            string currentId = currentTheme.Substring(AppTheme.CustomPrefix.Length);
            if (settings.CustomPalettes.ContainsKey(currentId))
                id = currentId;
        }

        id ??= Guid.NewGuid().ToString("N");
        working.Name = name;
        settings.CustomPalettes[id] = Clone(working);
        settings.ActiveCustomPaletteId = id;
        settings.Theme = AppTheme.CustomPrefix + id;
        settings.Save();
        DialogResult = DialogResult.OK;
        Close();
    }

    private static CustomPaletteSettings FromPalette(AppTheme.Palette p) => new()
    {
        Name = AppStrings.Get("PaletteDefaultName"),
        FormBackColor = p.FormBackColor.ToArgb(),
        ForeColor = p.ForeColor.ToArgb(),
        GridBackColor = p.GridBackColor.ToArgb(),
        RowBackColor = p.RowBackColor.ToArgb(),
        WindowTextColor = p.WindowTextColor.ToArgb(),
        ProcessTextColor = p.ProcessTextColor.ToArgb(),
        SelectionBackColor = p.SelectionBackColor.ToArgb(),
        SelectionForeColor = p.SelectionForeColor.ToArgb(),
        HeaderBackColor = p.HeaderBackColor.ToArgb(),
        HeaderForeColor = p.HeaderForeColor.ToArgb(),
        HeaderSelectionBackColor = p.HeaderSelectionBackColor.ToArgb(),
        HeaderSelectionForeColor = p.HeaderSelectionForeColor.ToArgb(),
        BorderColor = p.BorderColor.ToArgb()
    };

    private static CustomPaletteSettings Clone(CustomPaletteSettings p) => new()
    {
        Name = p.Name,
        FormBackColor = p.FormBackColor,
        ForeColor = p.ForeColor,
        GridBackColor = p.GridBackColor,
        RowBackColor = p.RowBackColor,
        WindowTextColor = p.WindowTextColor,
        ProcessTextColor = p.ProcessTextColor,
        SelectionBackColor = p.SelectionBackColor,
        SelectionForeColor = p.SelectionForeColor,
        HeaderBackColor = p.HeaderBackColor,
        HeaderForeColor = p.HeaderForeColor,
        HeaderSelectionBackColor = p.HeaderSelectionBackColor,
        HeaderSelectionForeColor = p.HeaderSelectionForeColor,
        BorderColor = p.BorderColor
    };

    private static int GetColor(CustomPaletteSettings p, string key) => key switch
    {
        nameof(CustomPaletteSettings.FormBackColor) => p.FormBackColor,
        nameof(CustomPaletteSettings.ForeColor) => p.ForeColor,
        nameof(CustomPaletteSettings.GridBackColor) => p.GridBackColor,
        nameof(CustomPaletteSettings.RowBackColor) => p.RowBackColor,
        nameof(CustomPaletteSettings.WindowTextColor) => p.WindowTextColor,
        nameof(CustomPaletteSettings.ProcessTextColor) => p.ProcessTextColor,
        nameof(CustomPaletteSettings.SelectionBackColor) => p.SelectionBackColor,
        nameof(CustomPaletteSettings.SelectionForeColor) => p.SelectionForeColor,
        nameof(CustomPaletteSettings.HeaderBackColor) => p.HeaderBackColor,
        nameof(CustomPaletteSettings.HeaderForeColor) => p.HeaderForeColor,
        nameof(CustomPaletteSettings.HeaderSelectionBackColor) => p.HeaderSelectionBackColor,
        nameof(CustomPaletteSettings.HeaderSelectionForeColor) => p.HeaderSelectionForeColor,
        nameof(CustomPaletteSettings.BorderColor) => p.BorderColor,
        _ => Color.Black.ToArgb()
    };

    private static void SetColor(CustomPaletteSettings p, string key, int value)
    {
        switch (key)
        {
            case nameof(CustomPaletteSettings.FormBackColor): p.FormBackColor = value; break;
            case nameof(CustomPaletteSettings.ForeColor): p.ForeColor = value; break;
            case nameof(CustomPaletteSettings.GridBackColor): p.GridBackColor = value; break;
            case nameof(CustomPaletteSettings.RowBackColor): p.RowBackColor = value; break;
            case nameof(CustomPaletteSettings.WindowTextColor): p.WindowTextColor = value; break;
            case nameof(CustomPaletteSettings.ProcessTextColor): p.ProcessTextColor = value; break;
            case nameof(CustomPaletteSettings.SelectionBackColor): p.SelectionBackColor = value; break;
            case nameof(CustomPaletteSettings.SelectionForeColor): p.SelectionForeColor = value; break;
            case nameof(CustomPaletteSettings.HeaderBackColor): p.HeaderBackColor = value; break;
            case nameof(CustomPaletteSettings.HeaderForeColor): p.HeaderForeColor = value; break;
            case nameof(CustomPaletteSettings.HeaderSelectionBackColor): p.HeaderSelectionBackColor = value; break;
            case nameof(CustomPaletteSettings.HeaderSelectionForeColor): p.HeaderSelectionForeColor = value; break;
            case nameof(CustomPaletteSettings.BorderColor): p.BorderColor = value; break;
        }
    }
}
