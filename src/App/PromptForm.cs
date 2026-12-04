using System.Drawing;
using System.Windows.Forms;

namespace UniversalComTester.App;

/// <summary>极简输入框（WinForms 没有内置 InputBox）。</summary>
internal sealed class PromptForm : Form
{
    private readonly TextBox _txt;

    public string Value => _txt.Text.Trim();

    public PromptForm(string title, string label, string initial, bool password = false)
    {
        Text = title;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(400, 130);
        Font = new Font("Microsoft YaHei UI", 9f);

        var lbl = new Label { Text = label, Location = new Point(18, 20), AutoSize = true };
        _txt = new TextBox { Location = new Point(18, 46), Width = 360, Text = initial };
        if (password) _txt.UseSystemPasswordChar = true;

        var ok = new Button { Text = "确定", DialogResult = DialogResult.OK, Location = new Point(216, 88), Width = 76 };
        var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel, Location = new Point(302, 88), Width = 76 };

        AcceptButton = ok;
        CancelButton = cancel;
        Controls.AddRange(new Control[] { lbl, _txt, ok, cancel });
    }
}
