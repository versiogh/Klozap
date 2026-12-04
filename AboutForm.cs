
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace CloseAllApps;

internal sealed class AboutForm : Form
{
    public AboutForm()
    {
        Text = string.Format(AppStrings.Get("AboutTitle"), Program.AppName);
        ClientSize = new Size(400, 330);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Color.FromArgb(235, 235, 235);
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);

        var appIcon = new PictureBox
        {
            Size = new Size(56, 56),
            Location = new Point(172, 12),
            SizeMode = PictureBoxSizeMode.Zoom,
            Image = LoadAboutIcon()
        };

        var appName = new Label
        {
            Text = Program.AppName,
            Font = new Font(SystemFonts.DefaultFont.FontFamily, 18, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleCenter,
            Size = new Size(360, 32),
            Location = new Point(20, 72)
        };

        var version = Assembly.GetExecutingAssembly()
            .GetName().Version?.ToString(3) ?? "0.4.0";

        var versionLabel = new Label
        {
            Text = string.Format(AppStrings.Get("AboutVersion"), version),
            TextAlign = ContentAlignment.MiddleCenter,
            Size = new Size(360, 22),
            Location = new Point(20, 104)
        };

        var description = new Label
        {
            Text = AppStrings.Get("AboutDescription"),
            TextAlign = ContentAlignment.MiddleCenter,
            Size = new Size(360, 24),
            Location = new Point(20, 134)
        };

        var buildDate = new Label
        {
            Text = string.Format(
                AppStrings.Get("AboutBuildDate"),
                File.GetLastWriteTime(Application.ExecutablePath).ToString("dd/MM/yyyy")),
            TextAlign = ContentAlignment.MiddleCenter,
            Size = new Size(360, 24),
            Location = new Point(20, 162)
        };

        var license = new LinkLabel
        {
            Text = AppStrings.Get("AboutLicense"),
            TextAlign = ContentAlignment.MiddleCenter,
            Size = new Size(360, 24),
            Location = new Point(20, 190),
            LinkBehavior = LinkBehavior.HoverUnderline
        };

        license.LinkClicked += (_, _) =>
        {
            MessageBox.Show(
                AppStrings.Get("AboutLicenseMessage"),
                string.Format(AppStrings.Get("AboutLicenseTitle"), Program.AppName),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        };

        var github = new LinkLabel
        {
            Text = AppStrings.Get("AboutGitHub"),
            TextAlign = ContentAlignment.MiddleCenter,
            Size = new Size(360, 24),
            Location = new Point(20, 214),
            LinkBehavior = LinkBehavior.HoverUnderline
        };

        github.LinkClicked += (_, _) =>
        {
            Process.Start(new ProcessStartInfo("https://github.com/versiogh/Klozap")
            {
                UseShellExecute = true
            });
        };

        var signature = new Label
        {
            Text = "woam @2026",
            TextAlign = ContentAlignment.MiddleCenter,
            Size = new Size(360, 22),
            Location = new Point(20, 242)
        };

        var closeButton = new Button
        {
            Text = AppStrings.Get("ButtonClose"),
            Size = new Size(90, 30),
            Location = new Point(155, 282),
            DialogResult = DialogResult.OK
        };

        Controls.AddRange(new Control[]
        {
            appIcon,
            appName,
            versionLabel,
            description,
            buildDate,
            license,
            github,
            signature,
            closeButton
        });

        AcceptButton = closeButton;
        CancelButton = closeButton;
    }

    private static Image? LoadAboutIcon()
	{
	    const string resourceName = "CloseAllApps.klozap.png";
	
	    using Stream? stream = typeof(AboutForm).Assembly
	        .GetManifestResourceStream(resourceName);
	
	    if (stream is null)
	        return null;
	
	    using var source = Image.FromStream(stream);
	
	    return new Bitmap(source);
	}
}
