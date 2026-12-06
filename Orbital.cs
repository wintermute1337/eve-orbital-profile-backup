using System;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyProduct(Orbital.AppTitle)]
[assembly: System.Reflection.AssemblyTitle(Orbital.AppTitle)]

internal static class Snapshots
{
    // Copy only top-level client settings or explicitly exported overview files.
    internal static bool Allowed(string name, bool overview)
    {
        string pattern = overview ? @"^[\w .()-]+\.(yaml|yml|xml)$" : @"^[\w .()-]+\.(dat|ini|yaml|yml)$";
        return name.Length < 240 && Regex.IsMatch(name, pattern, RegexOptions.IgnoreCase)
            && !Regex.IsMatch(name, @"^(con|prn|aux|nul|com[1-9]|lpt[1-9])(\.|$)", RegexOptions.IgnoreCase);
    }

    internal static string[] Files(string folder, bool overview)
    {
        return Directory.GetFiles(folder).Where(p => Allowed(Path.GetFileName(p), overview)
            && (File.GetAttributes(p) & FileAttributes.ReparsePoint) == 0).OrderBy(p => p).ToArray();
    }

    internal static void Save(string profile, string exports, string destination)
    {
        string temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create)) {
                foreach (bool overview in new[] { false, true }) {
                    string folder = overview ? exports : profile;
                    if (folder == null) continue;
                    foreach (string path in Files(folder, overview)) {
                        string name = (overview ? "overview/" : "profile/") + Path.GetFileName(path);
                        using (var input = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                        using (var output = archive.CreateEntry(name).Open()) input.CopyTo(output);
                    }
                }
            }
            using (var stream = File.OpenRead(temp))
            using (var archive = new ZipArchive(stream)) Inspect(archive);
            File.Move(temp, destination);
        } finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    internal static string[] Inspect(ZipArchive archive)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        long remaining = 512L * 1024 * 1024;
        if (archive.Entries.Count == 0 || archive.Entries.Count > 4096)
            throw new InvalidDataException("Unexpected snapshot file count.");
        foreach (var entry in archive.Entries) {
            string[] parts = entry.FullName.Split('/');
            if (parts.Length != 2 || (parts[0] != "profile" && parts[0] != "overview")
                || !Allowed(parts[1], parts[0] == "overview")
                || !names.Add(entry.FullName) || entry.Length > remaining)
                throw new InvalidDataException("Unsupported snapshot contents.");

            remaining -= entry.Length;
        }
        return names.OrderBy(n => n).ToArray();
    }

    internal static void Restore(ZipArchive archive, string destination, string exports)
    {
        Inspect(archive);
        if (Directory.Exists(destination) || File.Exists(destination))
            throw new IOException("Choose a new folder name.");
        string staging = Path.Combine(destination == null ? Path.GetTempPath() : Path.GetDirectoryName(destination), ".orbital-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        var written = new List<string>();
        string exportStage = null;
        try {
            foreach (var entry in archive.Entries) {
                bool overview = entry.FullName.StartsWith("overview/", StringComparison.Ordinal);
                if (overview && exportStage == null) {
                    exportStage = Path.Combine(exports, ".orbital-" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(exportStage);
                }
                using (var input = entry.Open())
                using (var output = new FileStream(Path.Combine(overview ? exportStage : staging, entry.Name), FileMode.CreateNew)) {
                    byte[] buffer = new byte[65536];
                    long remaining = entry.Length;
                    int read;
                    while ((read = input.Read(buffer, 0, buffer.Length)) > 0) {
                        remaining -= read;
                        if (remaining < 0) throw new InvalidDataException("Invalid file size.");
                        output.Write(buffer, 0, read);
                    }
                    if (remaining != 0) throw new InvalidDataException("Incomplete snapshot.");
                }
            }
            if (exportStage != null) {
                foreach (string file in Directory.GetFiles(exportStage)) {
                    string target = Path.Combine(exports, Path.GetFileName(file));
                    for (int i = 1; File.Exists(target) || Directory.Exists(target); i++)
                        target = Path.Combine(exports, Path.GetFileNameWithoutExtension(file) + " (" + i + ")" + Path.GetExtension(file));
                    File.Move(file, target);
                    written.Add(target);
                }
            }
            if (destination != null) Directory.Move(staging, destination);
        } catch {
            foreach (string path in written) File.Delete(path);
            throw;
        } finally {
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
            if (Directory.Exists(exportStage)) Directory.Delete(exportStage, true);
        }
    }
}

internal sealed class Orbital : Form
{
    internal const string AppTitle = "Orbital: EVE Layout Backup";

    static string ServerName(string path)
    {
        string install = Path.GetFileName(Path.GetDirectoryName(path));
        string suffix = install.Split('_').Last().ToLowerInvariant();
        if (suffix.EndsWith(".evefrontier.com", StringComparison.Ordinal) || suffix == "stillness" || suffix == "utopia")
            return "EVE Frontier";
        switch (suffix) {
            case "tranquility": return "Tranquility";
            case "serenity": return "Serenity";
            case "singularity": return "Singularity";
            case "thunderdome": return "Thunderdome";
            default: return null;
        }
    }

    static int ServerPriority(string path)
    {
        switch (ServerName(path)) {
            case "Tranquility": return 0;
            case "Serenity": return 1;
            case "EVE Frontier": return 3;
            default: return 2;
        }
    }

    internal static string ProfileLabel(string path)
    {
        string install = Path.GetFileName(Path.GetDirectoryName(path));
        string profile = Path.GetFileName(path).Substring("settings_".Length);
        string server = ServerName(path);
        return server == null ? install + " / " + profile : server + " / " + profile + "    [" + install + "]";
    }

    internal static string[] FindProfiles(string root)
    {
        if (!Directory.Exists(root)) return new string[0];
        return Directory.GetDirectories(root)
            .SelectMany(install => Directory.GetDirectories(install, "settings_*"))
            .OrderBy(ServerPriority)
            .ThenBy(ProfileLabel, StringComparer.OrdinalIgnoreCase).ToArray();
    }
    readonly ComboBox sources = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
    readonly ListBox files = new ListBox { Dock = DockStyle.Fill };
    readonly Label status = new Label { Dock = DockStyle.Fill, AutoEllipsis = true };
    readonly string exports = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), @"EVE\Overview");
    readonly string backups = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Orbital\Backups");
    bool Overview { get { return String.Equals(SelectedPath, exports, StringComparison.OrdinalIgnoreCase); } }

    static readonly Color Canvas = Color.FromArgb(20, 23, 26);
    static readonly Color Surface = Color.FromArgb(32, 36, 40);
    static readonly Color Ink = Color.FromArgb(237, 238, 231);
    static readonly Color Muted = Color.FromArgb(173, 181, 181);
    static readonly Color Accent = Color.FromArgb(174, 223, 204);
    readonly Button save = new Button();
    readonly Label fileCount = new Label();
    readonly Label sourcePath = new Label();
    readonly Label empty = new Label();
    string SelectedPath { get { return sources.SelectedItem as string ?? ""; } }

    Orbital()
    {
        Text = AppTitle;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Font = new Font("Segoe UI", 10);
        BackColor = Canvas;
        ForeColor = Ink;
        ClientSize = new Size(710, 530);
        MinimumSize = new Size(595, 475);
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(24, 12, 24, 12), ColumnCount = 1, RowCount = 9 };
        foreach (int height in new int[] {80, 28, 32, 29, 30})
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        foreach (int height in new int[] {14, 46, 32})
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        Controls.Add(panel);

        var header = new Panel { Dock = DockStyle.Fill };
        Bitmap headerLogo;
        using (var stream = typeof(Orbital).Assembly.GetManifestResourceStream("OrbitalHeader"))
        using (var original = Image.FromStream(stream))
            headerLogo = new Bitmap(original);
        header.Disposed += delegate { headerLogo.Dispose(); };
        header.Paint += delegate(object sender, PaintEventArgs e) {
            var g = e.Graphics;
            using (var line = new Pen(Color.FromArgb(68, 78, 78)))
                g.DrawLine(line, 0, header.Height - 3, header.Width, header.Height - 3);
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            g.DrawImage(headerLogo, new Rectangle(0, 5, 54, 54));
        };
        header.Controls.Add(new Label { Text = AppTitle, AutoSize = true, Location = new Point(62, 0), Font = new Font("Segoe UI", 17, FontStyle.Bold) });
        header.Controls.Add(new Label { Text = "Layouts and exported overviews", AutoSize = true, ForeColor = Muted, Location = new Point(65, 41) });
        var about = new LinkLabel { Text = "About", AutoSize = true, LinkColor = Accent, ActiveLinkColor = Ink,
            AccessibleName = "About " + AppTitle };
        header.Controls.Add(about);
        var readme = new Button { Text = "README", AutoSize = true, FlatStyle = FlatStyle.Flat,
            ForeColor = Accent, AccessibleName = "Open " + AppTitle + " README on GitHub" };
        readme.Click += delegate {
            Run(delegate { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                "https://github.com/wintermute1337/eve-orbital-profile-backup#readme") { UseShellExecute = true }); });
        };
        header.Controls.Add(readme);
        header.Resize += delegate {
            about.Location = new Point(header.ClientSize.Width - about.Width - 4, 19);
            readme.Location = new Point(about.Left - readme.Width - 12, 19 + (about.Height - readme.Height) / 2);
        };
        about.LinkClicked += delegate { Run(ShowAbout); };
        panel.Controls.Add(header);

        var sourceBar = new Panel { Dock = DockStyle.Fill };
        sourceBar.Controls.Add(new Label { Text = "EVE profile", AutoSize = true });
        var refresh = new Button { Text = "Refresh", Dock = DockStyle.Right, Width = 82, FlatStyle = FlatStyle.Flat, ForeColor = Ink };
        refresh.FlatAppearance.BorderSize = 0;
        refresh.AccessibleName = "Refresh available sources";
        refresh.Click += delegate { Run(Discover); };
        sourceBar.Controls.Add(refresh);
        var previewSaved = new Button { Text = "Preview ZIP...", Dock = DockStyle.Right, Width = 108, FlatStyle = FlatStyle.Flat };
        previewSaved.FlatAppearance.BorderSize = 0;
        previewSaved.Click += delegate { Run(PreviewZip); };
        sourceBar.Controls.Add(previewSaved);
        var previewLive = new Button { Text = "Preview layout", Dock = DockStyle.Right, Width = 124, FlatStyle = FlatStyle.Flat };
        previewLive.FlatAppearance.BorderSize = 0;
        previewLive.Click += delegate { Run(PreviewLive); };
        sourceBar.Controls.Add(previewLive);
        panel.Controls.Add(sourceBar);
        sources.FlatStyle = FlatStyle.Flat;
        sources.BackColor = Surface;
        sources.ForeColor = Ink;
        sources.AccessibleName = "EVE profile";
        sources.FormattingEnabled = true;
        sources.Format += delegate(object sender, ListControlConvertEventArgs e) {
            string path = e.ListItem as string;
            if (path != null) e.Value = path == exports ? "Overview exports / Documents" : ProfileLabel(path);
        };
        panel.Controls.Add(sources);
        sourcePath.Dock = DockStyle.Fill;
        sourcePath.AutoEllipsis = true;
        sourcePath.ForeColor = Muted;
        panel.Controls.Add(sourcePath);
        fileCount.Dock = DockStyle.Fill;
        fileCount.TextAlign = ContentAlignment.MiddleLeft;
        panel.Controls.Add(fileCount);
        var contents = new Panel { Dock = DockStyle.Fill, BackColor = Surface, Padding = new Padding(12, 8, 12, 8) };
        files.BorderStyle = BorderStyle.None;
        files.HorizontalScrollbar = true;
        files.IntegralHeight = false;
        files.BackColor = Surface;
        files.ForeColor = Ink;
        files.Font = new Font("Consolas", 10);
        files.AccessibleName = "Files included in snapshot";
        contents.Controls.Add(files);
        empty.Dock = DockStyle.Fill;
        empty.ForeColor = Muted;
        empty.TextAlign = ContentAlignment.MiddleCenter;
        contents.Controls.Add(empty);
        panel.Controls.Add(contents);
        panel.Controls.Add(new Panel());
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        panel.Controls.Add(buttons);
        AddButton(buttons, save, "Back up now", Backup, true);
        AddButton(buttons, new Button(), "Restore backup...", Recover, false);
        AddButton(buttons, new Button(), "Open backup folder", delegate {
            Directory.CreateDirectory(backups);
            System.Diagnostics.Process.Start("explorer.exe", "\"" + backups + "\"");
        }, false);
        status.ForeColor = Muted;
        status.TextAlign = ContentAlignment.MiddleLeft;
        panel.Controls.Add(status);
        sources.SelectedIndexChanged += delegate { Run(ShowSource); };
        Run(Discover);
    }

    void ShowAbout()
    {
        using (var dialog = new Form { Text = "About " + AppTitle, Icon = this.Icon, Font = Font, BackColor = Canvas, ForeColor = Ink,
            StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, ClientSize = new Size(320, 96) }) {
            const string prefix = "From the maker of ";
            var credit = new LinkLabel { Text = prefix + "CaldariFW.com", AutoSize = true,
                LinkColor = Accent, ActiveLinkColor = Ink, Location = new Point(20, 18) };
            credit.LinkArea = new LinkArea(prefix.Length, credit.Text.Length - prefix.Length);
            credit.LinkClicked += delegate {
                Run(delegate { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://caldarifw.com") { UseShellExecute = true }); });
            };
            dialog.Controls.Add(credit);
            var license = new LinkLabel { Text = "MIT License", AutoSize = true, LinkColor = Accent,
                ActiveLinkColor = Ink, Location = new Point(20, 54) };
            license.LinkClicked += delegate {
                using (var reader = new StreamReader(typeof(Orbital).Assembly.GetManifestResourceStream("LICENSE")))
                    MessageBox.Show(dialog, reader.ReadToEnd(), AppTitle + " - MIT License", MessageBoxButtons.OK);
            };
            dialog.Controls.Add(license);
            dialog.ShowDialog(this);
        }
    }

    void ShowSource()
    {
        files.Items.Clear();
        save.Enabled = false;
        sourcePath.Text = SelectedPath;
        bool found = sources.SelectedIndex >= 0;
        empty.Visible = true;
        empty.BringToFront();
        empty.Text = found ? "No layout files or overview exports found for this selection."
            : "No profiles found. Open EVE once, close it, then click Refresh.";
        fileCount.Text = "Included files";
        if (found) {
            var layout = Overview ? new string[0] : Snapshots.Files(SelectedPath, false);
            var overviews = Directory.Exists(exports) ? Snapshots.Files(exports, true) : new string[0];
            files.Items.AddRange(layout.Select(p => "Layout    " + Path.GetFileName(p)).ToArray());
            files.Items.AddRange(overviews.Select(p => "Overview  " + Path.GetFileName(p)).ToArray());
            fileCount.Text = layout.Length + " layout files    /    " + overviews.Length + " exported overviews";
            save.Enabled = files.Items.Count > 0;
            empty.Visible = !save.Enabled;
            status.Text = overviews.Length == 0
                ? "To include an overview export, export it in EVE, close EVE, then click Refresh."
                : "Close EVE, then click Back up now to save the files shown.";
        }
        if (!found) status.Text = "Have a backup already? Choose Restore backup.";
    }
    void Run(Action action)
    {
        try { action(); }
        catch (Exception e) { status.Text = e.Message; MessageBox.Show(this, e.Message, AppTitle); }
    }

    void AddButton(Control parent, Button button, string title, Action action, bool primary)
    {
        button.Text = title;
        button.AutoSize = true;
        button.Height = 36;
        button.Padding = new Padding(10, 3, 10, 3);
        button.FlatStyle = FlatStyle.Flat;
        button.BackColor = primary ? Accent : Surface;
        button.ForeColor = primary ? Canvas : Ink;
        button.FlatAppearance.BorderColor = primary ? Accent : Color.FromArgb(89, 98, 99);
        button.Click += delegate { Run(action); };
        parent.Controls.Add(button);
    }

    void Discover()
    {
        string previous = SelectedPath;
        sources.Items.Clear();
        files.Items.Clear();
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"CCP\EVE");
        sources.Items.AddRange(FindProfiles(root));
        if (sources.Items.Count == 0 && Directory.Exists(exports)) sources.Items.Add(exports);
        if (sources.Items.Count > 0) sources.SelectedIndex = Math.Max(0, sources.Items.IndexOf(previous));
        else ShowSource();
    }

    void Backup()
    {
        if (files.Items.Count == 0) throw new IOException("Select a source containing settings files.");
        string snapshotName = Overview ? "Overview" : Path.GetFileName(Path.GetDirectoryName(SelectedPath)) + "-" + Path.GetFileName(SelectedPath);
        Directory.CreateDirectory(backups);
        string name = snapshotName.Substring(0, Math.Min(snapshotName.Length, 120)) + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".zip";
        Snapshots.Save(Overview ? null : SelectedPath, Directory.Exists(exports) ? exports : null, Path.Combine(backups, name));
        status.Text = "Saved at " + DateTime.Now.ToShortTimeString() + ". Choose Open backup folder to see your ZIP.";
    }

    void PreviewLive()
    {
        var names = Overview || SelectedPath.Length == 0 ? new string[0] : Snapshots.Files(SelectedPath,false)
            .Select(Path.GetFileName).Where(n => LayoutPreview.IsCharacter(n) || SavedDisplay.IsSettingsFile(n)).ToArray();
        using (var dialog = new LayoutPreview(Path.GetFileName(SelectedPath), names,
            name => File.OpenRead(Path.Combine(SelectedPath,name)))) dialog.ShowDialog(this);
    }

    void PreviewZip()
    {
        using (var pick = new OpenFileDialog { Title = "Preview a backup", InitialDirectory = backups, Filter = "Orbital backup|*.zip" }) {
            if (pick.ShowDialog(this) != DialogResult.OK) return;
            using (var stream = File.OpenRead(pick.FileName))
            using (var archive = new ZipArchive(stream)) {
                var names = Snapshots.Inspect(archive).Where(n => n.StartsWith("profile/")).Select(Path.GetFileName)
                    .Where(n => LayoutPreview.IsCharacter(n) || SavedDisplay.IsSettingsFile(n)).ToArray();
                using (var dialog = new LayoutPreview(Path.GetFileName(pick.FileName), names,
                    name => archive.GetEntry("profile/" + name).Open(), true))
                    if (dialog.ShowDialog(this) == DialogResult.OK) ConfirmRestore(archive);
            }
        }
    }

    void Recover()
    {
        Directory.CreateDirectory(backups);
        using (var pick = new OpenFileDialog { Title = "Choose a local backup", InitialDirectory = backups, Filter = "Orbital backup|*.zip" }) {
            if (pick.ShowDialog(this) != DialogResult.OK) return;
            using (var stream = File.OpenRead(pick.FileName))
            using (var archive = new ZipArchive(stream)) {
                ConfirmRestore(archive);
            }
        }
    }
    void ConfirmRestore(ZipArchive archive)
    {
        var names = Snapshots.Inspect(archive);
        int layouts = names.Count(n => n.StartsWith("profile/"));
        int overviews = names.Length - layouts;
        string profileName = "Recovered_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string target = null;
        string preview = "";
        if (layouts > 0) {
            if (Overview || sources.SelectedIndex < 0)
                throw new IOException("Open EVE once on this PC, close it, then click Refresh to find its settings.");
            target = Path.Combine(Path.GetDirectoryName(SelectedPath), "settings_" + profileName);
            preview = "Create a new launcher profile named " + profileName + " beside " + ProfileLabel(SelectedPath) + ".";
            preview += names.Any(n => n.StartsWith("profile/") && SavedDisplay.IsSettingsFile(Path.GetFileName(n)))
                ? "\n\nThis backup includes saved client display preferences."
                : "\n\nThis backup has no saved public display preferences file. It may be an older backup or the source profile may lack that file.";
            preview += " For the closest window placement, use the original game window size and UI scale, especially on a different monitor.";
        }
        if (overviews > 0) preview += "\nRestore " + overviews + " overview exports to Documents\\EVE\\Overview. Existing files are kept.";
        if (MessageBox.Show(this, preview.Trim(), "Restore backup?", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
        Snapshots.Restore(archive, target, exports);
        Discover();
        string next = layouts > 0
            ? "In the EVE launcher, select your account and open its Settings tab. Under Choose Profile, select "
                + profileName + ", then launch EVE.\n\nIf the profile is missing, try fully quitting and reopening the launcher."
            : "For this overview-only restore, skip the launcher step.";
        if (overviews > 0) next += "\n\nImport the restored overview exports from inside EVE.";
        status.Text = "Backup restored.";
        MessageBox.Show(this, next.Trim(), "Backup restored");
    }

    [STAThread] static void Main()
    {
        Application.EnableVisualStyles();
        Application.Run(new Orbital());
    }
}



