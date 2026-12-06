using System;
using System.IO;
using System.IO.Compression;
using System.Linq;

internal static class RecoveryTest
{
    // A synthetic blue.Marshal settings dictionary with a shared string key, timestamp and geometry.
    static void PreviewTest(string root)
    {
        const string yaml = "device:\n  FullScreenSettings:\n  - 42\n  - {height: 1600,\n    width: 3840}\n  UIScaleFullscreen: [42, 1.25]\n";
        using (var settings = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(yaml))) {
            var modes = SavedDisplay.Read(settings);
            if (modes.Count != 1 || !SavedDisplay.Label(new System.Drawing.Size(3072,1280), modes).Contains("3840 × 1600 px")
                || !SavedDisplay.Label(new System.Drawing.Size(3072,1152), modes).Contains("unknown"))
                throw new Exception("Preview must distinguish saved pixels from layout units.");
        }
        byte[] bytes;
        using (var data = new MemoryStream())
        using (var writer = new BinaryWriter(data)) {
            writer.Write((byte)126); writer.Write(1);
            writer.Write(new byte[] { 22, 3, 8, 83, 8 });
            writer.Write(System.Text.Encoding.ASCII.GetBytes("overview"));
            writer.Write(new byte[] { 44, 47, 1, 42, 22, 1, 20, 6 });
            foreach (short n in new short[] { 900, 150, 300, 400, 1600, 900 }) {
                writer.Write((byte)5); writer.Write(n);
            }
            writer.Write(new byte[] { 27, 1, 19, 25 });
            writer.Write(System.Text.Encoding.ASCII.GetBytes("windowSizesAndPositions_1"));
            writer.Write(new byte[] { 44,47,1,42,22,3,1,19,4 });
            writer.Write(System.Text.Encoding.ASCII.GetBytes("mail"));
            foreach (string tab in new[] {"chatchannel_a","chatchannel_b"}) {
                writer.Write(new byte[] {19,3,49,50,51,19,(byte)tab.Length});
                writer.Write(System.Text.Encoding.ASCII.GetBytes(tab));
            }
            writer.Write(new byte[] {19,(byte)"stacksWindows".Length});
            writer.Write(System.Text.Encoding.ASCII.GetBytes("stacksWindows"));
            writer.Write(1);
            bytes = data.ToArray();
        }
        var fixture = bytes.ToList();
        fixture.RemoveRange(10,8);
        fixture[9] = 3;
        fixture.InsertRange(10,System.Text.Encoding.ASCII.GetBytes("123"));
        using (var numeric = new MemoryStream(fixture.ToArray()))
            if (LayoutReader.Read(numeric).Single().Label != "Chat stack 123 (2 tabs)")
                throw new Exception("Chat stack members must be counted, skipping unassigned windows.");
        using (var chatForm = new LayoutPreview("Chat", new[]{"core_char_1.dat"}, n => new MemoryStream(fixture.ToArray()))) {
            var grid = chatForm.Controls.OfType<System.Windows.Forms.TableLayoutPanel>().Single();
            var items = grid.Controls.OfType<System.Windows.Forms.ListBox>().Single();
            var area = (System.Windows.Forms.TableLayoutPanel)grid.GetControlFromPosition(1,2);
            var toggle = area.GetControlFromPosition(0,1).Controls.OfType<System.Windows.Forms.CheckBox>().Single();
            if (!toggle.Checked || items.Items.Count != 1) throw new Exception("Chat should start visible.");
            toggle.Checked = false;
            if (items.Items.Count != 0) throw new Exception("Selected chat stack remained visible.");
            toggle.Checked = true;
            if (((SavedWindow)items.SelectedItem).Label != "Chat stack 123 (2 tabs)") throw new Exception("Chat did not reappear.");
        }
        string profile = Directory.CreateDirectory(Path.Combine(root,"preview")).FullName;
        const string name = "core_char_123.dat";
        File.WriteAllBytes(Path.Combine(profile,name),bytes);
        string zip = Path.Combine(root,"preview.zip");
        Snapshots.Save(profile,null,zip);
        using (var stream = File.OpenRead(zip))
        using (var archive = new ZipArchive(stream))
        using (var entry = archive.GetEntry("profile/" + name).Open()) {
            var w = LayoutReader.Read(entry).Single();
            if (w.Name != "overview" || w.Canvas != new System.Drawing.Size(1600,900)
                || w.Bounds != new System.Drawing.Rectangle(900,150,300,400)) throw new Exception("Incorrect layout geometry.");
        }
        using (var form = new LayoutPreview("Test", new[] { name }, n => File.OpenRead(Path.Combine(profile,n)),true))
        using (var image = new System.Drawing.Bitmap(form.Width,form.Height)) {
            form.CreateControl();
            form.DrawToBitmap(image,new System.Drawing.Rectangle(0,0,image.Width,image.Height));
            if (form.Controls.OfType<System.Windows.Forms.TableLayoutPanel>()
                .Single().Controls.OfType<System.Windows.Forms.ListBox>().Single().Items.Count != 1)
                throw new Exception("Preview picker failed.");
            var grid = form.Controls.OfType<System.Windows.Forms.TableLayoutPanel>().Single();
            var area = (System.Windows.Forms.TableLayoutPanel)grid.GetControlFromPosition(1,2);
            var map = area.GetControlFromPosition(0,0);
            var guide = area.GetControlFromPosition(0,1).Controls.OfType<System.Windows.Forms.ComboBox>().Single();
            using (var screen = new System.Drawing.Bitmap(map.Width,map.Height)) {
                int left = (int)((map.Width - Math.Min(map.Width-20, (map.Height-20)*1600f/900))/2) + 3;
                int right = map.Width - 1 - left;
                for (int side = 0; side < 3; side++) {
                    guide.SelectedIndex = side;
                    map.DrawToBitmap(screen,map.ClientRectangle);
                    int rail = System.Drawing.Color.FromArgb(35,48,56).ToArgb();
                    if ((screen.GetPixel(left,map.Height/2).ToArgb() == rail) != (side == 0)
                        || (screen.GetPixel(right,map.Height/2).ToArgb() == rail) != (side == 1))
                        throw new Exception("Unexpected Neocom guide position.");
                }
            }
        }
        for (int length = 0; length < bytes.Length; length++)
            using (var partial = new MemoryStream(bytes,0,length))
                if (LayoutReader.Read(partial).Count != 0) throw new Exception("Truncated preview accepted.");
    }

    static void Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "OrbitalTest-" + Guid.NewGuid());
        Directory.CreateDirectory(root);
        try {
            PreviewTest(root);
            string cache = Directory.CreateDirectory(Path.Combine(root, "cache")).FullName;
            foreach (string install in new[] { "c_eve_tranquility", "d_eve_tranquility", "e_eve_singularity", "custom" })
                Directory.CreateDirectory(Path.Combine(cache, install, "settings_Main"));
            var labels = Orbital.FindProfiles(cache).Select(Orbital.ProfileLabel).ToArray();
            if (labels.Distinct().Count() != 4 || !labels.Contains("custom / Main")
                || !labels.Contains("Tranquility / Main    [c_eve_tranquility]")
                || !labels.Contains("Singularity / Main    [e_eve_singularity]"))
                throw new Exception("Installation and server discovery failed.");
            foreach (string install in new[] { "a_stillness.servers.evefrontier.com", "z_serenity", "a_thunderdome" })
                Directory.CreateDirectory(Path.Combine(cache, install, "settings_Default"));
            var order = Orbital.FindProfiles(cache).Select(p => Path.GetFileName(Path.GetDirectoryName(p))).ToArray();
            if (!order.SequenceEqual(new[] { "c_eve_tranquility", "d_eve_tranquility", "z_serenity",
                "custom", "e_eve_singularity", "a_thunderdome", "a_stillness.servers.evefrontier.com" }))
                throw new Exception("Server priority or first selection failed.");
            foreach (bool overview in new bool[] { false, true }) {
                string name = overview ? "FW main.yaml" : "core_char_123.dat";
                string source = Directory.CreateDirectory(Path.Combine(root, overview ? "Overview" : "settings_Default")).FullName;
                byte[] original = new byte[] {0, 10, 128, 255};
                File.WriteAllBytes(Path.Combine(source, name), original);
                File.WriteAllText(Path.Combine(source, "unrelated.txt"), "excluded");
                string zip = source + ".zip";
                Snapshots.Save(overview ? null : source, overview ? source : null, zip);
                using (var stream = File.OpenRead(zip))
                using (var archive = new ZipArchive(stream)) {
                    string target = source + "_recovered";
                    Snapshots.Restore(archive, overview ? null : target, target);
                    if (Directory.GetFiles(target).Length != 1 || !File.ReadAllBytes(Path.Combine(target, name)).SequenceEqual(original))
                        throw new Exception("Round trip failed");
                    if (overview) continue;
                    try { Snapshots.Restore(archive, overview ? null : target, target); }
                    catch (IOException) { continue; }
                    throw new Exception("Existing destination accepted");
                }
            }
            string combined = Path.Combine(root, "combined.zip");
            string savedExports = Path.Combine(root, "Overview");
            string profile = Path.Combine(root, "settings_Default");
            const string displayFile = "core_public_.yaml";
            byte[] displayBytes = System.Text.Encoding.UTF8.GetBytes("exampleResolution: [3440, 1440]\r\n");
            File.WriteAllBytes(Path.Combine(profile, displayFile), displayBytes);
            File.WriteAllText(Path.Combine(profile, "preferences.YML"), "sample");
            File.WriteAllText(Path.Combine(savedExports, displayFile), "separate overview");
            Snapshots.Save(Path.Combine(root, "settings_Default"), savedExports, combined);
            File.WriteAllText(Path.Combine(savedExports, "FW main.yaml"), "existing");
            using (var stream = File.OpenRead(combined))
            using (var archive = new ZipArchive(stream)) {
                string recovered = Path.Combine(root, "settings_Test");
                Snapshots.Restore(archive, recovered, savedExports);
                if (!File.ReadAllBytes(Path.Combine(recovered, displayFile)).SequenceEqual(displayBytes)
                    || File.ReadAllText(Path.Combine(recovered, "preferences.YML")) != "sample"
                    || File.ReadAllText(Path.Combine(savedExports, "core_public_ (1).yaml")) != "separate overview")
                    throw new Exception("Profile YAML and overview exports must restore to their own folders.");
                if (!File.ReadAllBytes(Path.Combine(recovered, "core_char_123.dat")).SequenceEqual(File.ReadAllBytes(Path.Combine(savedExports, "FW main (1).yaml")))
                    || File.ReadAllText(Path.Combine(savedExports, "FW main.yaml")) != "existing")
                    throw new Exception("Combined recovery or collision handling failed.");
            }
            Console.WriteLine("Profile and overview recovery passed, including overwrite protection.");
        } finally { Directory.Delete(root, true); }
    }
}

