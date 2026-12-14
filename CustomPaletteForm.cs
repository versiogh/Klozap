using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CloseAllApps;

internal sealed class CustomPaletteForm : Form
{
    private readonly AppSettings settings;
    private readonly string currentTheme;
    private readonly ComboBox nameBox = new() { Width = 222, Anchor = AnchorStyles.Left, DropDownStyle = ComboBoxStyle.DropDown };
    private string? selectedPaletteId;
    private bool updatingPaletteSelection;
    private bool hasUnsavedChanges;
    private bool suppressLivePreview;
    private readonly CheckBox livePreviewCheckBox = new() { AutoSize = true };
    private string? pendingPaletteName;
    private Button? deleteButton;
    private readonly ToolTip buttonToolTip = new() { ShowAlways = true };
    private readonly Dictionary<string, Button> colorButtons = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TextBox> hexBoxes = new(StringComparer.Ordinal);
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

    public event Action<CustomPaletteSettings>? PreviewRequested;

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

    private const uint CcRgbInit = 0x00000001;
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
        FormClosing += ConfirmAbandonChanges;

        Text = AppStrings.Get("PaletteEditorTitle");
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        MaximizeBox = false;
        MinimumSize = new Size(390, 670);
        Size = new Size(390, 670);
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

        selectedPaletteId = currentTheme.StartsWith(AppTheme.CustomPrefix, StringComparison.Ordinal) ? currentTheme.Substring(AppTheme.CustomPrefix.Length) : null;
        nameBox.Text = selectedPaletteId != null && settings.CustomPalettes.TryGetValue(selectedPaletteId, out CustomPaletteSettings? named) ? named.Name : AppStrings.Get("PaletteDefaultName");
        pendingPaletteName = nameBox.Text;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(8)
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var namePanel = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, AutoSize = true, Width = 352 };
        namePanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        namePanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 230));
        namePanel.Controls.Add(new Label
        {
            Text = AppStrings.Get("PaletteNameLabel"),
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(3, 6, 6, 2)
        }, 0, 0);
        namePanel.Controls.Add(nameBox, 1, 0);
        root.Controls.Add(namePanel, 0, 0);

        livePreviewCheckBox.Text = AppStrings.Get("PaletteLivePreview");
        livePreviewCheckBox.Checked = true;
        livePreviewCheckBox.Margin = new Padding(3, 5, 3, 5);
        livePreviewCheckBox.CheckedChanged += (_, _) =>
        {
            if (livePreviewCheckBox.Checked)
                PreviewRequested?.Invoke(Clone(working));
        };
        root.Controls.Add(livePreviewCheckBox, 0, 1);

        colorList.Size = new Size(480, 455);
        colorList.AutoSize = false;
        colorList.Dock = DockStyle.Fill;
        colorList.Padding = new Padding(0, 5, 5, 5);
        foreach (var role in Roles)
        {
            string label = AppStrings.Get(role.LabelKey);
            var row = new Panel
            {
                Width = 380,
                Height = 38,
                Margin = new Padding(0),
                Padding = Padding.Empty
            };

            // Placement explicite : évite que le moteur de TableLayoutPanel
            // redimensionne ou masque les libellés selon la taille de la fenêtre.
            var roleLabel = new Label
            {
                Text = label,
                AutoSize = false,
                Location = new Point(0, 3),
                Size = new Size(190, 30),
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = SystemColors.ControlText,
                BackColor = Color.Transparent,
                UseMnemonic = false
            };
            row.Controls.Add(roleLabel);

            var button = new Button
            {
                Text = AppStrings.Get("PaletteChooseColor"),
                Location = new Point(210, 3),
                Size = new Size(55, 30),
                BackColor = Color.FromArgb(GetColor(working, role.Key)),
                UseVisualStyleBackColor = false,
                Tag = role.Key,
                Margin = Padding.Empty
            };
            button.Click += ChooseColor;
            colorButtons.Add(role.Key, button);
            row.Controls.Add(button);

            var hexBox = new TextBox
            {
                Location = new Point(285, 5),
                Size = new Size(55, 27),
                MaxLength = 7,
                PlaceholderText = "#RRGGBB",
                Text = FormatHex(Color.FromArgb(GetColor(working, role.Key)), includeHash: true),
                Margin = Padding.Empty,
                Tag = role.Key
            };
            hexBox.Validating += (_, _) => ApplyHexColor(hexBox, role.Key);
            hexBox.KeyDown += (_, args) =>
            {
                if (args.KeyCode == Keys.Enter)
                {
                    ApplyHexColor(hexBox, role.Key);
                    args.SuppressKeyPress = true;
                }
            };
            hexBoxes.Add(role.Key, hexBox);
            row.Controls.Add(hexBox);
            colorList.Controls.Add(row);
        }
        root.Controls.Add(colorList, 0, 2);

        var buttons = new Panel
        {
            Dock = DockStyle.Fill,
            Height = 40,
            Padding = Padding.Empty
        };
        bool darkTheme = false;
        var delete = new Button();
        var preview = new Button();
        var save = new Button();
        var cancel = new Button { DialogResult = DialogResult.Cancel };
        deleteButton = delete;
        ConfigureIconButton(delete, "minus.png", "minusb.png", AppStrings.Get("PaletteManageDeleteTooltip"), darkTheme);
        ConfigureIconButton(preview, "overview.png", "overviewb.png", AppStrings.Get("PalettePreview"), darkTheme);
        ConfigureIconButton(save, "check.png", "checkb.png", AppStrings.Get("PaletteSave"), darkTheme);
        ConfigureIconButton(cancel, "cancel.png", "cancelb.png", AppStrings.Get("Cancel"), darkTheme);
        delete.Click += DeleteSelectedPalette;
        save.Click += SavePalette;
        preview.Click += (_, _) =>
        {
            suppressLivePreview = true;
            try
            {
                foreach (var role in Roles)
                    ApplyHexColor(hexBoxes[role.Key], role.Key);
            }
            finally
            {
                suppressLivePreview = false;
            }
            PreviewRequested?.Invoke(Clone(working));
        };
        buttons.Controls.Add(delete);
        buttons.Controls.Add(preview);
        buttons.Controls.Add(save);
        buttons.Controls.Add(cancel);

        void CenterFooterButtons()
        {
            int buttonWidth = save.Width;
            int gap = 6;
            int totalWidth = buttonWidth * 4 + gap * 3;
            int x = Math.Max(0, (buttons.ClientSize.Width - totalWidth) / 2);
            int y = Math.Max(0, (buttons.ClientSize.Height - save.Height) / 2);
            delete.Location = new Point(x, y);
            preview.Location = new Point(x + buttonWidth + gap, y);
            save.Location = new Point(x + (buttonWidth + gap) * 2, y);
            cancel.Location = new Point(x + (buttonWidth + gap) * 3, y);
        }

        buttons.Resize += (_, _) => CenterFooterButtons();
        CenterFooterButtons();
        root.Controls.Add(buttons, 0, 3);

        Controls.Add(root);
        MouseDown += (_, _) => CommitFocusedHexIfClickedOutside(this);
        AttachHexCommitOnMouseDown(root);
        PopulatePaletteNames(selectedPaletteId);
        nameBox.SelectedIndexChanged += (_, _) =>
        {
            if (updatingPaletteSelection || nameBox.SelectedItem is not PaletteChoice choice) return;
            if (choice.Id == selectedPaletteId) return;
            if (!settings.CustomPalettes.TryGetValue(choice.Id, out CustomPaletteSettings? selected)) return;

            if (hasUnsavedChanges && !AskToAbandonChanges())
            {
                string previousNameText = pendingPaletteName ??
                    (selectedPaletteId != null && settings.CustomPalettes.TryGetValue(selectedPaletteId, out CustomPaletteSettings? previousPalette)
                        ? previousPalette.Name
                        : nameBox.Text);

                updatingPaletteSelection = true;
                try
                {
                    int previousIndex = -1;
                    for (int i = 0; i < nameBox.Items.Count; i++)
                    {
                        if (nameBox.Items[i] is PaletteChoice previousChoice && previousChoice.Id == selectedPaletteId)
                        {
                            previousIndex = i;
                            break;
                        }
                    }

                    nameBox.SelectedIndex = previousIndex;
                    nameBox.Text = previousNameText;
                }
                finally
                {
                    updatingPaletteSelection = false;
                }

                return;
            }

            selectedPaletteId = choice.Id;
            pendingPaletteName = selected.Name;
            CopyPalette(selected, working);
            hasUnsavedChanges = false;
            foreach (var role in Roles) UpdateColorControls(role.Key, Color.FromArgb(GetColor(working, role.Key)));
            UpdatePaletteActionButtons();
            if (livePreviewCheckBox.Checked)
                PreviewRequested?.Invoke(Clone(working));
        };
        nameBox.TextUpdate += (_, _) =>
        {
            pendingPaletteName = nameBox.Text;
            hasUnsavedChanges = true;
            UpdatePaletteActionButtons();
        };
        UpdatePaletteActionButtons();
        AcceptButton = save;
        CancelButton = cancel;
    }

    internal void RefreshFromSettings()
    {
        if (!currentTheme.StartsWith(AppTheme.CustomPrefix, StringComparison.Ordinal))
            return;

        string id = currentTheme.Substring(AppTheme.CustomPrefix.Length);
        if (!settings.CustomPalettes.TryGetValue(id, out CustomPaletteSettings? saved))
            return;

        CopyPalette(saved, working);
        selectedPaletteId = id;
        nameBox.Text = saved.Name;
        PopulatePaletteNames(id);

        foreach (var role in Roles)
            UpdateColorControls(role.Key, Color.FromArgb(GetColor(working, role.Key)));
    }

    private void ConfigureIconButton(Button button, string lightIcon, string darkIcon, string tooltip, bool darkTheme)
    {
        string resourceName = $"CloseAllApps.{(darkTheme ? darkIcon : lightIcon)}";
        using System.IO.Stream? stream = typeof(CustomPaletteForm).Assembly.GetManifestResourceStream(resourceName);
        if (stream is null)
            throw new InvalidOperationException($"Missing icon resource: {resourceName}");

        using Image source = Image.FromStream(stream);
        Bitmap icon = new(20, 20);
        using (Graphics graphics = Graphics.FromImage(icon))
        {
            graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
            graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            graphics.Clear(Color.Transparent);
            graphics.DrawImage(source, new Rectangle(0, 0, 20, 20));
        }

        button.Text = string.Empty;
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.Image = icon;
        button.ImageAlign = ContentAlignment.MiddleCenter;
        button.TextImageRelation = TextImageRelation.Overlay;
        button.AutoSize = false;
        button.Size = new Size(36, 32);
        button.Margin = new Padding(3);
        button.Padding = new Padding(3);
        button.AccessibleName = tooltip;
        button.UseVisualStyleBackColor = true;
        buttonToolTip.SetToolTip(button, tooltip);
    }

    private void ChooseColor(object? sender, EventArgs e)
    {
        if (sender is not Button button || button.Tag is not string key)
            return;

        ApplyHexColor(hexBoxes[key], key);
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
                Flags = CcRgbInit | CcFullOpen | CcAnyColor | CcEnableHook,
                lpfnHook = hook
            };

            if (!ChooseColor(ref chooseColor))
                return;

            Color selected = Color.FromArgb(
                (int)(chooseColor.rgbResult & 0xFF),
                (int)((chooseColor.rgbResult >> 8) & 0xFF),
                (int)((chooseColor.rgbResult >> 16) & 0xFF));

            bool colorChanged = GetColor(working, key) != selected.ToArgb();
            if (colorChanged)
                hasUnsavedChanges = true;
            SetColor(working, key, selected.ToArgb());
            UpdateColorControls(key, selected);
            if (colorChanged && livePreviewCheckBox.Checked)
                PreviewRequested?.Invoke(Clone(working));
        }
        finally
        {
            Marshal.FreeHGlobal(customColors);
        }
    }

    private void AttachHexCommitOnMouseDown(Control control)
    {
        control.MouseDown += (_, _) => CommitFocusedHexIfClickedOutside(control);
        foreach (Control child in control.Controls)
            AttachHexCommitOnMouseDown(child);
    }

    private void CommitFocusedHexIfClickedOutside(Control clickedControl)
    {
        TextBox? focusedBox = hexBoxes.Values.FirstOrDefault(box => box.Focused);
        if (focusedBox == null || ReferenceEquals(clickedControl, focusedBox))
            return;

        if (focusedBox.Tag is string key)
            ApplyHexColor(focusedBox, key);
    }

    private void ApplyHexColor(TextBox box, string key)
    {
        string value = box.Text.Trim();
        if (value.StartsWith("#", StringComparison.Ordinal))
            value = value.Substring(1);

        if (value.Length != 6 ||
            !int.TryParse(value, System.Globalization.NumberStyles.HexNumber,
                System.Globalization.CultureInfo.InvariantCulture, out int rgb))
        {
            UpdateColorControls(key, Color.FromArgb(GetColor(working, key)));
            return;
        }

        Color color = Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
        bool colorChanged = GetColor(working, key) != color.ToArgb();
        if (colorChanged)
            hasUnsavedChanges = true;
        SetColor(working, key, color.ToArgb());
        box.BackColor = SystemColors.Window;
        UpdateColorControls(key, color);
        if (colorChanged && livePreviewCheckBox.Checked && !suppressLivePreview)
            PreviewRequested?.Invoke(Clone(working));
    }

    private void UpdateColorControls(string key, Color color)
    {
        if (colorButtons.TryGetValue(key, out Button? button))
        {
            button.BackColor = color;
            button.ForeColor = color.GetBrightness() < 0.5f ? Color.White : Color.Black;
        }

        if (hexBoxes.TryGetValue(key, out TextBox? box))
        {
            box.Text = FormatHex(color, includeHash: true);
            box.BackColor = SystemColors.Window;
        }
    }

    private static string FormatHex(Color color, bool includeHash) =>
        (includeHash ? "#" : "") + $"{color.R:X2}{color.G:X2}{color.B:X2}";

    private bool AskToAbandonChanges()
    {
        return MessageBox.Show(
            this,
            AppStrings.Get("PaletteAbandonChangesConfirm"),
            AppStrings.Get("PaletteEditorTitle"),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }

    private void ConfirmAbandonChanges(object? sender, FormClosingEventArgs e)
    {
        if (hasUnsavedChanges && !AskToAbandonChanges())
            e.Cancel = true;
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

        string? id = selectedPaletteId;
        if (id == null || !settings.CustomPalettes.ContainsKey(id))
            id = Guid.NewGuid().ToString("N");
        working.Name = name;
        settings.CustomPalettes[id] = Clone(working);
        settings.ActiveCustomPaletteId = id;
        settings.Theme = AppTheme.CustomPrefix + id;
        settings.CustomPalettes.Remove("__KlozapPreview__");
        settings.Save();
        hasUnsavedChanges = false;
        DialogResult = DialogResult.OK;
        Close();
    }

    private void DeleteSelectedPalette(object? sender, EventArgs e)
    {
        if (selectedPaletteId == null || !settings.CustomPalettes.TryGetValue(selectedPaletteId, out CustomPaletteSettings? palette)) return;
        if (MessageBox.Show(this, string.Format(AppStrings.Get("PaletteManageDeleteConfirm"), palette.Name),
            AppStrings.Get("PaletteManageDeleteTitle"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        string deletedId = selectedPaletteId;
        settings.CustomPalettes.Remove(deletedId);
        if (settings.ActiveCustomPaletteId == deletedId || settings.Theme == AppTheme.CustomPrefix + deletedId)
        {
            settings.ActiveCustomPaletteId = null;
            settings.Theme = "Light";
        }
        selectedPaletteId = null;
        CopyPalette(FromPalette(AppTheme.GetPalette("Light", settings)), working);
        nameBox.Text = AppStrings.Get("PaletteDefaultName");
        settings.Save();
        hasUnsavedChanges = false;
        PopulatePaletteNames(null);
        foreach (var role in Roles) UpdateColorControls(role.Key, Color.FromArgb(GetColor(working, role.Key)));
    }

    private void PopulatePaletteNames(string? selectId)
    {
        string currentText = nameBox.Text;
        updatingPaletteSelection = true;
        try
        {
            nameBox.Items.Clear();
            foreach (var pair in settings.CustomPalettes.Where(pair => pair.Key != "__KlozapPreview__").OrderBy(pair => pair.Value.Name, StringComparer.CurrentCultureIgnoreCase))
                nameBox.Items.Add(new PaletteChoice(pair.Key, pair.Value.Name));
            int selectedIndex = -1;
            for (int i = 0; i < nameBox.Items.Count; i++)
                if (nameBox.Items[i] is PaletteChoice choice && choice.Id == selectId) { selectedIndex = i; break; }
            nameBox.SelectedIndex = selectedIndex;
            if (selectedIndex >= 0 && nameBox.Items[selectedIndex] is PaletteChoice selected)
                nameBox.Text = selected.Name;
            else
                nameBox.Text = currentText;
        }
        finally { updatingPaletteSelection = false; }
        UpdatePaletteActionButtons();
    }

    private void UpdatePaletteActionButtons()
    {
        bool selected = selectedPaletteId != null && settings.CustomPalettes.ContainsKey(selectedPaletteId);
        if (deleteButton != null) deleteButton.Enabled = selected;
    }

    private static void CopyPalette(CustomPaletteSettings source, CustomPaletteSettings destination)
    {
        destination.Name = source.Name;
        destination.FormBackColor = source.FormBackColor;
        destination.ForeColor = source.ForeColor;
        destination.GridBackColor = source.GridBackColor;
        destination.RowBackColor = source.RowBackColor;
        destination.WindowTextColor = source.WindowTextColor;
        destination.ProcessTextColor = source.ProcessTextColor;
        destination.SelectionBackColor = source.SelectionBackColor;
        destination.SelectionForeColor = source.SelectionForeColor;
        destination.HeaderBackColor = source.HeaderBackColor;
        destination.HeaderForeColor = source.HeaderForeColor;
        destination.HeaderSelectionBackColor = source.HeaderSelectionBackColor;
        destination.HeaderSelectionForeColor = source.HeaderSelectionForeColor;
        destination.BorderColor = source.BorderColor;
    }

    private sealed class PaletteChoice
    {
        public string Id { get; }
        public string Name { get; }
        public PaletteChoice(string id, string name) { Id = id; Name = name; }
        public override string ToString() => Name;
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
