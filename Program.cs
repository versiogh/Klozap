
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms.VisualStyles;
using System.Windows.Forms;
using System.Globalization;
using System.Resources;

namespace CloseAllApps;

internal static class Program
{
    internal const string AppName = "Klozap";
    private const string AppUserModelId = "woam.Klozap";

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

    [STAThread]
    private static void Main(string[] args)
    {
        try
        {            
	ApplicationConfiguration.Initialize();
	SetCurrentProcessExplicitAppUserModelID(AppUserModelId);
	
	AppSettings settings = AppSettings.Load();
	AppStrings.SetLanguage(settings.Language);

	if (args.Any(arg => string.Equals(
	    arg, "--quick-inventory", StringComparison.OrdinalIgnoreCase)))
	{
	    MainForm.RunQuickInventory();
	    return;
	}
	
	if (args.Any(arg => string.Equals(
	    arg, "--snapshot-select", StringComparison.OrdinalIgnoreCase)))
	{
	    MainForm.RunSnapshotSelection(settings);
	    return;
	}

	int restoreSnapshotArgument = Array.FindIndex(args, arg => string.Equals(
	    arg, "--restore-snapshot", StringComparison.OrdinalIgnoreCase));
	if (restoreSnapshotArgument >= 0)
	{
	    if (restoreSnapshotArgument + 1 >= args.Length)
	    {
	        MessageBox.Show(
	            AppStrings.Get("SnapshotShortcutPathMissing"),
	            AppStrings.Get("SnapshotRestoreResultTitle"),
	            MessageBoxButtons.OK,
	            MessageBoxIcon.Error);
	        return;
	    }

	    SnapshotShortcutRestoreForm.Run(args[restoreSnapshotArgument + 1], settings);
	    return;
	}
	
	if (args.Any(arg => string.Equals(
	    arg, "--quick-kill-processes", StringComparison.OrdinalIgnoreCase)))
	{
	    MainForm.RunQuickKillProcesses();
	    return;
	}

	if (args.Any(arg => string.Equals(
	    arg, "--quick-close-all-no-confirm", StringComparison.OrdinalIgnoreCase)))
	{
	    MainForm.RunQuickCloseAll(confirmBeforeClose: false);
	    return;
	}

	if (args.Any(arg => string.Equals(
	    arg, "--quick-close-all", StringComparison.OrdinalIgnoreCase)))
	{
	    MainForm.RunQuickCloseAll();
	    return;
	}
	
	if (args.Any(arg => string.Equals(
	    arg, "--quick-close", StringComparison.OrdinalIgnoreCase)))
	{
	    MainForm.RunQuickCloseAsync().GetAwaiter().GetResult();
	    return;
	}

	Application.Run(new MainForm());
        }
        catch (Exception ex)
        {
            string logPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Klozap",
                "startup-error.txt");

            Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
            File.WriteAllText(logPath, ex.ToString());

            MessageBox.Show(
                ex.ToString(),
                string.Format(AppStrings.Get("StartupErrorTitle"), AppName),
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }
}


internal static class AppStrings
{
    private static readonly ResourceManager ResourceManager =
        new ResourceManager(
            "CloseAllApps.Strings",
            typeof(AppStrings).Assembly);

    internal static void SetLanguage(string language)
    {
        CultureInfo culture = language == "en"
            ? CultureInfo.GetCultureInfo("en")
            : CultureInfo.GetCultureInfo("fr");

        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
    }

    internal static string Get(string key)
    {
        return ResourceManager.GetString(
            key,
            CultureInfo.CurrentUICulture) ?? key;
    }
}



public sealed class MainForm : Form
{
    private readonly DataGridView grid = new();
    private readonly Button refreshButton = new();
    private readonly ToolTip customWindowNameToolTip = new() { ShowAlways = true };
    private readonly System.Windows.Forms.Timer memoryRefreshTimer = new() { Interval = 2000 };
    private readonly System.Windows.Forms.Timer windowRefreshTimer = new() { Interval = 3000 };
    private readonly System.Windows.Forms.Timer foregroundTrackingTimer = new() { Interval = 100 };
    private readonly Button selectButton = new();
    private readonly Button deselectButton = new();
    private readonly Button invertSelectionButton = new();
    private readonly Button exclusionsButton = new();
    private readonly ToolTip toolbarToolTip = new();
    private readonly List<Image> toolbarIcons = new();
    private readonly ContextMenuStrip exclusionContextMenu = new();
    private readonly Button closeButton = new();
    private readonly Button settingsButton = new();
    private readonly ContextMenuStrip settingsContextMenu = new();
    private readonly Label infoLabel = new();
    private readonly Exclusions exclusions = new();
    private Font groupFont = new(SystemFonts.DefaultFont, FontStyle.Bold);
    private readonly AppSettings settings = AppSettings.Load();
    private readonly ComboBox fontSizeComboBox = new();

    // Les icônes sont conservées en cache pour éviter de les extraire
    // à chaque actualisation.
    private readonly Dictionary<string, Image?> processIconCache =
        new(StringComparer.OrdinalIgnoreCase);

    // Icône générique de secours.
    private readonly Image genericProcessIcon = SystemIcons.Application.ToBitmap();

    private bool closingInProgress;
    private bool updatingSelection;
    private IntPtr lastDoubleClickedWindow = IntPtr.Zero;
    private bool lastDoubleClickRestored;
    private IntPtr foregroundWindowBeforeActivation = IntPtr.Zero;

    private const uint WM_CLOSE = 0x0010;

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowPlacement(IntPtr hWnd, ref NativeWindowPlacement placement);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeWindowPlacement
    {
        public int Length;
        public int Flags;
        public int ShowCmd;
        public NativePoint MinPosition;
        public NativePoint MaxPosition;
        public NativeRect NormalPosition;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(
        IntPtr hWnd,
        StringBuilder text,
        int maxCount);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(
        IntPtr hWnd,
        out uint processId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostMessage(
        IntPtr hWnd,
        uint message,
        IntPtr wParam,
        IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);
    
    [DllImport("user32.dll")]
    private static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int x,
        int y,
        int cx,
        int cy,
        uint uFlags);

    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_SHOWWINDOW = 0x0040;
    
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    
    // ============== Informations =================
		[DllImport("user32.dll", CharSet = CharSet.Unicode)]
		private static extern int GetClassName(
		    IntPtr hWnd,
		    StringBuilder lpClassName,
		    int nMaxCount);
		
		[DllImport("user32.dll")]
		private static extern bool IsIconic(IntPtr hWnd);
	// ======================================

    private sealed class WindowInfo
    {
        public IntPtr Handle { get; }
        public int ProcessId { get; }
        public string ProcessName { get; }
        public string Title { get; }
        public string? ExecutablePath { get; }

        public WindowInfo(
            IntPtr handle,
            int processId,
            string processName,
            string title,
            string? executablePath)
        {
            Handle = handle;
            ProcessId = processId;
            ProcessName = processName;
            Title = title;
            ExecutablePath = executablePath;
        }
    }

    private sealed class GroupInfo
    {
        public string ProcessName { get; }

        public GroupInfo(string processName)
        {
            ProcessName = processName;
        }
    }

    private static readonly HashSet<string> ProtectedApps =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "Klozap",
            "System",
            "Idle",
            "Registry",
            "smss",
            "csrss",
            "wininit",
            "services",
            "lsass",
            "winlogon",
            "svchost",
            "dwm",
            "fontdrvhost",
            "sihost",
            "SecurityHealthService"
        };

    
	public MainForm()
	{
	    Text = Program.AppName;
	    Width = 850;
	    Height = 560;
	    // Couleur barre Actions.
	    BackColor = Color.FromArgb(225, 225, 225);
	    MinimumSize = new Size(350, 220);
	    Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath)!;
	    TopMost = settings.AlwaysOnTop;
	   if (settings.WindowX.HasValue &&
	       settings.WindowY.HasValue &&
	       settings.WindowWidth.HasValue &&
	       settings.WindowHeight.HasValue)
	   {
	       Rectangle savedBounds = new(
	           settings.WindowX.Value,
	           settings.WindowY.Value,
	           settings.WindowWidth.Value,
	           settings.WindowHeight.Value);

	       Screen? targetScreen = Screen.AllScreens.FirstOrDefault(screen =>
	           screen.WorkingArea.IntersectsWith(savedBounds));

	       if (targetScreen != null)
	       {
	           Rectangle area = targetScreen.WorkingArea;

	           int restoredWidth = Math.Clamp(
	               savedBounds.Width,
	               MinimumSize.Width,
	               area.Width);

	           int restoredHeight = Math.Clamp(
	               savedBounds.Height,
	               MinimumSize.Height,
	               area.Height);

	           int restoredX = Math.Clamp(
	               savedBounds.X,
	               area.Left,
	               area.Right - restoredWidth);

	           int restoredY = Math.Clamp(
	               savedBounds.Y,
	               area.Top,
	               area.Bottom - restoredHeight);

	           StartPosition = FormStartPosition.Manual;
	           Bounds = new Rectangle(
	               restoredX,
	               restoredY,
	               restoredWidth,
	               restoredHeight);
	       }
	       else
	       {
	           StartPosition = FormStartPosition.CenterScreen;
	       }
	   }
	   else
	   {
	       StartPosition = FormStartPosition.CenterScreen;
	   }
	
	    grid.Dock = DockStyle.Fill;
	    // ==== Supprime Info Bulles =
	    grid.ShowCellToolTips = false;
    grid.CellMouseEnter += Grid_CellMouseEnterForCustomTitle;
    grid.CellMouseLeave += (_, _) => customWindowNameToolTip.Hide(grid);
	    // ===================
	    grid.AllowUserToAddRows = false;
	    grid.AllowUserToDeleteRows = false;
	    grid.AllowUserToResizeRows = false;
	    grid.RowHeadersVisible = false;
	    grid.MultiSelect = false;
	    grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
	    grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
	    // Couleur Fond Liste.
	    grid.BackgroundColor = Color.FromArgb(235, 235, 235);
	    grid.DefaultCellStyle.BackColor = Color.FromArgb(227, 227, 227);
	    grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(188, 220, 244);
	    grid.DefaultCellStyle.SelectionForeColor = SystemColors.ControlText;
	    grid.CellBorderStyle = DataGridViewCellBorderStyle.None;
	
	    // Colonne de sélection.
	    grid.Columns.Add(new DataGridViewCheckBoxColumn
	    {
	        Name = "Selected",
	        HeaderText = AppStrings.Get("ColumnClose"),
	        Width = 55,
	        ThreeState = false,
	        SortMode = DataGridViewColumnSortMode.NotSortable
	    });
	
	    // Colonne réservée aux icônes des groupes.
	    var iconColumn = new DataGridViewImageColumn
	    {
	        Name = "Icon",
	        HeaderText = "",
	        Width = 34,
	        ReadOnly = true,
	        ImageLayout = DataGridViewImageCellLayout.Zoom,
	        SortMode = DataGridViewColumnSortMode.NotSortable,
	        Resizable = DataGridViewTriState.False
	    };
	
	    iconColumn.DefaultCellStyle.NullValue = null;
	    grid.Columns.Add(iconColumn);
	
	    // Colonne du nom de l'application ou du titre de fenêtre.
	    grid.Columns.Add(new DataGridViewTextBoxColumn
	    {
	        Name = "App",
	        HeaderText = AppStrings.Get("ColumnApp"),
	        ReadOnly = true,
	        AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
	        SortMode = DataGridViewColumnSortMode.NotSortable
	    });
	
	    // Colonne du nom exact du processus, masquée par défaut.
   	grid.Columns.Add(new DataGridViewTextBoxColumn
   	{
   	    Name = "Process",
   	    HeaderText = AppStrings.Get("ColumnProcessHeader"),
   	    ReadOnly = true,
   	    Width = 150,
   	    Visible = settings.ShowProcessColumn,
   	    SortMode = DataGridViewColumnSortMode.NotSortable
   	});
   	
   	// Colonne PID : largeur calculée pour afficher int.MaxValue.
   	grid.Columns.Add(new DataGridViewTextBoxColumn
   	{
   	    Name = "PID",
   	    HeaderText = "PID",
   	    ReadOnly = true,
   	    Width = TextRenderer.MeasureText(
   	        int.MaxValue.ToString(),
   	        grid.Font).Width + 12,
   	        Visible = settings.ShowPidColumn,
   	    SortMode = DataGridViewColumnSortMode.NotSortable
   	});

    // Colonne de mémoire physique (Working Set), en Mo.
    grid.Columns.Add(new DataGridViewTextBoxColumn
    {
        Name = "Memory",
        HeaderText = AppStrings.Get("ColumnMemoryHeader"),
        ReadOnly = true,
        Width = 105,
        Visible = settings.ShowMemoryColumn,
        ToolTipText = AppStrings.Get("TooltipColumnMemory"),
        SortMode = DataGridViewColumnSortMode.NotSortable
    });
    
   	grid.EnableHeadersVisualStyles = false;
   	grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(225, 225, 225);
   	grid.ColumnHeadersDefaultCellStyle.ForeColor = SystemColors.ControlText;
   	grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.FromArgb(121, 190, 250);
	
	    grid.CurrentCellDirtyStateChanged += (_, _) =>
	    {
	        if (grid.IsCurrentCellDirty)
	            grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
	    };
	
	    grid.CellClick += (_, e) =>
    {
        if (e.RowIndex < 0 || e.ColumnIndex == grid.Columns["Selected"].Index)
            return;

        DataGridViewRow row = grid.Rows[e.RowIndex];
        if (row.Tag is not WindowInfo)
            return;

        bool selected = Convert.ToBoolean(row.Cells["Selected"].Value ?? false);
        row.Cells["Selected"].Value = !selected;
    };

    grid.CellDoubleClick += async (_, e) =>
    {
        if (e.RowIndex < 0)
            return;

        DataGridViewRow row = grid.Rows[e.RowIndex];

        if (row.Tag is GroupInfo)
        {
            bool selected = Convert.ToBoolean(
                row.Cells["Selected"].Value ?? false);

            row.Cells["Selected"].Value = !selected;
            return;
        }

        if (row.Tag is not WindowInfo window)
            return;

        // Si cette fenêtre était au premier plan avant l'activation de Klozap,
        // le double-clic la réduit dès la première interaction.
        bool wasForeground = foregroundWindowBeforeActivation == window.Handle;
        foregroundWindowBeforeActivation = IntPtr.Zero;

        if (wasForeground && IsWindow(window.Handle))
        {
            GetWindowThreadProcessId(window.Handle, out uint foregroundProcessId);
            if (foregroundProcessId == (uint)window.ProcessId)
            {
                ShowWindowAsync(window.Handle, 6); // SW_MINIMIZE
                lastDoubleClickedWindow = IntPtr.Zero;
                lastDoubleClickRestored = false;
                return;
            }
        }

        // Le double-clic alterne entre affichage au premier plan et réduction.
        // Aucun délai : une attente ne doit pas obliger à effectuer un troisième double-clic.
        if (lastDoubleClickedWindow == window.Handle &&
            lastDoubleClickRestored)
        {
            if (IsWindow(window.Handle))
            {
                GetWindowThreadProcessId(window.Handle, out uint processId);
                if (processId == (uint)window.ProcessId)
                    ShowWindowAsync(window.Handle, 6); // SW_MINIMIZE
            }

            lastDoubleClickRestored = false;
            lastDoubleClickedWindow = IntPtr.Zero;
            return;
        }

        await BringWindowToFront(window);
        lastDoubleClickedWindow = window.Handle;
        lastDoubleClickRestored = true;
    };

    grid.CellValueChanged += Grid_CellValueChanged;
	    grid.RowPostPaint += Grid_RowPostPaint;
	    grid.CellPainting += Grid_CellPainting;
	    grid.CellMouseDown += Grid_CellMouseDown;
	    grid.MouseDown += (_, e) => { if (grid.HitTest(e.X, e.Y).Type == DataGridViewHitTestType.None) { grid.ClearSelection(); grid.CurrentCell = null; } };	
	    
	    
	ConfigureIconButton(refreshButton, "reload.png", AppStrings.Get("TooltipRefresh"));
	ConfigureIconButton(selectButton, "select_all.png", AppStrings.Get("TooltipSelectAll"));
	ConfigureIconButton(deselectButton, "select_none.png", AppStrings.Get("TooltipDeselectAll"));
	ConfigureIconButton(invertSelectionButton, "invert.png", AppStrings.Get("TooltipInvertSelection"));
	ConfigureIconButton(exclusionsButton, "exclude.png", AppStrings.Get("TooltipExclusions"));
	ConfigureIconButton(closeButton, "close.png", AppStrings.Get("TooltipClose"));

	    
	    ConfigureIconButton(
	        settingsButton,
	        "settings.png",
	        AppStrings.Get("TooltipSettings"));

	    settingsButton.Size = new Size(36, 32);
	    settingsButton.Margin = new Padding(3);		    
	    
		var languageMenu = new ToolStripMenuItem(
		    AppStrings.Get("MenuLanguage"));
		
		var frenchLanguageItem = new ToolStripMenuItem(
		    AppStrings.Get("LanguageFrench"));
		
		var englishLanguageItem = new ToolStripMenuItem(
		    AppStrings.Get("LanguageEnglish"));
		
		languageMenu.DropDownItems.Add(frenchLanguageItem);
		languageMenu.DropDownItems.Add(englishLanguageItem);
		
		
		void ChangeLanguage(string language)
		{
		    if (settings.Language == language)
		        return;
		
		    string previousLanguage = settings.Language;
		
		    // Affiche la demande dans la langue choisie,
		    // sans enregistrer le changement pour le moment.
		    AppStrings.SetLanguage(language);
		
		    DialogResult result = MessageBox.Show(
		        AppStrings.Get("LanguageRestartPrompt"),
		        Program.AppName,
		        MessageBoxButtons.YesNoCancel,
		        MessageBoxIcon.Question);
		
		    if (result == DialogResult.Cancel)
		    {
		        // Annulation complète : la langue enregistrée
		        // et la langue utilisée restent inchangées.
		        AppStrings.SetLanguage(previousLanguage);
		        return;
		    }
		
		    // Le choix est confirmé : on enregistre la langue.
		    settings.Language = language;
		    settings.Save();
		
		    if (result == DialogResult.Yes)
		        Application.Restart();
		}

		
		frenchLanguageItem.Click += (_, _) => ChangeLanguage("fr");
		englishLanguageItem.Click += (_, _) => ChangeLanguage("en");
		
		languageMenu.DropDownOpening += (_, _) =>
		{
		    frenchLanguageItem.Checked = settings.Language != "en";
		    englishLanguageItem.Checked = settings.Language == "en";
		};
		
		settingsContextMenu.Items.Add(languageMenu);
		settingsContextMenu.Items.Add(new ToolStripSeparator());
		
		// Thème
		var themeMenu = new ToolStripMenuItem(
		    AppStrings.Get("MenuTheme"));
		
		var whiteThemeItem = new ToolStripMenuItem(
		    AppStrings.Get("ThemeWhite"));
		
		var lightThemeItem = new ToolStripMenuItem(
		    AppStrings.Get("ThemeLight"));
		
		var darkThemeItem = new ToolStripMenuItem(
		    AppStrings.Get("ThemeDark"));
		    
		var draculaThemeItem = new ToolStripMenuItem(
		    AppStrings.Get("ThemeDracula"));
		
		themeMenu.DropDownItems.Add(whiteThemeItem);
		themeMenu.DropDownItems.Add(lightThemeItem);
		themeMenu.DropDownItems.Add(darkThemeItem);
		themeMenu.DropDownItems.Add(draculaThemeItem);

        var savedPalettesMenu = new ToolStripMenuItem(AppStrings.Get("PaletteSavedProfiles"))
        {
            // Un élément initial force WinForms à afficher la flèche du sous-menu
            // dès le démarrage, avant le premier événement DropDownOpening.
        };
        savedPalettesMenu.DropDownItems.Add(new ToolStripMenuItem(AppStrings.Get("PaletteNoSavedProfiles"))
        {
            Enabled = false
        });
        savedPalettesMenu.DropDownOpening += (_, _) =>
        {
            savedPalettesMenu.DropDownItems.Clear();
            bool hasSavedPalettes = false;
            foreach (var entry in settings.CustomPalettes)
            {
                if (entry.Key == "__KlozapPreview__")
                    continue;

                hasSavedPalettes = true;
                string paletteId = entry.Key;
                var paletteItem = new ToolStripMenuItem(entry.Value.Name)
                {
                    Checked = settings.Theme == AppTheme.CustomPrefix + paletteId,
                    CheckOnClick = false
                };
                paletteItem.Click += (_, _) =>
                {
                    settings.ActiveCustomPaletteId = paletteId;
                    ChangeTheme(AppTheme.CustomPrefix + paletteId);
                };
                savedPalettesMenu.DropDownItems.Add(paletteItem);
            }

            if (!hasSavedPalettes)
            {
                savedPalettesMenu.DropDownItems.Add(new ToolStripMenuItem(AppStrings.Get("PaletteNoSavedProfiles"))
                {
                    Enabled = false
                });
            }
        };
        themeMenu.DropDownItems.Add(savedPalettesMenu);
        themeMenu.DropDownItems.Add(new ToolStripSeparator());

        var customPaletteItem = new ToolStripMenuItem(AppStrings.Get("PaletteCustomize"));
        customPaletteItem.Click += (_, _) =>
        {
            string originalTheme = settings.Theme;
            using var editor = new CustomPaletteForm(settings, originalTheme)
            {
                TopMost = TopMost,
                StartPosition = FormStartPosition.Manual
            };

            editor.PreviewRequested += previewPalette =>
            {
                settings.CustomPalettes["__KlozapPreview__"] = previewPalette;
                settings.Theme = AppTheme.CustomPrefix + "__KlozapPreview__";
                ApplyTheme();
                ApplyFontSize(settings.FontSize);
                RefreshApps();
            };
            editor.FormClosed += (_, _) =>
            {
                settings.CustomPalettes.Remove("__KlozapPreview__");
                if (editor.DialogResult != DialogResult.OK)
                {
                    bool originalPaletteStillExists =
                        !originalTheme.StartsWith(AppTheme.CustomPrefix, StringComparison.Ordinal) ||
                        settings.CustomPalettes.ContainsKey(originalTheme.Substring(AppTheme.CustomPrefix.Length));
                    settings.Theme = originalPaletteStillExists ? originalTheme : "Light";
                    if (!originalPaletteStillExists)
                        settings.ActiveCustomPaletteId = null;
                }

                ApplyTheme();
                ApplyFontSize(settings.FontSize);
                RefreshApps();
            };

            Rectangle workingArea = Screen.FromControl(this).WorkingArea;
            int editorX = Bounds.Right + 8;
            if (editorX + editor.Width > workingArea.Right)
                editorX = Bounds.Left - editor.Width - 8;

            editor.Location = new Point(
                Math.Clamp(editorX, workingArea.Left, workingArea.Right - editor.Width),
                Math.Clamp(Bounds.Top, workingArea.Top, workingArea.Bottom - editor.Height));

            if (editor.ShowDialog(this) == DialogResult.OK)
            {
                ApplyTheme();
                ApplyFontSize(settings.FontSize);
                RefreshApps();
            }
        };
        themeMenu.DropDownItems.Add(customPaletteItem);

		void ChangeTheme(string theme)
		{
		    if (settings.Theme == theme)
		        return;
		
		    settings.Theme = theme;
		    settings.Save();
		
		    ApplyTheme();
		    ApplyFontSize(settings.FontSize);
		    RefreshApps();
		}
		
		whiteThemeItem.Click += (_, _) => ChangeTheme(AppTheme.White);
		lightThemeItem.Click += (_, _) => ChangeTheme(AppTheme.Light);
		darkThemeItem.Click += (_, _) => ChangeTheme(AppTheme.Dark);
		draculaThemeItem.Click += (_, _) => ChangeTheme(AppTheme.Dracula);
		
		themeMenu.DropDownOpening += (_, _) =>
		{
		    whiteThemeItem.Checked = settings.Theme == AppTheme.White;
		    lightThemeItem.Checked = settings.Theme == AppTheme.Light;
		    darkThemeItem.Checked = settings.Theme == AppTheme.Dark;
		    draculaThemeItem.Checked = settings.Theme == AppTheme.Dracula;
		};
		
		settingsContextMenu.Items.Add(themeMenu);
		settingsContextMenu.Items.Add(new ToolStripSeparator());

        // Sélection appliquée uniquement au démarrage de Klozap.
        var startupSelectionMenu = new ToolStripMenuItem(AppStrings.Get("MenuStartupSelection"));
        var startupSelectNoneItem = new ToolStripMenuItem(AppStrings.Get("StartupSelectionNone"));
        var startupSelectAllItem = new ToolStripMenuItem(AppStrings.Get("StartupSelectionAll"));

        startupSelectNoneItem.Click += (_, _) =>
        {
            settings.SelectAllAtStartup = false;
            settings.Save();
        };
        startupSelectAllItem.Click += (_, _) =>
        {
            settings.SelectAllAtStartup = true;
            settings.Save();
        };
        startupSelectionMenu.DropDownItems.Add(startupSelectNoneItem);
        startupSelectionMenu.DropDownItems.Add(startupSelectAllItem);
        startupSelectionMenu.DropDownOpening += (_, _) =>
        {
            startupSelectNoneItem.Checked = !settings.SelectAllAtStartup;
            startupSelectAllItem.Checked = settings.SelectAllAtStartup;
        };
        settingsContextMenu.Items.Add(startupSelectionMenu);
        settingsContextMenu.Items.Add(new ToolStripSeparator());

        // Colonnes visibles dans la liste principale.
        var columnsMenu = new ToolStripMenuItem(AppStrings.Get("MenuColumns"));
        var processColumnItem = new ToolStripMenuItem(AppStrings.Get("ColumnProcess"))
        {
            CheckOnClick = true,
            ToolTipText = AppStrings.Get("TooltipColumnProcess")
        };
        var pidColumnItem = new ToolStripMenuItem(AppStrings.Get("ColumnPid"))
        {
            CheckOnClick = true,
            ToolTipText = AppStrings.Get("TooltipColumnPid")
        };
        var memoryColumnItem = new ToolStripMenuItem(AppStrings.Get("ColumnMemory"))
        {
            CheckOnClick = true,
            ToolTipText = AppStrings.Get("TooltipColumnMemory")
        };

        bool synchronizingColumnMenu = false;
        processColumnItem.CheckedChanged += (_, _) =>
        {
            if (synchronizingColumnMenu) return;
            settings.ShowProcessColumn = processColumnItem.Checked;
            grid.Columns["Process"].Visible = settings.ShowProcessColumn;
            UpdateMinimumWidth();
            settings.Save();
        };
        pidColumnItem.CheckedChanged += (_, _) =>
        {
            if (synchronizingColumnMenu) return;
            settings.ShowPidColumn = pidColumnItem.Checked;
            grid.Columns["PID"].Visible = settings.ShowPidColumn;
            UpdateMinimumWidth();
            settings.Save();
        };
        memoryColumnItem.CheckedChanged += (_, _) =>
        {
            if (synchronizingColumnMenu) return;
            settings.ShowMemoryColumn = memoryColumnItem.Checked;
            grid.Columns["Memory"].Visible = settings.ShowMemoryColumn;
            UpdateMinimumWidth();
            settings.Save();
            if (settings.ShowMemoryColumn)
                RefreshMemoryValues();
        };

        columnsMenu.DropDownItems.Add(processColumnItem);
        columnsMenu.DropDownItems.Add(pidColumnItem);
        columnsMenu.DropDownItems.Add(memoryColumnItem);
        columnsMenu.DropDownOpening += (_, _) =>
        {
            synchronizingColumnMenu = true;
            processColumnItem.Checked = settings.ShowProcessColumn;
            pidColumnItem.Checked = settings.ShowPidColumn;
            memoryColumnItem.Checked = settings.ShowMemoryColumn;
            synchronizingColumnMenu = false;
        };
        settingsContextMenu.Items.Add(columnsMenu);
        settingsContextMenu.Items.Add(new ToolStripSeparator());
		
		// Raccourci de fermeture rapide
		var quickCloseShortcutItem = new ToolStripMenuItem(
		    AppStrings.Get("MenuCreateQuickCloseShortcut"));

		var quickCloseWithConfirmationItem = new ToolStripMenuItem(
		    AppStrings.Get("QuickCloseWithConfirmation"));
		var quickCloseWithoutConfirmationItem = new ToolStripMenuItem(
		    AppStrings.Get("QuickCloseWithoutConfirmation"));
		var quickForceKillItem = new ToolStripMenuItem(
		    AppStrings.Get("QuickCloseForceKill"));

		quickCloseWithConfirmationItem.Click += (_, _) =>
		{
		    CreateQuickCloseShortcut(confirmBeforeClose: true);
		    ClearButtonFocus();
		};
		quickCloseWithoutConfirmationItem.Click += (_, _) =>
		{
		    CreateQuickCloseShortcut(confirmBeforeClose: false);
		    ClearButtonFocus();
		};

		quickCloseShortcutItem.DropDownItems.Add(quickCloseWithConfirmationItem);
		quickCloseShortcutItem.DropDownItems.Add(quickCloseWithoutConfirmationItem);
		quickCloseShortcutItem.DropDownItems.Add(new ToolStripSeparator());
		quickForceKillItem.Click += (_, _) =>
		{
		    CreateQuickCloseShortcut(confirmBeforeClose: false, forceKill: true);
		    ClearButtonFocus();
		};
		quickCloseShortcutItem.DropDownItems.Add(quickForceKillItem);

		// Aide
		var helpMenuItem = new ToolStripMenuItem(
		    AppStrings.Get("MenuHelp"));

		helpMenuItem.Click += (_, _) =>
		{
		    using var form = new HelpForm();
		    form.TopMost = this.TopMost;
		    form.ShowDialog(this);
		    ClearButtonFocus();
		};

		
		// À propos
		var aboutMenuItem = new ToolStripMenuItem(
		    AppStrings.Get("MenuAbout"));

		aboutMenuItem.Click += (_, _) =>
		{
		    using var form = new AboutForm();
		    form.TopMost = this.TopMost;
		    form.ShowDialog(this);
		    ClearButtonFocus();
		};

				
		settingsButton.Click += (_, _) =>
		{
		    settingsContextMenu.Show(
		        settingsButton,
		        new Point(0, settingsButton.Height));
		
		    ClearButtonFocus();
		};

	    
	
	    	
	    refreshButton.Click += (_, _) => { RefreshApps(); ClearButtonFocus(); };
	    selectButton.Click += (_, _) => { SelectAll(true); ClearButtonFocus(); };
	    deselectButton.Click += (_, _) => { SelectAll(false); ClearButtonFocus(); };
	    invertSelectionButton.Click += (_, _) => { InvertSelection(); ClearButtonFocus(); };
	    exclusionsButton.Click += (_, _) => { OpenExclusions(); ClearButtonFocus(); };
	    closeButton.Click += async (_, _) => { await CloseSelectedApps(); ClearButtonFocus(); };
	    
	
	    var toolbar = new FlowLayoutPanel
		{
            Name = "mainToolbar",
		    Dock = DockStyle.Top,
		    AutoSize = true,
		    WrapContents = false,
		    Padding = new Padding(6)
		};
		
		toolbar.Controls.Add(refreshButton);
		toolbar.Controls.Add(selectButton);
		toolbar.Controls.Add(deselectButton);
		toolbar.Controls.Add(invertSelectionButton);
		toolbar.Controls.Add(exclusionsButton);
		toolbar.Controls.Add(new Panel { Size = new Size(36, 1), Margin = new Padding(3) });
		toolbar.Controls.Add(closeButton);
		
		var toolbarSpacer = new Panel
		{
            Name = "toolbarSpacer",
		    Width = 1,
		    Height = 1,
		    Margin = Padding.Empty
		};
		
		toolbar.Controls.Add(toolbarSpacer);
		toolbar.Controls.Add(settingsButton);
		
		toolbar.MouseDown += (_, _) =>
		{
		    grid.ClearSelection();
		    grid.CurrentCell = null;
		};
		
		
		void UpdateMinimumWidth()
		{
		    int gridRequiredWidth = grid.Columns
		        .Cast<DataGridViewColumn>()
		        .Where(column => column.Visible && column.Name != "App")
		        .Sum(column => column.Width)
		        + grid.Columns["App"].MinimumWidth
		        + 24;

            FlowLayoutPanel? mainToolbar = Controls
                .OfType<FlowLayoutPanel>()
                .FirstOrDefault(control => control.Name == "mainToolbar");

            int toolbarRequiredWidth = mainToolbar is null
                ? 0
                : mainToolbar.Padding.Horizontal
                    + mainToolbar.Controls
                        .Cast<Control>()
                        .Where(control => control.Name != "toolbarSpacer")
                        .Sum(control => control.Width + control.Margin.Horizontal);

		    int requiredWidth = Math.Max(350, Math.Max(gridRequiredWidth, toolbarRequiredWidth));
		    MinimumSize = new Size(requiredWidth, MinimumSize.Height);

		    if (Width < requiredWidth)
		        Width = requiredWidth;
		}

		void PositionToolbarSpacer()
		{
		    int usedWidth = 0;

		    foreach (Control control in toolbar.Controls)
		    {
		        if (control == toolbarSpacer || control == settingsButton)
		            continue;

		        usedWidth += control.Width + control.Margin.Horizontal;
		    }

		    int availableWidth = toolbar.ClientSize.Width
		        - toolbar.Padding.Horizontal
		        - usedWidth
		        - settingsButton.Width
		        - settingsButton.Margin.Horizontal;

		    toolbarSpacer.Width = Math.Max(1, availableWidth);
		}

		toolbar.SizeChanged += (_, _) => PositionToolbarSpacer();
	
	    
		var bottom = new Panel
		{
		    Dock = DockStyle.Bottom,
		    Height = 34,
		    Padding = new Padding(8, 0, 8, 0)
		};
		
		infoLabel.AutoSize = false;
		infoLabel.Dock = DockStyle.Fill;
		infoLabel.Padding = new Padding(0, 0, 0, 0);
		infoLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
		infoLabel.Margin = Padding.Empty;
		
		var fontSizeLabel = new Label
		{
		    Text = AppStrings.Get("FontSizeLabel"),
		    Dock = DockStyle.Right,
		    Width = 48,
		    TextAlign = System.Drawing.ContentAlignment.MiddleRight,
		    Padding = new Padding(0, 0, 4, 0)
		};
		
		fontSizeComboBox.Dock = DockStyle.None;
		fontSizeComboBox.Width = 65;
		fontSizeComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
		
		
		var fontSizeMenu = new ToolStripMenuItem(
		    AppStrings.Get("MenuFontSize"));
		
		var fontSizeItems = new Dictionary<int, ToolStripMenuItem>();
		
		foreach (int size in Enumerable.Range(7, 9))
		{
		    var item = new ToolStripMenuItem(size.ToString())
		    {
		        CheckOnClick = false,
		        Tag = size
		    };
		
		    item.Click += (_, _) =>
		    {
		        if (settings.FontSize == size)
		            return;
		
		        settings.FontSize = size;
		        settings.Save();
		
		        ApplyFontSize(size);
		    };
		
		    fontSizeItems.Add(size, item);
		    fontSizeMenu.DropDownItems.Add(item);
		}
		
		fontSizeMenu.DropDownOpening += (_, _) =>
		{
		    foreach (var pair in fontSizeItems)
		        pair.Value.Checked = pair.Key == settings.FontSize;
		};
		
		settingsContextMenu.Items.Add(fontSizeMenu);
		
		
		settingsContextMenu.Items.Add(new ToolStripSeparator());
		
		var alwaysOnTopMenuItem = new ToolStripMenuItem(
		    AppStrings.Get("MenuAlwaysOnTop"))
		{
		    CheckOnClick = true
		};
		
		alwaysOnTopMenuItem.Checked = settings.AlwaysOnTop;
		
		alwaysOnTopMenuItem.CheckedChanged += (_, _) =>
		{
		    settings.AlwaysOnTop = alwaysOnTopMenuItem.Checked;
		    TopMost = settings.AlwaysOnTop;
		    settings.Save();
		};
		
		settingsContextMenu.Items.Add(alwaysOnTopMenuItem);
		settingsContextMenu.Items.Add(new ToolStripSeparator());
		// Snapshot
		var snapshotMenuItem = new ToolStripMenuItem(
		    AppStrings.Get("MenuSnapshot"))
		{
		    Font = new Font(SystemFonts.MenuFont ?? SystemFonts.DefaultFont, FontStyle.Bold)
		};

		snapshotMenuItem.Click += (_, _) =>
		{
		    BeginInvoke(new Action(() =>
		    {
		        RunSnapshotSelection(settings, this);
		        ClearButtonFocus();
		    }));
		};

		settingsContextMenu.Items.Add(snapshotMenuItem);
		settingsContextMenu.Items.Add(new ToolStripSeparator());
		settingsContextMenu.Items.Add(quickCloseShortcutItem);
		settingsContextMenu.Items.Add(new ToolStripSeparator());
		settingsContextMenu.Items.Add(helpMenuItem);
		settingsContextMenu.Items.Add(aboutMenuItem);

		
		bottom.Controls.Add(infoLabel);
		
		bottom.MouseDown += (_, _) =>
		{
		    grid.ClearSelection();
		    grid.CurrentCell = null;
		};
		
		infoLabel.MouseDown += (_, _) =>
		{
		    grid.ClearSelection();
		    grid.CurrentCell = null;
		};
	
	    Controls.Add(grid);
	    Controls.Add(bottom);
	    Controls.Add(toolbar);
        UpdateMinimumWidth();

	    ApplyTheme();
	    ApplyFontSize(settings.FontSize);
	    RefreshApps();
	    if (settings.SelectAllAtStartup)
	        SelectAll(true);

        memoryRefreshTimer.Tick += (_, _) => RefreshMemoryValues();
        memoryRefreshTimer.Start();

        // Conserver le dernier premier plan extérieur à Klozap pendant qu'il est inactif.
        // Le timer continue de tourner lorsque Klozap est actif, sans écraser cette référence.
        foregroundTrackingTimer.Tick += (_, _) =>
        {
            if (!IsHandleCreated || IsDisposed)
                return;

            IntPtr foreground = GetForegroundWindow();
            if (foreground != IntPtr.Zero && foreground != Handle)
                foregroundWindowBeforeActivation = foreground;
        };
        foregroundTrackingTimer.Start();

        windowRefreshTimer.Tick += (_, _) =>
        {
            if (!Visible || closingInProgress)
            {
                return;
            }

            RefreshApps();
        };
        windowRefreshTimer.Start();

        FormClosed += (_, _) =>
        {
            memoryRefreshTimer.Stop();
            windowRefreshTimer.Stop();
            foregroundTrackingTimer.Stop();
        };

	    Shown += (_, _) =>
	    {
	        grid.AutoResizeColumnHeadersHeight();
	        grid.AutoResizeColumns(DataGridViewAutoSizeColumnsMode.AllCells);
	    };
	}

	protected override void OnShown(EventArgs e)
	{
	    base.OnShown(e);
	    AdjustWindowHeight(force: true);
	}
	
	private static string FormatBoolean(bool value)
	{
	    return AppStrings.Get(value ? "BooleanTrue" : "BooleanFalse");
	}
	
	private void CreateQuickCloseShortcut(bool confirmBeforeClose, bool forceKill = false)
	{
	    string? iconPath = null;
	    object? shell = null;
	    object? shortcut = null;
	
	    try
	    {
	        if (forceKill)
	        {
	            DialogResult warning = MessageBox.Show(
	                this,
	                AppStrings.Get("ForceKillShortcutWarning"),
	                AppStrings.Get("ForceKillShortcutTitle"),
	                MessageBoxButtons.YesNo,
	                MessageBoxIcon.Warning,
	                MessageBoxDefaultButton.Button2);

	            if (warning != DialogResult.Yes)
	                return;
	        }

	        using SaveFileDialog dialog = new()
	        {
	            Title = AppStrings.Get("ShortcutSaveTitle"),
	            InitialDirectory = Environment.GetFolderPath(
	                Environment.SpecialFolder.DesktopDirectory),
	            FileName = forceKill
                ? "CloseFORCE.lnk"
                : confirmBeforeClose ? "CleanButton.lnk" : "CloseButton.lnk",
	            Filter = "Raccourcis Windows (*.lnk)|*.lnk",
	            DefaultExt = "lnk",
	            AddExtension = true,
	            OverwritePrompt = false
	        };
	
	        if (dialog.ShowDialog(this) != DialogResult.OK)
	            return;
	
	        string shortcutPath = dialog.FileName;
	
	        if (File.Exists(shortcutPath))
	        {
	            DialogResult answer = MessageBox.Show(
	                this,
	                AppStrings.Get("ShortcutOverwritePrompt"),
	                AppStrings.Get("ShortcutSaveTitle"),
	                MessageBoxButtons.YesNo,
	                MessageBoxIcon.Warning);
	
	            if (answer != DialogResult.Yes)
	                return;
	        }
	
	        string iconDirectory = Path.Combine(
	            Environment.GetFolderPath(
	                Environment.SpecialFolder.LocalApplicationData),
	            "Klozap");
	
	        Directory.CreateDirectory(iconDirectory);
	
	        string iconFileName = forceKill
	            ? "closeforce.ico"
	            : confirmBeforeClose ? "closeall.ico" : "closeallred.ico";
	        iconPath = Path.Combine(iconDirectory, iconFileName);
	
	        string resourceName = $"CloseAllApps.{iconFileName}";
	
	        using (Stream? resource = typeof(MainForm).Assembly
	            .GetManifestResourceStream(resourceName))
	        {
	            if (resource is null)
	            {
	                throw new InvalidOperationException(
	                    string.Format(
	                        AppStrings.Get("MissingResourceError"),
	                        resourceName));
	            }
	
	            using FileStream output = new(
	                iconPath,
	                FileMode.Create,
	                FileAccess.Write,
	                FileShare.None);
	
	            resource.CopyTo(output);
	        }
	
	        Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
	
	        if (shellType is null)
	        {
	            throw new InvalidOperationException(
	                "WScript.Shell est indisponible.");
	        }
	
	        shell = Activator.CreateInstance(shellType);
	
	        if (shell is null)
	        {
	            throw new InvalidOperationException(
	                "Impossible d'initialiser WScript.Shell.");
	        }
	
	        dynamic shellObject = shell;
	        shortcut = shellObject.CreateShortcut(shortcutPath);
	
	        dynamic shortcutObject = shortcut;
	
	        shortcutObject.TargetPath = Application.ExecutablePath;
	        shortcutObject.Arguments = forceKill
            ? "--quick-kill-processes"
            : confirmBeforeClose
                ? "--quick-close-all"
                : "--quick-close-all-no-confirm";
	        shortcutObject.WorkingDirectory =
	            Path.GetDirectoryName(Application.ExecutablePath)!;
	        shortcutObject.IconLocation = iconPath + ",0";
	        shortcutObject.Description = forceKill
	            ? AppStrings.Get("QuickCloseForceKill")
	            : AppStrings.Get("MenuCreateQuickCloseShortcut");
	
	        shortcutObject.Save();
	
	        MessageBox.Show(
	            this,
	            AppStrings.Get("ShortcutCreated"),
	            Program.AppName,
	            MessageBoxButtons.OK,
	            MessageBoxIcon.Information);
	    }
	    catch (Exception ex)
	    {
	        MessageBox.Show(
	            this,
	            string.Format(
	                AppStrings.Get("ShortcutCreateError")
	                    .Replace("\\n", Environment.NewLine),
	                ex.Message),
	            AppStrings.Get("ShortcutErrorTitle"),
	            MessageBoxButtons.OK,
	            MessageBoxIcon.Error);
	    }
	    finally
	    {
	        if (shortcut is not null &&
	            Marshal.IsComObject(shortcut))
	        {
	            Marshal.FinalReleaseComObject(shortcut);
	        }
	
	        if (shell is not null &&
	            Marshal.IsComObject(shell))
	        {
	            Marshal.FinalReleaseComObject(shell);
	        }
	    }
	}	
	
	private Image LoadToolbarIcon(string fileName)
	{
	    string resourceName = $"CloseAllApps.{fileName}";
	
	    using Stream? stream = typeof(MainForm).Assembly
	        .GetManifestResourceStream(resourceName);
	
	    if (stream is null)
	        throw new InvalidOperationException(
	            string.Format(
	                AppStrings.Get("MissingResourceError"),
	                resourceName));
	
	    using Image source = Image.FromStream(stream);
	
	    Bitmap icon = new(20, 20);
	
	    using (Graphics graphics = Graphics.FromImage(icon))
	    {
	        graphics.InterpolationMode =
	            System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
	        graphics.SmoothingMode =
	            System.Drawing.Drawing2D.SmoothingMode.HighQuality;
	        graphics.PixelOffsetMode =
	            System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
	
	        graphics.Clear(Color.Transparent);
	        graphics.DrawImage(source, new Rectangle(0, 0, 20, 20));
	    }
	
	    toolbarIcons.Add(icon);
	    return icon;
	}
	
	private void ConfigureIconButton(
	    Button button,
	    string fileName,
	    string tooltip)
	{
	    button.Text = "";
	    button.FlatStyle = FlatStyle.Flat;
	    button.FlatAppearance.BorderSize = 0;
	    button.Image = LoadToolbarIcon(fileName);
	    button.ImageAlign = System.Drawing.ContentAlignment.MiddleCenter;
	    button.TextImageRelation = TextImageRelation.Overlay;
	    button.AutoSize = false;
	    button.Size = new Size(36, 32);
	    button.Margin = new Padding(3);
	    button.Padding = new Padding(3);
	    button.AccessibleName = tooltip;
	
	    toolbarToolTip.SetToolTip(button, tooltip);
	}
	
	private void ApplyToolbarIcons()
	{
	    var icons = new (Button Button, string Normal, string Dark)[]
	    {
	        (refreshButton, "reload.png", "reloadb.png"),
	        (selectButton, "select_all.png", "select_allb.png"),
	        (deselectButton, "select_none.png", "select_noneb.png"),
	        (invertSelectionButton, "invert.png", "invertb.png"),
	        (exclusionsButton, "exclude.png", "excludeb.png"),
	        (settingsButton, "settings.png", "settingsb.png")
	    };
	
	    bool darkTheme = AppTheme.GetPalette(settings.Theme, settings).IsDark;
	
	    foreach (var item in icons)
	    {
	        string fileName = darkTheme ? item.Dark : item.Normal;
	
	        Image? oldImage = item.Button.Image;
	        Image newImage = LoadToolbarIcon(fileName);
	
	        item.Button.Image = newImage;
	
	        if (oldImage != null)
	        {
	            toolbarIcons.Remove(oldImage);
	            oldImage.Dispose();
	        }
	    }
	}
	
	private void ClearButtonFocus()
		{
		    grid.Focus();
		}

    private Image GetProcessIcon(string? executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
            return genericProcessIcon;

        if (processIconCache.TryGetValue(
            executablePath,
            out Image? cachedIcon))
        {
            return cachedIcon ?? genericProcessIcon;
        }

        try
        {
            using Icon? icon = Icon.ExtractAssociatedIcon(executablePath);

            if (icon is null)
            {
                processIconCache[executablePath] = null;
                return genericProcessIcon;
            }

            Image image = icon.ToBitmap();
            processIconCache[executablePath] = image;

            return image;
        }
        catch
        {
            // Le chemin est inaccessible ou l'icône ne peut pas être extraite.
            processIconCache[executablePath] = null;
            return genericProcessIcon;
        }
    }
    
	    private void Grid_CellPainting(
	    object? sender,
	    DataGridViewCellPaintingEventArgs e)
	{
	    if (e.RowIndex < 0 ||
	        e.ColumnIndex < 0 ||
	        grid.Columns[e.ColumnIndex].Name != "Selected" ||
	        grid.Rows[e.RowIndex].Tag is not GroupInfo)
	        return;
	
	    bool isChecked = Convert.ToBoolean(e.FormattedValue ?? false);
	
	    CheckBoxState state = isChecked
	        ? CheckBoxState.CheckedNormal
	        : CheckBoxState.UncheckedNormal;
	
	    Graphics? graphics = e.Graphics;

		if (graphics is null)
		    return;
		
		Size glyphSize = CheckBoxRenderer.GetGlyphSize(graphics, state);
	
	    Rectangle glyphBounds = new(
	        e.CellBounds.Left + (e.CellBounds.Width - glyphSize.Width) / 2,
	        e.CellBounds.Top + (e.CellBounds.Height - glyphSize.Height) / 2,
	        glyphSize.Width,
	        glyphSize.Height);
	
	    
	    Color boxColor;
	    Color borderColor;
	    Color checkColor;
	
	    if (settings.Theme == AppTheme.Dark)
	    {
	        boxColor = AppTheme.DarkGridBackColor;
	        borderColor = AppTheme.DarkForeColor;
	        checkColor = AppTheme.DarkForeColor;
	    }
	    else if (settings.Theme == AppTheme.Dracula)
	    {
	        boxColor = AppTheme.DraculaProcessColor;
	        borderColor = AppTheme.DraculaForeColor;
	        checkColor = AppTheme.DraculaForeColor;
	    }
	    else if (settings.Theme == AppTheme.White)
	    {
	        boxColor = SystemColors.Window;
	        borderColor = SystemColors.ControlDark;
	        checkColor = SystemColors.ControlText;
	    }
	    else
	    {
	        boxColor = Color.FromArgb(188, 220, 244);
	        borderColor = Color.FromArgb(105, 105, 105);
	        checkColor = Color.FromArgb(45, 45, 45);
	    }
	
	    using SolidBrush boxBrush = new(boxColor);
	    using Pen borderPen = new(borderColor, 1.5f);
	
	    e.PaintBackground(e.CellBounds, true);
	    graphics.FillRectangle(boxBrush, glyphBounds);
	
	    graphics.DrawRectangle(
	        borderPen,
	        glyphBounds.X,
	        glyphBounds.Y,
	        glyphBounds.Width - 1,
	        glyphBounds.Height - 1);
	
	    if (isChecked)
	    {
	        using Pen checkPen = new(checkColor, 2f);
	
	        graphics.DrawLines(
	            checkPen,
	            new[]
	            {
	                new Point(
	                    glyphBounds.Left + 3,
	                    glyphBounds.Top + glyphBounds.Height / 2),
	                new Point(
	                    glyphBounds.Left + glyphBounds.Width / 2 - 1,
	                    glyphBounds.Bottom - 4),
	                new Point(
	                    glyphBounds.Right - 3,
	                    glyphBounds.Top + 3)
	            });
	    }

	
	    e.Paint(e.ClipBounds, DataGridViewPaintParts.Border);
	
	    e.Handled = true;
	}

    
    private void Grid_RowPostPaint(
	    object? sender,
	    DataGridViewRowPostPaintEventArgs e)
	{
	    if (e.RowIndex < 0 ||
	        grid.Rows[e.RowIndex].Tag is not GroupInfo)
	        return;
	
	    DataGridViewCell cell = grid.Rows[e.RowIndex].Cells["App"];
	
	    Rectangle cellBounds = grid.GetCellDisplayRectangle(
	        cell.ColumnIndex,
	        e.RowIndex,
	        false);
	
	    if (cellBounds.Width <= 0 || cellBounds.Height <= 0)
	        return;
	
	    string text = Convert.ToString(cell.Value) ?? "";
	
	    using Font font = grid.Rows[e.RowIndex].DefaultCellStyle.Font
	        ?? grid.Font;
	
	    Size textSize = TextRenderer.MeasureText(
	        e.Graphics,
	        text,
	        font,
	        new Size(int.MaxValue, cellBounds.Height),
	        TextFormatFlags.SingleLine |
	        TextFormatFlags.NoPadding);
	
	    int startX = cellBounds.Left + 8 + textSize.Width + 10;
	    int endX = cellBounds.Right - 8;
	
	    if (startX >= endX)
	        return;
	
	    int y = cellBounds.Top + cellBounds.Height / 2;
	
	    Color separatorColor = settings.Theme switch
	    {
	        AppTheme.Dark => AppTheme.DarkBorderColor,
	        AppTheme.Dracula => AppTheme.DraculaBorderColor,
	        AppTheme.White => SystemColors.ControlLight,
	        _ => Color.FromArgb(190, 190, 190)
	    };
		
		using Pen separatorPen = new(separatorColor);
	
	    e.Graphics.DrawLine(
	        separatorPen,
	        startX,
	        y,
	        endX,
	        y);
    }    
	
	private void Grid_CellMouseDown(object? sender, DataGridViewCellMouseEventArgs e)
	{
	    if (e.Button != MouseButtons.Right || e.RowIndex < 0)
	        return;
	
	    DataGridViewRow row = grid.Rows[e.RowIndex];
	
	    if (row.Tag is not GroupInfo && row.Tag is not WindowInfo)
	        return;
	
	    grid.ClearSelection();
	    row.Selected = true;
	
	    if (e.ColumnIndex >= 0)
	        grid.CurrentCell = row.Cells[e.ColumnIndex];
	
	    exclusionContextMenu.Items.Clear();
	
	    if (row.Tag is GroupInfo group)
	    {
	        ToolStripMenuItem excludeProcessItem =
	            new(AppStrings.Get("MenuExcludeProcess"));
	
	        excludeProcessItem.Click += (_, _) =>
	            BeginInvoke(new Action(async () =>
	                await ExcludeProcess(group.ProcessName)));
	
	        exclusionContextMenu.Items.Add(excludeProcessItem);
	    }
	    else if (row.Tag is WindowInfo window)
	    {
	        ToolStripMenuItem excludeTitleItem =
	            new(AppStrings.Get("MenuExcludeTitle"));
	
	        excludeTitleItem.Click += (_, _) =>
	            BeginInvoke(new Action(async () =>
	                await ExcludeTitle(window)));
	
	        exclusionContextMenu.Items.Add(excludeTitleItem);

            ToolStripMenuItem customNameItem =
                new(AppStrings.Get("MenuCustomWindowName"));
            customNameItem.Click += (_, _) => EditCustomWindowName(window);
            exclusionContextMenu.Items.Add(customNameItem);
            exclusionContextMenu.Items.Add(new ToolStripSeparator());
	
	        ToolStripMenuItem showItem =
	            new(AppStrings.Get("MenuShowWindow"));
	
	        showItem.Click += async (_, _) =>
	        {
	            // L'action explicite « Afficher » ne doit pas laisser actif
	            // le basculement de réduction du double-clic précédent.
	            lastDoubleClickedWindow = IntPtr.Zero;
	            lastDoubleClickRestored = false;

	            grid.EndEdit();
	            List<WindowInfo> windowsToShow = grid.Rows
	                .Cast<DataGridViewRow>()
	                .Where(candidate => candidate.Tag is WindowInfo &&
	                    Convert.ToBoolean(candidate.Cells["Selected"].Value ?? false))
	                .Select(candidate => (WindowInfo)candidate.Tag!)
	                .ToList();

	            if (windowsToShow.Count == 0)
	                windowsToShow.Add(window);

	            foreach (WindowInfo selectedWindow in windowsToShow)
	                await BringWindowToFront(selectedWindow);
	        };
	
	        exclusionContextMenu.Items.Add(showItem);
	
	        ToolStripMenuItem diagnoseItem =
	            new(AppStrings.Get("MenuWindowInfo"));
	
	        diagnoseItem.Click += (_, _) =>
	            DiagnoseWindow(window);
	
	        exclusionContextMenu.Items.Add(diagnoseItem);
	        
	        
	        ToolStripMenuItem processWindowsItem =
	            new(AppStrings.Get("MenuProcessWindows"));

	        processWindowsItem.Click += (_, _) =>
	        DiagnoseProcessWindows(window);

	        exclusionContextMenu.Items.Add(processWindowsItem);
	    }
	
	    exclusionContextMenu.Show(
	        grid,
	        grid.PointToClient(Cursor.Position));
	}	
	
	    private static string GetCustomWindowNameKey(WindowInfo window)
    {
        string executablePath = window.ExecutablePath ?? window.ProcessName;
        try
        {
            executablePath = System.IO.Path.GetFullPath(executablePath);
        }
        catch
        {
            // Le nom du processus sert de repli si le chemin n'est pas disponible.
        }

        return executablePath.ToUpperInvariant() + "\n" + window.Title;
    }

    private void Grid_CellMouseEnterForCustomTitle(object? sender, DataGridViewCellEventArgs e)
    {
        customWindowNameToolTip.Hide(grid);

        if (e.RowIndex < 0 || e.ColumnIndex != 2 ||
            grid.Rows[e.RowIndex].Tag is not WindowInfo window)
            return;

        string key = GetCustomWindowNameKey(window);
        if (!settings.CustomWindowNames.TryGetValue(key, out string? alias) ||
            string.IsNullOrWhiteSpace(alias))
            return;

        // Place l'infobulle sous la cellule plutôt que sous le pointeur :
        // sinon elle peut intercepter le survol et provoquer un clignotement.
        Rectangle cellBounds = grid.GetCellDisplayRectangle(e.ColumnIndex, e.RowIndex, true);
        Point tooltipLocation = new(cellBounds.Left + 12, cellBounds.Bottom + 2);
        customWindowNameToolTip.Show(window.Title, grid, tooltipLocation, 5000);
    }

    private void EditCustomWindowName(WindowInfo window)
    {
        string key = GetCustomWindowNameKey(window);
        settings.CustomWindowNames.TryGetValue(key, out string? currentName);

        using Form dialog = new()
        {
            Text = AppStrings.Get("CustomWindowNameTitle"),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
            TopMost = this.TopMost,
            AutoScaleMode = AutoScaleMode.Dpi,
            ClientSize = new Size(440, 150),
            BackColor = BackColor,
            ForeColor = ForeColor
        };

        Label originalTitleLabel = new()
        {
            Text = AppStrings.Get("CustomWindowNameOriginal") + Environment.NewLine + window.Title,
            AutoSize = false,
            Location = new Point(12, 12),
            Size = new Size(416, 42),
            AutoEllipsis = true
        };

        TextBox nameBox = new()
        {
            Text = currentName ?? string.Empty,
            Location = new Point(12, 62),
            Size = new Size(416, 24),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };


        Button resetButton = new()
        {
            Text = AppStrings.Get("CustomWindowNameResetOpenButton"),
            AutoSize = true,
            Location = new Point(12, 108),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Left
        };

        resetButton.Click += (_, _) =>
        {
            bool currentAliasWasSaved = settings.CustomWindowNames.ContainsKey(key);
            using CustomWindowNameResetForm resetForm = new(AppStrings.Get, settings);
            if (resetForm.ShowDialog(dialog) == DialogResult.OK)
            {
                RefreshApps();

                if (currentAliasWasSaved && !settings.CustomWindowNames.ContainsKey(key))
                {
                    currentName = null;
                    nameBox.Clear();
                }
            }
        };

        Button cancelButton = new()
        {
            Text = AppStrings.Get("ButtonCancel"),
            DialogResult = DialogResult.Cancel,
            AutoSize = true,
            Location = new Point(254, 108),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right
        };

        Button saveButton = new()
        {
            Text = AppStrings.Get("ButtonSave"),
            AutoSize = true,
            Location = new Point(342, 108),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right
        };

        saveButton.Click += (_, _) =>
        {
            string newName = nameBox.Text.Trim();

            try
            {
                if (newName.Length == 0)
                    settings.CustomWindowNames.Remove(key);
                else
                    settings.CustomWindowNames[key] = newName;

                settings.Save();
                dialog.DialogResult = DialogResult.OK;
                dialog.Close();
            }
            catch (Exception ex)
            {
                if (string.IsNullOrWhiteSpace(currentName))
                    settings.CustomWindowNames.Remove(key);
                else
                    settings.CustomWindowNames[key] = currentName;

                MessageBox.Show(
                    dialog,
                    ex.Message,
                    Program.AppName,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        };

        dialog.Controls.Add(originalTitleLabel);
        dialog.Controls.Add(nameBox);
        dialog.Controls.Add(resetButton);
        dialog.Controls.Add(cancelButton);
        dialog.Controls.Add(saveButton);
        dialog.AcceptButton = saveButton;
        dialog.CancelButton = cancelButton;

        if (settings.Theme is AppTheme.Dark or AppTheme.Dracula)
        {
            Color borderColor = settings.Theme == AppTheme.Dracula
                ? AppTheme.DraculaBorderColor
                : AppTheme.DarkBorderColor;

            foreach (Button button in new[] { saveButton, cancelButton, resetButton })
            {
                button.FlatStyle = FlatStyle.Flat;
                button.FlatAppearance.BorderColor = borderColor;
            }

            nameBox.BackColor = settings.Theme == AppTheme.Dracula
                ? AppTheme.DraculaBackColor
                : AppTheme.DarkBackColor;
            nameBox.ForeColor = ForeColor;
        }

        nameBox.SelectAll();
        if (dialog.ShowDialog(this) == DialogResult.OK)
            RefreshApps();
    }

private async Task BringWindowToFront(WindowInfo window)
	{
	    if (!IsWindow(window.Handle))
	        return;
	
	    GetWindowThreadProcessId(window.Handle, out uint processId);
	
	    if (processId != (uint)window.ProcessId)
	        return;
	
	    // Ne restaurer que les fenêtres minimisées : SW_RESTORE sur une
	    // fenêtre maximisée la ramènerait à sa taille normale.
	    if (IsIconic(window.Handle))
	        ShowWindowAsync(window.Handle, 9); // SW_RESTORE
	
	    SetForegroundWindow(window.Handle);
	
	    await Task.Delay(300);
	}
		
	private void DiagnoseWindow(WindowInfo window)
	{
	    StringBuilder className = new(256);
	    GetClassName(window.Handle, className, className.Capacity);
	
	    bool valid = IsWindow(window.Handle);
	    bool minimized = valid && IsIconic(window.Handle);
	    bool visible = valid && IsWindowVisible(window.Handle);
	
	    MessageBox.Show(
	        string.Format(AppStrings.Get("WindowInfoWindowTitle"), window.Title) + "\n" +
	        string.Format(AppStrings.Get("WindowInfoProcess"), window.ProcessName) + "\n" +
	        string.Format(AppStrings.Get("WindowInfoPid"), window.ProcessId) + "\n" +
	        string.Format(AppStrings.Get("WindowInfoHandle"), window.Handle.ToInt64()) + "\n" +
	        string.Format(AppStrings.Get("WindowInfoValid"), FormatBoolean(valid)) + "\n" +
	        string.Format(AppStrings.Get("WindowInfoVisible"), FormatBoolean(visible)) + "\n" +
	        string.Format(AppStrings.Get("WindowInfoMinimized"), FormatBoolean(minimized)) + "\n" +
	        string.Format(AppStrings.Get("WindowInfoClass"), className),
	        string.Format(AppStrings.Get("WindowInfoTitle"), window.Title),
	        MessageBoxButtons.OK,
	        MessageBoxIcon.Information);
    
	}	
	
	private void DiagnoseProcessWindows(WindowInfo window)
	{
	    List<string> results = new();
	
	    EnumWindows((hWnd, _) =>
	    {
	        GetWindowThreadProcessId(hWnd, out uint processId);
	
	        if (processId != (uint)window.ProcessId)
	            return true;
	
	        StringBuilder title = new(512);
	        GetWindowText(hWnd, title, title.Capacity);
	
	        StringBuilder className = new(256);
	        GetClassName(hWnd, className, className.Capacity);
	
	        bool visible = IsWindowVisible(hWnd);
	        bool minimized = IsIconic(hWnd);
	
	        results.Add(
	            string.Format(
	                AppStrings.Get("ProcessWindowTitle"),
	                title.Length > 0
	                    ? title.ToString()
	                    : AppStrings.Get("ProcessWindowNoTitle")) + "\n" +
	            string.Format(
	                AppStrings.Get("ProcessWindowHandle"),
	                hWnd.ToInt64()) + "\n" +
	            string.Format(
	                AppStrings.Get("ProcessWindowClass"),
	                className) + "\n" +
	            string.Format(
	                AppStrings.Get("ProcessWindowVisible"),
	                FormatBoolean(visible)) + "\n" +
	            string.Format(
	                AppStrings.Get("ProcessWindowMinimized"),
	                FormatBoolean(minimized)) + "\n");
	        return true;
	    }, IntPtr.Zero);
	
	    string message = results.Count > 0
	        ? string.Join("\n--------------------\n", results)
	        : AppStrings.Get("ProcessWindowsNotFound");

	    MessageBox.Show(
	        message,
	        string.Format(
	            AppStrings.Get("ProcessWindowsTitle"),
	            window.ProcessName),
	        MessageBoxButtons.OK,
	        MessageBoxIcon.Information);
	}
	
	
	private DialogResult ShowLocalizedConfirmation(
	    string message,
	    string title,
	    MessageBoxIcon icon)
	{
	    using Form dialog = new Form
	    {
	        Text = title,
	        TopMost = this.TopMost,
	        FormBorderStyle = FormBorderStyle.FixedDialog,
	        StartPosition = FormStartPosition.CenterParent,
	        MinimizeBox = false,
	        MaximizeBox = false,
	        ShowInTaskbar = false,
	        AutoSize = true,
	        AutoSizeMode = AutoSizeMode.GrowAndShrink,
	        Padding = new Padding(12),
	        Font = this.Font
	    };
	
	    PictureBox iconBox = new PictureBox
	    {
	        Size = new Size(32, 32),
	        SizeMode = PictureBoxSizeMode.CenterImage,
	        Image = icon switch
	        {
	            MessageBoxIcon.Warning => SystemIcons.Warning.ToBitmap(),
	            MessageBoxIcon.Question => SystemIcons.Question.ToBitmap(),
	            MessageBoxIcon.Error => SystemIcons.Error.ToBitmap(),
	            _ => SystemIcons.Information.ToBitmap()
	        }
	    };
	
	    Label messageLabel = new Label
	    {
	        Text = message,
	        AutoSize = true,
	        MaximumSize = new Size(480, 0),
	        Margin = new Padding(0, 4, 0, 0)
	    };
	
	    FlowLayoutPanel messagePanel = new FlowLayoutPanel
	    {
	        AutoSize = true,
	        WrapContents = false,
	        Dock = DockStyle.Fill,
	        Margin = new Padding(0)
	    };
	
	    messagePanel.Controls.Add(iconBox);
	    messagePanel.Controls.Add(messageLabel);
	
	    Button yesButton = new Button
	    {
	        Text = AppStrings.Get("ButtonYes"),
	        DialogResult = DialogResult.Yes,
	        AutoSize = true,
	        MinimumSize = new Size(85, 0)
	    };
	
	    Button noButton = new Button
	    {
	        Text = AppStrings.Get("ButtonNo"),
	        DialogResult = DialogResult.No,
	        AutoSize = true,
	        MinimumSize = new Size(85, 0)
	    };
	
	    FlowLayoutPanel buttonsPanel = new FlowLayoutPanel
	    {
	        AutoSize = true,
	        FlowDirection = FlowDirection.RightToLeft,
	        Dock = DockStyle.Fill,
	        Margin = new Padding(0, 12, 0, 0)
	    };
	
	    buttonsPanel.Controls.Add(noButton);
	    buttonsPanel.Controls.Add(yesButton);
	
	    TableLayoutPanel layout = new TableLayoutPanel
	    {
	        AutoSize = true,
	        ColumnCount = 1,
	        RowCount = 2,
	        Dock = DockStyle.Fill,
	        Margin = new Padding(0)
	    };
	
	    layout.Controls.Add(messagePanel, 0, 0);
	    layout.Controls.Add(buttonsPanel, 0, 1);
	
	    dialog.Controls.Add(layout);
	    dialog.AcceptButton = noButton;
	    dialog.CancelButton = noButton;
	
	    dialog.Shown += (_, _) =>
	    {
	        noButton.Focus();
            if (this.TopMost)
            {
                dialog.TopMost = true;
                SetWindowPos(
                    dialog.Handle,
                    HWND_TOPMOST,
                    0,
                    0,
                    0,
                    0,
                    SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                SetForegroundWindow(dialog.Handle);
                dialog.Activate();
            }
	    };
	
	    dialog.ShowDialog(this);
	
	    return dialog.DialogResult;
	}
	


    private async Task ExcludeProcess(string processName)
    {
        if (closingInProgress)
            return;

        DialogResult answer = ShowLocalizedConfirmation(
            string.Format(
                AppStrings.Get("ConfirmProcessExclusion"),
                processName),
            AppStrings.Get("ConfirmExclusionTitle"),
            MessageBoxIcon.Warning);

        if (answer != DialogResult.Yes)
            return;

        if (!exclusions.TryAddProcess(processName + ".exe", out string error))
        {
            MessageBox.Show(
                this,
                string.Format(
                    AppStrings.Get("ExclusionSaveError").Replace("\\n", Environment.NewLine),
                    error),
                AppStrings.Get("ExclusionErrorTitle"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
                        return;
        }

        await Task.Yield();
        RefreshApps();
    }

    
	private async Task ExcludeTitle(WindowInfo window)
	{
	    if (closingInProgress)
	        return;
	
	    string title = window.Title;
	
	    int matchingWindows = grid.Rows
	        .Cast<DataGridViewRow>()
	        .Count(row =>
	            row.Tag is WindowInfo other &&
	            string.Equals(other.Title, title, StringComparison.Ordinal));
	
	    if (matchingWindows > 1)
	    {
	        DialogResult duplicateAnswer = ShowLocalizedConfirmation(
	            string.Format(
	                AppStrings.Get("DuplicateWindowTitleWarning").Replace("\\n", Environment.NewLine),
	                window.ProcessName,
	                title),
	            AppStrings.Get("DuplicateWindowTitleWarningTitle"),
	            MessageBoxIcon.Warning);
	
	        if (duplicateAnswer != DialogResult.Yes)
	            return;
	    }
	
	    DialogResult answer = ShowLocalizedConfirmation(
	        string.Format(
	            AppStrings.Get("ConfirmWindowExclusion").Replace("\\n", Environment.NewLine),
	            title),
	        AppStrings.Get("ConfirmExclusionTitle"),
	        MessageBoxIcon.Question);
	
	    if (answer != DialogResult.Yes)
	        return;
	
	    if (!exclusions.TryAddTitle(title, out string error))
	    {
	        MessageBox.Show(
	            this,
	            string.Format(
	                AppStrings.Get("ExclusionSaveError").Replace("\\n", Environment.NewLine),
	                error),
	            AppStrings.Get("ExclusionErrorTitle"),
	            MessageBoxButtons.OK,
	            MessageBoxIcon.Error);
	        return;
	    }
	
	    await Task.Yield();
	    RefreshApps();
	}


    private void OpenExclusions()
    {
        if (closingInProgress)
            return;

        using ExclusionsForm form = new(exclusions, settings.Theme, settings);
        form.TopMost = this.TopMost;
        if (form.ShowDialog(this) == DialogResult.OK)
            RefreshApps();
    }

    private void SetBusy(bool busy)
    {
        closingInProgress = busy;
        refreshButton.Enabled = !busy;
        selectButton.Enabled = !busy;
        deselectButton.Enabled = !busy;
        invertSelectionButton.Enabled = !busy;
        closeButton.Enabled = !busy;
        exclusionsButton.Enabled = !busy;
    }    
    
	
	private void ApplyFontSize(int size)
	{
	    Font newFont = new(grid.Font.FontFamily, size, grid.Font.Style);
	    Font newGroupFont = new(newFont, FontStyle.Bold);
	
	    Font oldGroupFont = groupFont;
	
	    grid.Font = newFont;
	    groupFont = newGroupFont;
	
	    foreach (DataGridViewRow row in grid.Rows)
	    {
	        if (row.Tag is GroupInfo)
	            row.DefaultCellStyle.Font = groupFont;
	    }
	
	    oldGroupFont.Dispose();
	
	    // Recalculer les dimensions du contenu après chaque changement de police.
	    grid.AutoResizeColumnHeadersHeight();
	    grid.AutoResizeRows(DataGridViewAutoSizeRowsMode.AllCellsExceptHeaders);
	    AdjustWindowSizeForFont();
	    // La prochaine reconstruction de la grille devra également recalculer
	    // la hauteur, même si le nombre de lignes n'a pas changé.
	    _lastAutoSizeRowCount = -1;
	    grid.Invalidate();
	}

	private void AdjustWindowSizeForFont()
	{
	    if (!IsHandleCreated || grid.Columns.Count == 0)
	        return;

	    Rectangle workingArea = Screen.FromControl(this).WorkingArea;
	    int maxWidth = Math.Max(MinimumSize.Width, workingArea.Width - 40);

	    // Mesurer aussi la colonne des titres, normalement en mode Fill,
	    // afin que la fenêtre puisse s'élargir si la police rend le texte plus large.
	    DataGridViewColumn appColumn = grid.Columns["App"];
	    DataGridViewAutoSizeColumnMode previousMode = appColumn.AutoSizeMode;
	    appColumn.AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells;
	    grid.AutoResizeColumns(DataGridViewAutoSizeColumnsMode.AllCells);

	    int columnsWidth = grid.Columns
	        .Cast<DataGridViewColumn>()
	        .Where(column => column.Visible)
	        .Sum(column => column.Width);

	    appColumn.AutoSizeMode = previousMode;

	    int gridFrameWidth = grid.Width - grid.ClientSize.Width;
	    int nonClientWidth = Width - ClientSize.Width;
	    int desiredWidth = Math.Clamp(
	        columnsWidth + gridFrameWidth + nonClientWidth,
	        MinimumSize.Width,
	        maxWidth);

	    // Ne jamais réduire la largeur explicitement choisie par l'utilisateur
	    // lors d'un changement de thème ; élargir seulement si le contenu l'exige.
	    if (desiredWidth > Width)
	        Width = desiredWidth;

	    // Force l'ajustement : le nombre de lignes est inchangé, mais leur taille
	    // et celle des en-têtes peuvent avoir changé avec la police.
	    AdjustWindowHeight(force: true);
	}
	
	
	private void ApplyTheme()
	{
	    AppTheme.Palette palette = AppTheme.GetPalette(settings.Theme, settings);

	    BackColor = palette.FormBackColor;
	    ForeColor = palette.ForeColor;

	    grid.BackgroundColor = palette.GridBackColor;
	    grid.DefaultCellStyle.BackColor = palette.RowBackColor;
	    grid.DefaultCellStyle.ForeColor = palette.WindowTextColor;
	    grid.DefaultCellStyle.SelectionBackColor = palette.SelectionBackColor;
	    grid.DefaultCellStyle.SelectionForeColor = palette.SelectionForeColor;

	    grid.EnableHeadersVisualStyles = palette.UseSystemHeaderVisualStyles;
	    grid.ColumnHeadersDefaultCellStyle.BackColor = palette.HeaderBackColor;
	    grid.ColumnHeadersDefaultCellStyle.ForeColor = palette.HeaderForeColor;
	    grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = palette.HeaderSelectionBackColor;
	    grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = palette.HeaderSelectionForeColor;

	    foreach (Control control in Controls)
	        ApplyThemeToControl(control);

	    ApplyToolbarIcons();

	    Invalidate(true);
	    grid.Invalidate(true);
	}

	private void ApplyThemeToControl(Control control)
	{
	    AppTheme.Palette palette = AppTheme.GetPalette(settings.Theme, settings);

	    if (control is Panel or FlowLayoutPanel)
	    {
	        control.BackColor = palette.FormBackColor;
	        control.ForeColor = palette.ForeColor;
	    }
	    else if (control is Label)
	    {
	        control.ForeColor = palette.ForeColor;
	    }

	    foreach (Control child in control.Controls)
	        ApplyThemeToControl(child);
	}
	
	private static List<WindowInfo> EnumerateEligibleWindows(
	    Exclusions exclusions)
	{
	    var windows = new List<WindowInfo>();
	
	    EnumWindows((hWnd, _) =>
	    {
	        try
	        {
	            if (!IsWindowVisible(hWnd))
	                return true;
	
	            int titleLength = GetWindowTextLength(hWnd);
	
	            if (titleLength <= 0)
	                return true;
	
	            StringBuilder titleBuilder = new(titleLength + 1);
	
	            if (GetWindowText(hWnd, titleBuilder, titleBuilder.Capacity) <= 0)
	                return true;
	
	            string title = titleBuilder.ToString().Trim();
	
	            if (string.IsNullOrWhiteSpace(title))
	                return true;
	
	            GetWindowThreadProcessId(hWnd, out uint processId);
	
	            if (processId == 0 ||
	                processId == (uint)Environment.ProcessId)
	                return true;
	
	            using Process process = Process.GetProcessById((int)processId);
	
	            if (process.HasExited)
	                return true;
	
	            string processName = process.ProcessName;
	
	            if (ProtectedApps.Contains(processName))
	                return true;
	
	            if (exclusions.ContainsTitle(title) ||
	                exclusions.ContainsProcess(processName + ".exe"))
	                return true;
	
	            string? executablePath = null;
	
	            try
	            {
	                executablePath = process.MainModule?.FileName;
	            }
	            catch
	            {
	                // Le chemin peut être inaccessible.
	            }
	
	            windows.Add(new WindowInfo(
	                hWnd,
	                (int)processId,
	                processName,
	                title,
	                executablePath));
	        }
	        catch
	        {
	            // Ignorer les fenêtres ou processus inaccessibles.
	        }
	
	        return true;
	    }, IntPtr.Zero);
	
	    return windows;
	}
	
	internal static void RunSnapshotSelection(AppSettings settings, IWin32Window? owner = null)
	{
	    try
	    {
	        var exclusions = new Exclusions();
	        List<WindowInfo> windows = EnumerateEligibleWindows(exclusions);

	        List<SnapshotCandidate> candidates = SnapshotCandidateDiscovery.Discover(
	            windows.Select(window =>
                {
                    NativeWindowPlacement placement = new()
                    {
                        Length = Marshal.SizeOf<NativeWindowPlacement>()
                    };
                    bool hasPlacement = GetWindowPlacement(window.Handle, ref placement);
                    NativeRect rect = hasPlacement ? placement.NormalPosition : default;
                    return new SnapshotWindow(
                        window.ProcessId,
                        window.ProcessName,
                        window.Title,
                        window.ExecutablePath,
                        hasPlacement ? rect.Left : 0,
                        hasPlacement ? rect.Top : 0,
                        hasPlacement ? Math.Max(0, rect.Right - rect.Left) : 0,
                        hasPlacement ? Math.Max(0, rect.Bottom - rect.Top) : 0,
                        IsIconic(window.Handle),
                        IsZoomed(window.Handle));
                }));

	        using SnapshotSelectionForm form = new(candidates, AppStrings.Get, settings);
            if (owner is null)
                form.ShowDialog();
            else
                form.ShowDialog(owner);

            if (!string.IsNullOrWhiteSpace(form.SnapshotPathToRestore))
            {
                string snapshotPath = form.SnapshotPathToRestore;
                if (owner is MainForm mainForm && !mainForm.IsDisposed)
                {
                    mainForm.BeginInvoke(new Action(async () =>
                        await mainForm.RestoreSnapshotAsync(snapshotPath)));
                }
                else
                {
                    SnapshotShortcutRestoreForm.Run(snapshotPath, settings);
                }
            }
	    }
	    catch (Exception ex)
	    {
	        MessageBox.Show(
	            $"{AppStrings.Get("SnapshotDiscoveryError")}\n\n{ex.Message}",
	            Program.AppName,
	            MessageBoxButtons.OK,
	            MessageBoxIcon.Error);
	    }
	}

	private async Task RestoreSnapshotAsync(string snapshotPath)
	{
	    try
	    {
	        SnapshotValidationResult validation = SnapshotRestoreService.LoadAndValidate(snapshotPath);
	        SnapshotRestoreExecutionResult result = await ActivityIndicatorForm.RunAsync(
	            this,
	            AppStrings.Get("ActivityRestoringSnapshot"),
	            async () =>
	            {
	                HashSet<IntPtr> existingWindowHandles = SnapshotWindowRestorer.CaptureExistingWindowHandles();
	                SnapshotRestoreExecutionResult execution = SnapshotRestoreService.StartEntries(validation.Snapshot);
	                await SnapshotWindowRestorer.RestoreNewWindowsAsync(validation.Snapshot, existingWindowHandles);
	                return execution;
	            });

	        List<string> details = result.Items.Select(item => item.Ignored
	            ? string.Format(AppStrings.Get("SnapshotRestoreItemIgnored"), item.Description)
	            : item.Started
	                ? string.Format(AppStrings.Get("SnapshotRestoreItemSuccess"), item.Description)
	                : string.Format(AppStrings.Get("SnapshotRestoreItemFailure"), item.Description, item.Error ?? string.Empty))
	            .ToList();

	        string summary = string.Format(
	            AppStrings.Get("SnapshotRestoreResultSummary"),
	            result.StartedCount,
	            result.FailedCount,
	            result.IgnoredCount);

	        string message = result.Items.Count == 0
	            ? AppStrings.Get("SnapshotRestoreNoActions")
	            : string.Format(
	                AppStrings.Get("SnapshotRestoreResultDetails"),
	                summary,
	                string.Join(Environment.NewLine, details));

	        MessageBox.Show(
	            this,
	            message,
	            AppStrings.Get("SnapshotRestoreResultTitle"),
	            MessageBoxButtons.OK,
	            result.FailedCount > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
	    }
	    catch (Exception ex)
	    {
	        if (!IsDisposed && !Disposing && IsHandleCreated)
	        {
	            MessageBox.Show(
	                this,
	                string.Format(AppStrings.Get("SnapshotManageValidationError"), ex.Message),
	                AppStrings.Get("SnapshotManageErrorTitle"),
	                MessageBoxButtons.OK,
	                MessageBoxIcon.Error);
	        }
	    }
	    finally
	    {
	        if (!IsDisposed && !Disposing)
	            RefreshApps();
	    }
	}

	internal static void RunQuickInventory()
	{
	    var exclusions = new Exclusions();
	
	    List<WindowInfo> windows = EnumerateEligibleWindows(exclusions)
	        .OrderBy(window => window.ProcessName, StringComparer.OrdinalIgnoreCase)
	        .ThenBy(window => window.ProcessId)
	        .ThenBy(window => window.Title, StringComparer.OrdinalIgnoreCase)
	        .ToList();
	
	    string details = windows.Count == 0
	        ? "Aucune fenêtre admissible détectée."
	        : string.Join(
	            Environment.NewLine,
	            windows.Select(window =>
	                $"{window.ProcessName}.exe | PID {window.ProcessId} | {window.Title}"));
	
	    string report =
	        $"Inventaire Klozap — {windows.Count} fenêtre(s) admissible(s)\n\n" +
	        details;
	
	    using Form form = new()
	    {
	        Text = "Inventaire des fenêtres — Klozap",
	        Width = 900,
	        Height = 650,
	        StartPosition = FormStartPosition.CenterScreen,
	        MinimumSize = new Size(500, 350)
	    };
	
	    TextBox textBox = new()
	    {
	        Multiline = true,
	        ReadOnly = true,
	        ScrollBars = ScrollBars.Both,
	        WordWrap = false,
	        Dock = DockStyle.Fill,
	        Font = new System.Drawing.Font("Consolas", 10),
	        Text = report
	    };
	
	    Button copyButton = new()
	    {
	        Text = "Copier l'inventaire",
	        AutoSize = true
	    };
	
	    Button closeButton = new()
	    {
	        Text = "Fermer",
	        AutoSize = true
	    };
	
	    copyButton.Click += (_, _) =>
	    {
	        Clipboard.SetText(report);
	        MessageBox.Show(
	            "Inventaire copié dans le presse-papiers.",
	            Program.AppName,
	            MessageBoxButtons.OK,
	            MessageBoxIcon.Information);
	    };
	
	    closeButton.Click += (_, _) => form.Close();
	
	    FlowLayoutPanel buttons = new()
	    {
	        Dock = DockStyle.Bottom,
	        AutoSize = true,
	        FlowDirection = FlowDirection.RightToLeft,
	        Padding = new Padding(8)
	    };
	
	    buttons.Controls.Add(closeButton);
	    buttons.Controls.Add(copyButton);
	
	    form.Controls.Add(textBox);
	    form.Controls.Add(buttons);
	
	    form.ShowDialog();
	}
	
	private static HashSet<int> FindProcessesWithExcludedWindows(Exclusions exclusions)
	{
	    HashSet<int> excludedProcessIds = new();

	    EnumWindows((hWnd, _) =>
	    {
	        try
	        {
	            if (!IsWindowVisible(hWnd))
	                return true;

	            int titleLength = GetWindowTextLength(hWnd);
	            if (titleLength <= 0)
	                return true;

	            StringBuilder titleBuilder = new(titleLength + 1);
	            if (GetWindowText(hWnd, titleBuilder, titleBuilder.Capacity) <= 0)
	                return true;

	            string title = titleBuilder.ToString().Trim();
	            if (string.IsNullOrWhiteSpace(title))
	                return true;

	            GetWindowThreadProcessId(hWnd, out uint processId);
	            if (processId == 0 || processId == (uint)Environment.ProcessId)
	                return true;

	            using Process process = Process.GetProcessById((int)processId);
	            if (process.HasExited)
	                return true;

	            string processName = process.ProcessName;
	            if (ProtectedApps.Contains(processName) ||
	                exclusions.ContainsTitle(title) ||
	                exclusions.ContainsProcess(processName + ".exe"))
	            {
	                excludedProcessIds.Add((int)processId);
	            }
	        }
	        catch
	        {
	            // Une fenêtre inaccessible ne doit pas interrompre l'inventaire.
	        }

	        return true;
	    }, IntPtr.Zero);

	    return excludedProcessIds;
	}

	internal static void RunQuickKillProcesses()
	{
	    var exclusions = new Exclusions();
	    HashSet<int> excludedProcessIds = FindProcessesWithExcludedWindows(exclusions);
	    List<WindowInfo> windows = EnumerateEligibleWindows(exclusions)
	        .Where(window => !excludedProcessIds.Contains(window.ProcessId))
	        .ToList();

	    var targets = windows
	        .GroupBy(window => window.ProcessId)
	        .Select(group => group.First())
	        .ToList();

	    foreach (WindowInfo window in targets)
	    {
	        try
	        {
	            using Process process = Process.GetProcessById(window.ProcessId);
	            if (process.HasExited ||
	                ProtectedApps.Contains(process.ProcessName) ||
	                !string.Equals(process.ProcessName, window.ProcessName, StringComparison.OrdinalIgnoreCase))
	            {
	                continue;
	            }

	            process.Kill();
	        }
	        catch
	        {
	            // Processus déjà terminé, inaccessible ou protégé par Windows.
	            // Le raccourci fonctionne silencieusement, sans fenêtre de bilan.
	        }
	    }
	}

	internal static void RunQuickCloseAll(bool confirmBeforeClose = true)
	{
	    // Le raccourci doit disposer d'une boucle de messages WinForms pour
	    // afficher l'indicateur pendant les opérations asynchrones.
	    using Form dispatcher = new()
	    {
	        ShowInTaskbar = false,
	        FormBorderStyle = FormBorderStyle.None,
	        WindowState = FormWindowState.Minimized,
	        ShowIcon = false,
	        Opacity = 0
	    };

	    dispatcher.Shown += async (_, _) =>
	    {
	        try
	        {
	            await RunQuickCloseAllAsync(confirmBeforeClose);
	        }
	        finally
	        {
	            if (!dispatcher.IsDisposed)
	                dispatcher.Close();
	        }
	    };

	    Application.Run(dispatcher);
	}

	internal static async Task RunQuickCloseAllAsync(bool confirmBeforeClose = true)
	{
	    var exclusions = new Exclusions();
	
	    List<WindowInfo> windows = EnumerateEligibleWindows(exclusions)
	        .OrderBy(window => window.ProcessName, StringComparer.OrdinalIgnoreCase)
	        .ThenBy(window => window.ProcessId)
	        .ThenBy(window => window.Title, StringComparer.OrdinalIgnoreCase)
	        .ToList();
	
	    if (windows.Count == 0)
	    {
	        MessageBox.Show(
	            "Aucune fenêtre admissible à fermer.",
	            Program.AppName,
	            MessageBoxButtons.OK,
	            MessageBoxIcon.Information);
	        return;
	    }
	
	    string details = string.Join(
	        Environment.NewLine,
	        windows.Select(window =>
	            $"{window.ProcessName}.exe | PID {window.ProcessId} | {window.Title}"));
	
	    if (confirmBeforeClose)
	    {
	        DialogResult answer = MessageBox.Show(
	            $"Klozap a recensé {windows.Count} fenêtre(s) admissible(s).\n\n" +
	            details +
	            "\n\nChaque fenêtre recevra une demande de fermeture normale. " +
	            "Les applications pourront demander confirmation pour les modifications non enregistrées.\n\n" +
	            "Continuer ?",
	            Program.AppName,
	            MessageBoxButtons.YesNo,
	            MessageBoxIcon.Warning);

	        if (answer != DialogResult.Yes)
	            return;
	    }
	
	    await ActivityIndicatorForm.RunAsync(
	        owner: null,
	        AppStrings.Get("ActivityClosingWindows"),
	        async () =>
	        {
	            List<WindowInfo> requestedWindows = new();

	            // Envoie d'abord toutes les demandes de fermeture, sans attendre
	            // la disparition de chaque fenêtre l'une après l'autre.
	            foreach (WindowInfo window in windows)
	            {
	                if (RequestWindowClose(window))
	                    requestedWindows.Add(window);
	            }

	            // Le raccourci global privilégie la réactivité : une fenêtre qui
	            // disparaît ou se masque après WM_CLOSE n'est plus attendue.
	            // Une fenêtre encore visible n'est attendue que 5 secondes.
	            await Task.WhenAll(
	                requestedWindows.Select(WaitForQuickCloseAsync));
	        });

	    List<WindowInfo> remaining = new();

	    foreach (WindowInfo window in windows)
	    {
	        if (!IsWindow(window.Handle) ||
	            !IsWindowVisible(window.Handle))
	            continue;

	        GetWindowThreadProcessId(window.Handle, out uint currentProcessId);

	        if (currentProcessId == (uint)window.ProcessId)
	            remaining.Add(window);
	    }

	    int completedCount = windows.Count - remaining.Count;
	    string result = remaining.Count == 0
	        ? $"Les {windows.Count} fenêtre(s) recensée(s) ont disparu ou ont été masquées."
	        : $"{completedCount} fenêtre(s) ont disparu ou ont été masquées.\n\n" +
	          $"{remaining.Count} fenêtre(s) sont encore visibles après le délai d'attente de 5 secondes :\n\n" +
	          string.Join(
	              Environment.NewLine,
	              remaining.Select(window =>
	                  $"{window.ProcessName}.exe | PID {window.ProcessId} | {window.Title}"));

	    MessageBox.Show(
	        result,
	        Program.AppName,
	        MessageBoxButtons.OK,
	        remaining.Count == 0
	            ? MessageBoxIcon.Information
	            : MessageBoxIcon.Warning);
	}
	
		
	internal static async Task RunQuickCloseAsync()
	{
	    var exclusions = new Exclusions();
	
	    List<WindowInfo> windows = EnumerateEligibleWindows(exclusions)
	        .Where(window => string.Equals(
	            window.ProcessName,
	            "notepad",
	            StringComparison.OrdinalIgnoreCase))
	        .ToList();
	
	    if (windows.Count == 0)
	    {
	        MessageBox.Show(
	            "Aucune fenêtre du Bloc-notes à fermer.",
	            Program.AppName,
	            MessageBoxButtons.OK,
	            MessageBoxIcon.Information);
	        return;
	    }
	
	    string details = string.Join(
	        Environment.NewLine,
	        windows.Select(window =>
	            $"{window.ProcessId} — {window.Title}"));
	
	    DialogResult answer = MessageBox.Show(
	        $"Fermer normalement les {windows.Count} fenêtre(s) du Bloc-notes suivantes ?\n\n" +
	        details +
	        "\n\nLe Bloc-notes pourra demander confirmation si nécessaire.",
	        Program.AppName,
	        MessageBoxButtons.YesNo,
	        MessageBoxIcon.Question);
	
	    if (answer != DialogResult.Yes)
	        return;
	
	    foreach (WindowInfo window in windows)
	        await CloseWindow(window);
	
	    List<WindowInfo> remaining =
	        EnumerateEligibleWindows(new Exclusions())
	            .Where(window => string.Equals(
	                window.ProcessName,
	                "notepad",
	                StringComparison.OrdinalIgnoreCase))
	            .ToList();
	
	    MessageBox.Show(
	        remaining.Count == 0
	            ? "Toutes les fenêtres recensées ont disparu."
	            : $"{remaining.Count} fenêtre(s) du Bloc-notes sont encore détectées :\n\n" +
	              string.Join(
	                  Environment.NewLine,
	                  remaining.Select(window =>
	                      $"{window.ProcessId} — {window.Title}")),
	        Program.AppName,
	        MessageBoxButtons.OK,
	        remaining.Count == 0
	            ? MessageBoxIcon.Information
	            : MessageBoxIcon.Warning);
	}


    internal void RefreshApps()
	{
	    if (closingInProgress)
	        return;

        var selectedWindows = grid.Rows
            .Cast<DataGridViewRow>()
            .Where(row =>
                row.Tag is WindowInfo window &&
                Convert.ToBoolean(row.Cells["Selected"].Value ?? false))
            .Select(row =>
            {
                WindowInfo window = (WindowInfo)row.Tag!;
                return (window.Handle, window.ProcessId);
            })
            .ToHashSet();

        IntPtr currentWindowHandle = IntPtr.Zero;
        int currentWindowProcessId = 0;
        string? currentGroupName = null;
        string? currentColumnName = grid.CurrentCell?.OwningColumn?.Name;

        if (grid.CurrentCell?.OwningRow.Tag is WindowInfo currentWindow)
        {
            currentWindowHandle = currentWindow.Handle;
            currentWindowProcessId = currentWindow.ProcessId;
        }
        else if (grid.CurrentCell?.OwningRow.Tag is GroupInfo currentGroup)
        {
            currentGroupName = currentGroup.ProcessName;
        }

        int firstDisplayedRowIndex = -1;
        IntPtr firstDisplayedWindowHandle = IntPtr.Zero;
        int firstDisplayedWindowProcessId = 0;
        string? firstDisplayedGroupName = null;

        if (grid.Rows.Count > 0)
        {
            try
            {
                firstDisplayedRowIndex = grid.FirstDisplayedScrollingRowIndex;
                if (firstDisplayedRowIndex >= 0 &&
                    firstDisplayedRowIndex < grid.Rows.Count)
                {
                    DataGridViewRow firstRow = grid.Rows[firstDisplayedRowIndex];
                    if (firstRow.Tag is WindowInfo firstWindow)
                    {
                        firstDisplayedWindowHandle = firstWindow.Handle;
                        firstDisplayedWindowProcessId = firstWindow.ProcessId;
                    }
                    else if (firstRow.Tag is GroupInfo firstGroup)
                    {
                        firstDisplayedGroupName = firstGroup.ProcessName;
                    }
                }
            }
            catch (InvalidOperationException)
            {
                // La grille n'est pas encore prête à fournir sa ligne visible.
            }
        }

	    grid.Rows.Clear();
	
	    var groups = new Dictionary<string, List<WindowInfo>>(
	        StringComparer.OrdinalIgnoreCase);
	
	    foreach (WindowInfo window in EnumerateEligibleWindows(exclusions))
	    {
	        if (!groups.TryGetValue(
	            window.ProcessName,
	            out List<WindowInfo>? processWindows))
	        {
	            processWindows = new List<WindowInfo>();
	            groups[window.ProcessName] = processWindows;
	        }
	
	        processWindows.Add(window);
	    }


        int count = 0;

        foreach (var group in groups.OrderBy(
            item => item.Key,
            StringComparer.CurrentCultureIgnoreCase))
        {
            List<WindowInfo> windows = group.Value
                .OrderBy(
                    window => window.Title,
                    StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            int groupIndex = grid.Rows.Add(
            false,
            GetProcessIcon(windows[0].ExecutablePath),
            $"{group.Key} ({windows.Count})",
            "",
            "",
            "");

            DataGridViewRow groupRow = grid.Rows[groupIndex];

            groupRow.Tag = new GroupInfo(group.Key);
            groupRow.DefaultCellStyle.Font = groupFont;

            AppTheme.Palette palette = AppTheme.GetPalette(settings.Theme, settings);
            groupRow.DefaultCellStyle.BackColor = palette.RowBackColor;
            groupRow.DefaultCellStyle.ForeColor = palette.ProcessTextColor;
            groupRow.DefaultCellStyle.SelectionBackColor = palette.SelectionBackColor;
            groupRow.DefaultCellStyle.SelectionForeColor = palette.SelectionForeColor;

            // Aucun fond bleu : la ligne de groupe conserve
            // le fond et les couleurs standards de la grille.

	        foreach (WindowInfo window in windows)
		{
		    int index = grid.Rows.Add(
		        false,
		        DBNull.Value,
		        "    " + (settings.CustomWindowNames.TryGetValue(
                    GetCustomWindowNameKey(window), out string? customName) &&
                    !string.IsNullOrWhiteSpace(customName)
                        ? customName
                        : window.Title),
		        window.ProcessName + ".exe",
		        window.ProcessId,
                "");
		
		    grid.Rows[index].Tag = window;
            grid.Rows[index].DefaultCellStyle.BackColor = palette.RowBackColor;
            grid.Rows[index].DefaultCellStyle.ForeColor = palette.WindowTextColor;
            grid.Rows[index].DefaultCellStyle.SelectionBackColor = palette.SelectionBackColor;
            grid.Rows[index].DefaultCellStyle.SelectionForeColor = palette.SelectionForeColor;
		    count++;
		}
	}
        
    updatingSelection = true;
    try
    {
        foreach (DataGridViewRow row in grid.Rows)
        {
            if (row.Tag is WindowInfo window)
            {
                row.Cells["Selected"].Value =
                    selectedWindows.Contains((window.Handle, window.ProcessId));
            }
        }
    }
    finally
    {
        updatingSelection = false;
    }

    UpdateGroupCheckboxes();

    // Restaure la ligne active et la colonne après la reconstruction de la grille.
    // L'actualisation ne doit ni déplacer le focus au début ni perdre la sélection.
    DataGridViewRow? currentRow = null;
    if (currentWindowHandle != IntPtr.Zero)
    {
        currentRow = grid.Rows
            .Cast<DataGridViewRow>()
            .FirstOrDefault(row =>
                row.Tag is WindowInfo window &&
                window.Handle == currentWindowHandle &&
                window.ProcessId == currentWindowProcessId);
    }
    else if (!string.IsNullOrEmpty(currentGroupName))
    {
        currentRow = grid.Rows
            .Cast<DataGridViewRow>()
            .FirstOrDefault(row =>
                row.Tag is GroupInfo group &&
                string.Equals(group.ProcessName, currentGroupName, StringComparison.OrdinalIgnoreCase));
    }

    grid.ClearSelection();
    if (currentRow != null)
    {
        string columnName = !string.IsNullOrEmpty(currentColumnName) &&
            grid.Columns.Contains(currentColumnName) &&
            grid.Columns[currentColumnName].Visible
                ? currentColumnName
                : "App";
        grid.CurrentCell = currentRow.Cells[columnName];
        currentRow.Selected = true;
    }
    else
    {
        grid.CurrentCell = null;
    }

    if (settings.ShowMemoryColumn)
        RefreshMemoryValues();

    // RefreshApps reconstruit les lignes : recalculer leurs hauteurs après
    // leur création pour éviter une hauteur par défaut incompatible avec la police.
    grid.AutoResizeColumnHeadersHeight();
    grid.AutoResizeRows(DataGridViewAutoSizeRowsMode.AllCellsExceptHeaders);

	infoLabel.Text = string.Format(
	    AppStrings.Get("InfoWindowCount"),
	    count,
	    groups.Count);

	if (Visible)
	    AdjustWindowHeight();

    int targetRowIndex = -1;
    if (firstDisplayedWindowHandle != IntPtr.Zero)
    {
        targetRowIndex = grid.Rows
            .Cast<DataGridViewRow>()
            .Select((row, index) => (row, index))
            .Where(item =>
                item.row.Tag is WindowInfo window &&
                window.Handle == firstDisplayedWindowHandle &&
                window.ProcessId == firstDisplayedWindowProcessId)
            .Select(item => item.index)
            .DefaultIfEmpty(-1)
            .First();
    }
    else if (!string.IsNullOrEmpty(firstDisplayedGroupName))
    {
        targetRowIndex = grid.Rows
            .Cast<DataGridViewRow>()
            .Select((row, index) => (row, index))
            .Where(item =>
                item.row.Tag is GroupInfo group &&
                string.Equals(
                    group.ProcessName,
                    firstDisplayedGroupName,
                    StringComparison.OrdinalIgnoreCase))
            .Select(item => item.index)
            .DefaultIfEmpty(-1)
            .First();
    }

    if (targetRowIndex < 0 && firstDisplayedRowIndex >= 0 && grid.Rows.Count > 0)
        targetRowIndex = Math.Min(firstDisplayedRowIndex, grid.Rows.Count - 1);

    if (targetRowIndex >= 0 && grid.Rows.Count > 0)
    {
        try
        {
            grid.FirstDisplayedScrollingRowIndex = targetRowIndex;
        }
        catch (InvalidOperationException)
        {
            // L'ajustement de la fenêtre peut temporairement empêcher le défilement.
        }
    }
	}
	
	
    private void RefreshMemoryValues()
    {
        if (!grid.Columns.Contains("Memory") || !grid.Columns["Memory"].Visible)
            return;

        // Les lignes de groupe sont actuellement regroupées par nom d'application.
        // On additionne donc chaque PID distinct une seule fois dans chaque groupe.
        var memoryByProcessName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var processIdsByName = grid.Rows
            .Cast<DataGridViewRow>()
            .Where(row => row.Tag is WindowInfo)
            .Select(row => (WindowInfo)row.Tag!)
            .GroupBy(window => window.ProcessName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.Select(window => window.ProcessId).Distinct().ToList(),
                StringComparer.OrdinalIgnoreCase);

        foreach (var group in processIdsByName)
        {
            long totalWorkingSet = 0;
            bool foundProcess = false;

            foreach (int processId in group.Value)
            {
                try
                {
                    using Process process = Process.GetProcessById(processId);
                    if (!process.HasExited)
                    {
                        totalWorkingSet += process.WorkingSet64;
                        foundProcess = true;
                    }
                }
                catch
                {
                    // Le processus a pu se terminer ou devenir inaccessible.
                }
            }

            memoryByProcessName[group.Key] = foundProcess
                ? (totalWorkingSet / (1024d * 1024d)).ToString("N1", CultureInfo.CurrentCulture)
                : "—";
        }

        foreach (DataGridViewRow row in grid.Rows)
        {
            if (row.Tag is GroupInfo group &&
                memoryByProcessName.TryGetValue(group.ProcessName, out string? memory))
            {
                if (!Equals(row.Cells["Memory"].Value, memory))
                    row.Cells["Memory"].Value = memory;
            }
            else if (row.Tag is WindowInfo && !Equals(row.Cells["Memory"].Value, ""))
            {
                // La mesure n'est pas propre à une fenêtre : pas de valeur sur ses lignes.
                row.Cells["Memory"].Value = "";
            }
        }
    }


	private int _lastAutoSizeRowCount = -1;

	private void AdjustWindowHeight(bool force = false)
	{
	    if (!IsHandleCreated)
	        return;
	
	    int rowCount = grid.Rows.Count;
	
	    // Ne pas écraser un redimensionnement manuel si la liste n'a pas changé.
	    if (!force && rowCount == _lastAutoSizeRowCount)
	        return;
	
	    Rectangle workingArea = Screen.FromControl(this).WorkingArea;
	
	    int maxHeight = Math.Max(
	        MinimumSize.Height,
	        workingArea.Height - 80);
	
	    PerformLayout();
	
	    int rowsHeight = grid.Rows
	        .Cast<DataGridViewRow>()
	        .Where(row => row.Visible)
	        .Sum(row => row.Height);
	
	    int toolbarHeight = Controls
	        .OfType<FlowLayoutPanel>()
	        .Where(panel => panel.Visible && panel.Dock == DockStyle.Top)
	        .Sum(panel => panel.Height);

	    int bottomHeight = Controls
	        .OfType<Panel>()
	        .Where(panel => panel.Visible && panel.Dock == DockStyle.Bottom)
	        .Sum(panel => panel.Height);

	    int desiredClientHeight =
	        toolbarHeight +
	        bottomHeight +
	        grid.ColumnHeadersHeight +
	        rowsHeight +
	        12;
	
	    int nonClientHeight = Height - ClientSize.Height;
	
	    int desiredHeight = Math.Clamp(
	        desiredClientHeight + nonClientHeight,
	        MinimumSize.Height,
	        maxHeight);
	
	    _lastAutoSizeRowCount = rowCount;
	
	    // Dès que le nombre de lignes change, ajuster la hauteur précisément.
	    // Une tolérance de deux lignes empêchait l'ajustement à l'ajout d'une seule fenêtre.
	    Height = desiredHeight;
	}



    private void Grid_CellValueChanged(
        object? sender,
        DataGridViewCellEventArgs e)
    {
        if (updatingSelection ||
            e.RowIndex < 0 ||
            e.ColumnIndex < 0 ||
            grid.Columns[e.ColumnIndex].Name != "Selected")
            return;

        DataGridViewRow row = grid.Rows[e.RowIndex];

        if (row.Tag is GroupInfo group)
        {
            bool selected = Convert.ToBoolean(
                row.Cells["Selected"].Value ?? false);

            updatingSelection = true;

            try
            {
                foreach (DataGridViewRow child in grid.Rows)
                {
                    if (child.Tag is WindowInfo window &&
                        string.Equals(
                            window.ProcessName,
                            group.ProcessName,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        child.Cells["Selected"].Value = selected;
                    }
                }
            }
            finally
            {
                updatingSelection = false;
            }

            UpdateGroupCheckboxes();
        }
        else if (row.Tag is WindowInfo)
        {
            UpdateGroupCheckboxes();
        }
    }

    private void UpdateGroupCheckboxes()
    {
        updatingSelection = true;

        try
        {
            foreach (DataGridViewRow row in grid.Rows)
            {
                if (row.Tag is not GroupInfo group)
                    continue;

                List<DataGridViewRow> children = grid.Rows
                    .Cast<DataGridViewRow>()
                    .Where(child =>
                        child.Tag is WindowInfo window &&
                        string.Equals(
                            window.ProcessName,
                            group.ProcessName,
                            StringComparison.OrdinalIgnoreCase))
                    .ToList();

                int selectedCount = children.Count(child =>
                    Convert.ToBoolean(
                        child.Cells["Selected"].Value ?? false));

                row.Cells["Selected"].Value =
                    children.Count > 0 &&
                    selectedCount == children.Count;
            }
        }
        finally
        {
            updatingSelection = false;
        }
    }

    private void SelectAll(bool selected)
    {
        if (closingInProgress)
            return;

        updatingSelection = true;

        try
        {
            foreach (DataGridViewRow row in grid.Rows)
            {
                if (row.Tag is WindowInfo)
                    row.Cells["Selected"].Value = selected;
            }
        }
        finally
        {
            updatingSelection = false;
        }

        UpdateGroupCheckboxes();
        grid.EndEdit();
    }
    
    private void InvertSelection()
	{
	    if (closingInProgress)
	        return;
	
	    grid.EndEdit();
	
	    updatingSelection = true;
	
	    try
	    {
	        foreach (DataGridViewRow row in grid.Rows)
	        {
	            if (row.Tag is WindowInfo)
	            {
	                bool selected = Convert.ToBoolean(
	                    row.Cells["Selected"].Value ?? false);
	
	                row.Cells["Selected"].Value = !selected;
	            }
	        }
	    }
	    finally
	    {
	        updatingSelection = false;
	    }
	
	    UpdateGroupCheckboxes();
	}

    private async Task CloseSelectedApps()
    {
        if (closingInProgress)
            return;

        grid.EndEdit();

        List<WindowInfo> windows = grid.Rows
            .Cast<DataGridViewRow>()
            .Where(row =>
                row.Tag is WindowInfo &&
                Convert.ToBoolean(row.Cells["Selected"].Value ?? false))
            .Select(row => (WindowInfo)row.Tag!)
            .ToList();

        if (windows.Count == 0)
        {
            MessageBox.Show(
                this,
                AppStrings.Get("SelectAtLeastOneWindow"),
                Program.AppName,
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        SetBusy(true);

        try
        {
            await ActivityIndicatorForm.RunAsync(
                this,
                AppStrings.Get("ActivityClosingWindows"),
                async () =>
                {
                    foreach (WindowInfo window in windows)
                        await CloseWindow(window);
                });
        }
        finally
        {
            SetBusy(false);
            RefreshApps();
        }
    }

    private static bool RequestWindowClose(WindowInfo window)
    {
        try
        {
            if (!IsWindow(window.Handle))
                return false;

            GetWindowThreadProcessId(window.Handle, out uint currentProcessId);

            // Évite d'envoyer WM_CLOSE à un handle réutilisé par un autre processus.
            if (currentProcessId != (uint)window.ProcessId)
                return false;

            using Process process = Process.GetProcessById(window.ProcessId);

            if (process.HasExited ||
                ProtectedApps.Contains(process.ProcessName))
                return false;

            return PostMessage(
                window.Handle,
                WM_CLOSE,
                IntPtr.Zero,
                IntPtr.Zero);
        }
        catch (ArgumentException)
        {
            // Le processus s'est terminé entre-temps.
            return false;
        }
        catch (InvalidOperationException)
        {
            // Le processus n'est plus accessible.
            return false;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Accès refusé.
            return false;
        }
    }

    private static async Task WaitForQuickCloseAsync(WindowInfo window)
    {
        for (int i = 0; i < 50; i++)
        {
            await Task.Delay(100);

            if (!IsWindow(window.Handle) ||
                !IsWindowVisible(window.Handle))
                return;

            GetWindowThreadProcessId(
                window.Handle,
                out uint currentProcessIdAfterWait);

            if (currentProcessIdAfterWait != (uint)window.ProcessId)
                return;
        }
    }

    private static async Task WaitForWindowCloseAsync(WindowInfo window)
    {
        for (int i = 0; i < 150; i++)
        {
            await Task.Delay(100);

            if (!IsWindow(window.Handle))
                return;

            GetWindowThreadProcessId(
                window.Handle,
                out uint currentProcessIdAfterWait);

            if (currentProcessIdAfterWait != (uint)window.ProcessId)
                return;
        }
    }

    private static async Task CloseWindow(WindowInfo window)
    {
        if (RequestWindowClose(window))
            await WaitForWindowCloseAsync(window);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);

        if (e.Cancel)
            return;

        Rectangle bounds = WindowState == FormWindowState.Normal
            ? Bounds
            : RestoreBounds;

        settings.WindowX = bounds.X;
        settings.WindowY = bounds.Y;
        settings.WindowWidth = bounds.Width;
        settings.WindowHeight = bounds.Height;

        settings.Save();
    }

    protected override void Dispose(bool disposing)
	{
	    if (disposing)
	    {
	        groupFont.Dispose();
	        genericProcessIcon.Dispose();
	
	        foreach (Image? image in processIconCache.Values)
	            image?.Dispose();
	
	        processIconCache.Clear();
	
	        foreach (Image image in toolbarIcons)
	            image.Dispose();
	
	        toolbarIcons.Clear();
	        toolbarToolTip.Dispose();
            memoryRefreshTimer.Dispose();
            windowRefreshTimer.Dispose();
            foregroundTrackingTimer.Dispose();
	    }
	
	    base.Dispose(disposing);
	}
}
