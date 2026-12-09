
using System;
using System.Drawing;
using System.Windows.Forms;

namespace CloseAllApps;

internal sealed class HelpForm : Form
{
    public HelpForm()
    {
        Text = string.Format(AppStrings.Get("HelpTitle"), Program.AppName);
        ClientSize = new Size(520, 500);
        MinimumSize = new Size(440, 400);

        FormBorderStyle = FormBorderStyle.Sizable;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = true;

        Icon = Icon.ExtractAssociatedIcon(
            Application.ExecutablePath);

        var helpText = new RichTextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            BackColor = SystemColors.Window,
            ForeColor = SystemColors.WindowText,
            DetectUrls = false,
            ScrollBars = RichTextBoxScrollBars.Vertical,
            WordWrap = true,
            Font = new Font(
                SystemFonts.DefaultFont.FontFamily,
                10),
            Margin = new Padding(0)
        };

        helpText.Rtf = BuildHelpText();

        var contentPanel = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16),
        };

        contentPanel.Controls.Add(helpText);

        var buttonPanel = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 48,
            Padding = new Padding(8)
        };

        var okButton = new Button
        {
            Text = AppStrings.Get("ButtonOK"),
            Size = new Size(90, 30),
            Anchor = AnchorStyles.Right | AnchorStyles.Top,
            DialogResult = DialogResult.OK
        };

        buttonPanel.Controls.Add(okButton);

        buttonPanel.Resize += (_, _) =>
        {
            okButton.Location = new Point(
                buttonPanel.ClientSize.Width
                    - okButton.Width - 8,
                8);
        };

        Controls.Add(contentPanel);
        Controls.Add(buttonPanel);

        AcceptButton = okButton;
        CancelButton = okButton;
    }

    private static string BuildHelpText()
	{
	    var builder = new System.Text.StringBuilder();
	
	    void Heading(string text)
	    {
	        builder.Append(@"\b ");
	        builder.Append(EscapeRtf(text));
	        builder.AppendLine(@"\b0\par");
	        builder.AppendLine(@"\par");
	    }
	
	    void Paragraph(string text)
	    {
	        builder.Append(EscapeRtf(text));
	        builder.AppendLine(@"\par");
	        builder.AppendLine(@"\par");
	    }
	
	    builder.AppendLine(@"{\rtf1\ansi\deff0");
	    builder.AppendLine(@"{\fonttbl{\f0 Segoe UI;}}");
	    builder.AppendLine(@"\viewkind4\uc1");
	    builder.AppendLine(@"\f0\fs20");
	
	    Heading(AppStrings.Get("HelpWindowListHeading"));
	    Paragraph(AppStrings.Get("HelpWindowListText"));
	
	    Heading(AppStrings.Get("HelpColumnsHeading"));
	    Paragraph(AppStrings.Get("HelpColumnsText"));
	    Heading(AppStrings.Get("HelpCustomNamesHeading"));
	    Paragraph(AppStrings.Get("HelpCustomNamesText"));
	
	    Heading(AppStrings.Get("HelpExclusionsHeading"));
	    Heading(AppStrings.Get("HelpExcludeProcessHeading"));
	    Paragraph(AppStrings.Get("HelpExcludeProcessText"));
	
	    Heading(AppStrings.Get("HelpExcludeTitleHeading"));
	    Paragraph(AppStrings.Get("HelpExcludeTitleText"));
	    Paragraph(AppStrings.Get("HelpExclusionsPersistenceText"));
	
	    Heading(AppStrings.Get("HelpContextMenuHeading"));
	    Heading(AppStrings.Get("HelpQuickCloseShortcutHeading"));
	    Paragraph(AppStrings.Get("HelpQuickCloseShortcutText"));
	    Heading(AppStrings.Get("HelpQuickCloseModesHeading"));
	    Paragraph(AppStrings.Get("HelpQuickCloseModesText"));
	    Heading(AppStrings.Get("HelpForcedStopHeading"));
	    Paragraph(AppStrings.Get("HelpForcedStopText"));
	    Heading(AppStrings.Get("HelpSnapshotsHeading"));
	    Paragraph(AppStrings.Get("HelpSnapshotsText"));
	    Heading(AppStrings.Get("HelpSnapshotRestoreHeading"));
	    Paragraph(AppStrings.Get("HelpSnapshotRestoreText"));
	    Heading(AppStrings.Get("HelpSnapshotShortcutHeading"));
	    Paragraph(AppStrings.Get("HelpSnapshotShortcutText"));
	    Heading(AppStrings.Get("HelpSettingsHeading"));
	    Paragraph(AppStrings.Get("HelpSettingsText"));

	    Heading(AppStrings.Get("HelpShowHeading"));
	    Paragraph(AppStrings.Get("HelpShowText"));
	
	    Heading(AppStrings.Get("HelpInformationHeading"));
	    Paragraph(AppStrings.Get("HelpInformationText"));
	
	    Heading(AppStrings.Get("HelpProcessWindowsHeading"));
	    Paragraph(AppStrings.Get("HelpProcessWindowsText"));
	
	    Heading(AppStrings.Get("HelpShowLimitHeading"));
	    Paragraph(AppStrings.Get("HelpShowLimitText"));
	    Paragraph(AppStrings.Get("HelpKeyboardFocusText"));
	
	    builder.Append('}');
	
	    return builder.ToString();
	}

    private static string EscapeRtf(string text)
    {
        return text
            .Replace(@"\", @"\\")
            .Replace("{", @"\{")
            .Replace("}", @"\}");
    }
}
