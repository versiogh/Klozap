using System.Drawing;
using System.Windows.Forms;

namespace CloseAllApps;

internal sealed class SnapshotNameForm : Form
{
    private readonly Func<string, string> getText;
    private readonly TextBox nameTextBox = new();
    private readonly Label errorLabel = new();

    private string? ExistingPath { get; }

    internal string SnapshotName
    {
        get
        {
            string name = nameTextBox.Text.Trim();
            return name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                ? name[..^5]
                : name;
        }
    }

    internal SnapshotNameForm(Func<string, string> getText, string suggestedName, Form owner, string? existingPath = null)
    {
        this.getText = getText;
        ExistingPath = existingPath;

        Text = getText("SnapshotNameTitle");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowIcon = false;
        TopMost = owner.TopMost;
        Font = owner.Font;
        ClientSize = new Size(440, 142);
        MinimumSize = new Size(440, 142);

        Label prompt = new()
        {
            Text = getText("SnapshotNamePrompt"),
            AutoSize = true,
            Location = new Point(14, 14)
        };

        nameTextBox.Location = new Point(14, 38);
        nameTextBox.Width = ClientSize.Width - 28;
        nameTextBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        nameTextBox.Text = suggestedName;
        nameTextBox.SelectAll();

        errorLabel.AutoSize = false;
        errorLabel.Location = new Point(14, 64);
        errorLabel.Size = new Size(ClientSize.Width - 28, 22);
        errorLabel.ForeColor = Color.Firebrick;
        errorLabel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        Button saveButton = new()
        {
            Text = getText("SnapshotNameSave"),
            AutoSize = true,
            DialogResult = DialogResult.None
        };
        saveButton.Click += (_, _) => ValidateAndAccept();

        Button cancelButton = new()
        {
            Text = getText("SnapshotNameCancel"),
            AutoSize = true,
            DialogResult = DialogResult.Cancel
        };

        FlowLayoutPanel buttons = new()
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
            Location = new Point(ClientSize.Width - 190, ClientSize.Height - 38)
        };
        buttons.Controls.Add(saveButton);
        buttons.Controls.Add(cancelButton);

        Controls.Add(prompt);
        Controls.Add(nameTextBox);
        Controls.Add(errorLabel);
        Controls.Add(buttons);

        AcceptButton = saveButton;
        CancelButton = cancelButton;
        Shown += (_, _) =>
        {
            nameTextBox.Focus();
            nameTextBox.SelectAll();
        };
    }

    private void ValidateAndAccept()
    {
        string name = SnapshotName;
        string? error = SnapshotService.GetNameValidationError(name, getText);
        if (error is null && SnapshotService.NameExists(name, ExistingPath))
            error = getText("SnapshotNameDuplicate");

        if (error is not null)
        {
            errorLabel.Text = error;
            nameTextBox.Focus();
            nameTextBox.SelectAll();
            return;
        }

        DialogResult = DialogResult.OK;
        Close();
    }
}
