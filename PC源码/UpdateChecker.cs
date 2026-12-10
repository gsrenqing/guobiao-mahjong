using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace GuoBiaoMahjong
{
    /// <summary>v2.7：PC 端启动后台检查更新，弹出「软件更新」提示框（确定 / 跳过 + 忽略此版本）。</summary>
    public static class UpdateChecker
    {
        public static void StartAsync(MainForm owner)
        {
            System.Threading.Thread t = new System.Threading.Thread(new System.Threading.ThreadStart(delegate
            {
                string url;
                UpdateManifest m = UpdateCore.CheckRemote(out url);
                if (m == null) return;
                owner.BeginInvoke((Action)delegate { ShowDialog(owner, m, url); });
            }));
            t.IsBackground = true;
            t.Start();
        }

        static void ShowDialog(MainForm owner, UpdateManifest m, string url)
        {
            Form f = new Form();
            f.Text = "软件更新";
            f.Size = new Size(520, 340);
            f.StartPosition = FormStartPosition.CenterParent;
            f.MaximizeBox = false; f.MinimizeBox = false;
            f.FormBorderStyle = FormBorderStyle.FixedDialog;
            f.BackColor = Color.FromArgb(246, 242, 226);

            Label title = new Label();
            title.Text = "发现新版本 " + (string.IsNullOrEmpty(m.Version) ? "" : m.Version);
            title.Font = new Font("楷体", 16, FontStyle.Bold);
            title.AutoSize = true;
            title.Location = new Point(24, 20);
            f.Controls.Add(title);

            Label note = new Label();
            note.Text = string.IsNullOrEmpty(m.Note) ? "有新版本可供更新。" : m.Note;
            note.Font = new Font("楷体", 12);
            note.AutoSize = false;
            note.Location = new Point(24, 62);
            note.Size = new Size(452, 150);
            f.Controls.Add(note);

            CheckBox ignore = new CheckBox();
            ignore.Text = "忽略此版本（不再提示该版本）";
            ignore.Font = new Font("楷体", 11);
            ignore.Location = new Point(24, 218);
            f.Controls.Add(ignore);

            Button ok = new Button();
            ok.Text = "确定";
            ok.DialogResult = DialogResult.OK;
            ok.Font = new Font("楷体", 12, FontStyle.Bold);
            ok.Size = new Size(120, 38);
            ok.Location = new Point(150, 260);
            f.Controls.Add(ok);

            Button skip = new Button();
            skip.Text = "跳过";
            skip.DialogResult = DialogResult.Cancel;
            skip.Font = new Font("楷体", 12);
            skip.Size = new Size(120, 38);
            skip.Location = new Point(290, 260);
            f.Controls.Add(skip);

            f.AcceptButton = ok;
            f.CancelButton = skip;

            bool accepted = f.ShowDialog(owner) == DialogResult.OK;
            if (ignore.Checked) Game.SaveIgnoredVersion(m.Code);
            if (accepted)
            {
                try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
            }
        }
    }
}
