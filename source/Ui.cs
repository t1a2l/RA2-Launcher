using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("RA2 Launcher")]
[assembly: AssemblyProduct("RA2 Launcher")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace Ra2Launcher
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                var core = new Core(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "mods.xml"));
                core.FirstStart(Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string);
                Application.Run(new MainForm(core));
            }
            catch (Exception e) { MessageBox.Show("RA2 Launcher couldn't start:\n\n" + e.Message, "RA2 Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }
    }

    public class MainForm : Form
    {
        static readonly Color Back = Color.FromArgb(24, 24, 27), Panel = Color.FromArgb(36, 36, 41), Red = Color.FromArgb(185, 28, 28), Soft = Color.FromArgb(170, 170, 178);
        readonly Core core;
        readonly ListBox list = new ListBox();
        readonly Label status = new Label();
        readonly ProgressBar bar = new ProgressBar();
        readonly TableLayoutPanel buttons = new TableLayoutPanel();
        readonly Button play, edit, remove, open;
        bool busy;

        public MainForm(Core c)
        {
            core = c;
            Text = "RA2 Launcher";
            Font = new Font("Segoe UI", 10f);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Back; ForeColor = Color.White;
            ClientSize = new Size(720, 480); MinimumSize = new Size(600, 520);
            StartPosition = FormStartPosition.CenterScreen;

            list.Dock = DockStyle.Fill; list.BackColor = Panel; list.ForeColor = Color.White; list.BorderStyle = BorderStyle.None;
            list.DrawMode = DrawMode.OwnerDrawFixed; list.ItemHeight = 60; list.IntegralHeight = false;
            list.DrawItem += DrawMod;
            list.SelectedIndexChanged += delegate { Refresh2(); };
            list.DoubleClick += delegate { if (Current != null) Play(); };
            list.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter && Current != null) Play(); };

            buttons.Dock = DockStyle.Right; buttons.Width = 180; buttons.ColumnCount = 1; buttons.Padding = new Padding(12, 0, 0, 0);
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            play = Add("Play", 56, Red, Play); play.Font = new Font("Segoe UI", 14f, FontStyle.Bold);
            Add("Add mod from zip", 36, Panel, AddZip);
            Add("Add mod from folder", 36, Panel, AddFolder);
            Add("Clean copy", 36, Panel, AddClean);
            edit = Add("Edit", 36, Panel, Edit);
            open = Add("Open folder", 36, Panel, OpenFolder);
            remove = Add("Remove from list", 36, Panel, RemoveMod);
            Add("Settings", 36, Panel, Settings);
            buttons.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            buttons.Controls.Add(new Label());   // takes up the spare height

            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(0, 10, 0, 0) };
            bar.Dock = DockStyle.Bottom; bar.Height = 6; bar.Visible = false;
            status.Dock = DockStyle.Fill; status.ForeColor = Soft; status.AutoEllipsis = true;
            bottom.Controls.Add(status); bottom.Controls.Add(bar);

            Padding = new Padding(14);
            Controls.Add(list); Controls.Add(buttons); Controls.Add(bottom);
            FormClosing += (s, e) => { if (busy) { e.Cancel = true; Say("Please wait until the mod has been added."); } };
            Reload(core.Config.Mods.FirstOrDefault());
        }

        ModEntry Current { get { return list.SelectedItem as ModEntry; } }

        Button Add(string text, int height, Color back, Action click)
        {
            var b = new Button { Text = text, Dock = DockStyle.Fill, FlatStyle = FlatStyle.Flat, BackColor = back, ForeColor = Color.White, Margin = new Padding(0, 0, 0, 8) };
            b.FlatAppearance.BorderSize = 0;
            b.Click += delegate { Guard(click); };
            b.Paint += (s, e) =>   // Windows draws disabled text too dark to read here
            {
                if (b.Enabled) return;
                e.Graphics.Clear(Panel);
                TextRenderer.DrawText(e.Graphics, b.Text, b.Font, b.ClientRectangle, Color.FromArgb(105, 105, 115), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            };
            buttons.RowStyles.Add(new RowStyle(SizeType.Absolute, height + 8));
            buttons.Controls.Add(b);
            return b;
        }

        void DrawMod(object s, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            var m = (ModEntry)list.Items[e.Index];
            bool on = (e.State & DrawItemState.Selected) != 0;
            using (var b = new SolidBrush(on ? Color.FromArgb(63, 63, 70) : Panel)) e.Graphics.FillRectangle(b, e.Bounds);
            if (on) using (var b = new SolidBrush(Red)) e.Graphics.FillRectangle(b, e.Bounds.X, e.Bounds.Y, 4, e.Bounds.Height);
            int x = e.Bounds.X + 16, w = e.Bounds.Width - 24, half = e.Bounds.Height / 2;
            var flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter;
            using (var f = new Font(Font.FontFamily, 12f, FontStyle.Bold))
                TextRenderer.DrawText(e.Graphics, m.Name, f, new Rectangle(x, e.Bounds.Y + 4, w, half), Color.White, flags);
            TextRenderer.DrawText(e.Graphics, m.IsSteam ? "Starts through Steam" : m.Folder, Font, new Rectangle(x, e.Bounds.Y + half, w, half - 4), Soft, flags | TextFormatFlags.PathEllipsis);
        }

        void Reload(ModEntry select)
        {
            list.Items.Clear();
            foreach (var m in core.Config.Mods) list.Items.Add(m);
            if (select != null) list.SelectedItem = select;
            Refresh2();
        }

        void Refresh2()
        {
            var m = Current;
            buttons.Enabled = !busy; list.Enabled = !busy;
            play.Enabled = m != null;
            edit.Enabled = open.Enabled = m != null && !m.IsSteam;
            remove.Enabled = m != null;
            if (!busy) status.Text = m == null ? (core.Config.CleanGame == "" ? "Red Alert 2 wasn't found. Choose its folder in Settings." : "Add a mod to get started.") : m.IsSteam ? "The original game." : ("Starts " + m.Exe + " " + m.Args).Trim();
        }

        void Say(string t) { status.Text = t; }

        void Guard(Action a)
        {
            try { a(); }
            catch (UserError e) { MessageBox.Show(this, e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            catch (Win32Exception e) { if (e.NativeErrorCode != 1223) Oops(e); }   // 1223: the user said no to a Windows prompt
            catch (Exception e) { Oops(e); }
        }

        void Oops(Exception e) { MessageBox.Show(this, "That didn't work:\n\n" + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); }

        void Play()
        {
            Guard(delegate
            {
                var info = Core.StartInfo(Current);
                if (Process.GetProcessesByName("gamemd").Length > 0 &&
                    MessageBox.Show(this, "Red Alert 2 seems to be running already. Start this one anyway?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                Process.Start(info);
                Say("Started " + Current.Name + ".");
            });
        }

        void AddZip()
        {
            string zip;
            using (var d = new OpenFileDialog { Title = "Choose the mod's zip", Filter = "Zip files|*.zip" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                zip = d.FileName;
            }
            string name = AskName(Path.GetFileNameWithoutExtension(zip).Replace('_', ' '));
            if (name != null) Work(() => core.AddZip(zip, name));
        }

        void AddFolder()
        {
            string dir;
            using (var d = new FolderBrowserDialog { Description = "Choose the mod's folder. A complete game is used where it is; loose mod files are combined with a copy of the clean game." })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                dir = d.SelectedPath;
            }
            string name = AskName(Path.GetFileName(dir.TrimEnd('\\')));
            if (name != null) Work(() => core.AddFolder(dir, name));
        }

        void AddClean()
        {
            string name = AskName("New mod");
            if (name != null) Work(() => core.AddCleanCopy(name));
        }

        string AskName(string suggestion)
        {
            using (var f = new FieldsForm("Name this mod", suggestion, null, null))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return null;
                core.CheckName(f.ModName);
                return f.ModName;
            }
        }

        void Work(Func<ModEntry> job)
        {
            var w = new BackgroundWorker();
            var last = -1;
            core.Progress = (t, p) => { if (p == last) return; last = p; BeginInvoke((Action)delegate { Say(t + "... " + p + "%"); bar.Value = p; }); };
            w.DoWork += (s, e) => e.Result = job();
            w.RunWorkerCompleted += (s, e) =>
            {
                busy = false; bar.Visible = false; core.Progress = delegate { };
                if (e.Error != null) { Refresh2(); Guard(delegate { throw e.Error is UserError ? e.Error : new Exception(e.Error.Message, e.Error); }); return; }
                var m = (ModEntry)e.Result;
                Reload(m);
                Say("Added " + m.Name + ". It starts with " + m.Exe + "; use Edit to change that.");
            };
            busy = true; bar.Value = 0; bar.Visible = true; Refresh2(); Say("Working...");
            w.RunWorkerAsync();
        }

        void Edit()
        {
            var m = Current;
            using (var f = new FieldsForm("Edit mod", m.Name, m, Directory.Exists(m.Folder) ? Core.Programs(m.Folder) : new string[0]))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                if (!f.ModName.Equals(m.Name, StringComparison.OrdinalIgnoreCase)) core.CheckName(f.ModName);
                if (f.ModName.Length > 0) m.Name = f.ModName;
                m.Exe = f.Exe; m.Args = f.Args;
                core.Save(); Reload(m);
            }
        }

        void Settings()
        {
            using (var f = new SettingsForm(core.Config))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                core.ChangeFolders(f.Game, f.Mods);
                Reload(Current ?? core.Config.Mods.FirstOrDefault());
            }
        }

        void OpenFolder()
        {
            if (!Directory.Exists(Current.Folder)) throw new UserError("That folder no longer exists:\n" + Current.Folder);
            Process.Start("explorer.exe", "\"" + Current.Folder + "\"");
        }

        void RemoveMod()
        {
            var m = Current;
            string note = m.IsSteam ? "" : "\n\nIts files stay in:\n" + m.Folder;
            if (MessageBox.Show(this, "Remove \"" + m.Name + "\" from the list?" + note, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            core.Config.Mods.Remove(m); core.Save(); Reload(core.Config.Mods.FirstOrDefault());
        }
    }

    public class SettingsForm : Form
    {
        readonly TextBox game = new TextBox(), mods = new TextBox();
        public string Game { get { return game.Text.Trim(); } }
        public string Mods { get { return mods.Text.Trim(); } }

        public SettingsForm(Config c)
        {
            Text = "Settings"; Font = new Font("Segoe UI", 10f);
            AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(14), ColumnCount = 2 };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
            game.Text = c.CleanGame; mods.Text = c.ModsFolder;
            Row(t, "Clean game folder (never modified)", game); Row(t, "Folder for mods", mods);
            var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Width = 90, Height = 32 };
            var no = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Width = 90, Height = 32 };
            var row = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
            row.Controls.Add(no); row.Controls.Add(ok);
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); t.Controls.Add(row); t.SetColumnSpan(row, 2);
            Controls.Add(t); AcceptButton = ok; CancelButton = no;
            ClientSize = new Size(580, 210);
        }

        void Row(TableLayoutPanel t, string label, TextBox box)
        {
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 26)); t.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            var l = new Label { Text = label, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
            t.Controls.Add(l); t.SetColumnSpan(l, 2);
            box.Dock = DockStyle.Fill; t.Controls.Add(box);
            var b = new Button { Text = "Browse", Width = 90, Height = 27, Margin = new Padding(6, 2, 0, 0) };
            b.Click += delegate { using (var d = new FolderBrowserDialog { SelectedPath = box.Text }) if (d.ShowDialog(this) == DialogResult.OK) box.Text = d.SelectedPath; };
            t.Controls.Add(b);
        }
    }

    public class FieldsForm : Form
    {
        readonly TextBox name = new TextBox(), args = new TextBox();
        readonly ComboBox exe = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        public string ModName { get { return name.Text.Trim(); } }
        public string Exe { get { return exe.SelectedItem as string ?? ""; } }
        public string Args { get { return args.Text.Trim(); } }

        public FieldsForm(string title, string suggestion, ModEntry m, string[] programs)
        {
            Text = title; Font = new Font("Segoe UI", 10f);
            AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(14), ColumnCount = 2 };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90)); t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            name.Text = suggestion; Row(t, "Name", name);
            if (m != null)
            {
                exe.Items.AddRange(programs); exe.SelectedItem = programs.FirstOrDefault(p => p.Equals(m.Exe, StringComparison.OrdinalIgnoreCase));
                args.Text = m.Args;
                Row(t, "Starts", exe); Row(t, "Options", args);
            }
            var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Width = 90, Height = 32 };
            var no = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Width = 90, Height = 32 };
            var row = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
            row.Controls.Add(no); row.Controls.Add(ok);
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); t.Controls.Add(row); t.SetColumnSpan(row, 2);
            Controls.Add(t); AcceptButton = ok; CancelButton = no;
            ClientSize = new Size(460, m == null ? 118 : 196);
        }

        static void Row(TableLayoutPanel t, string label, Control c)
        {
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            t.Controls.Add(new Label { Text = label, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft });
            c.Dock = DockStyle.Fill; t.Controls.Add(c);
        }
    }
}
