using System;
using System.IO;
using System.IO.Compression;
using System.Linq;

internal static class RecoveryTest
{
    static void Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "OrbitalTest-" + Guid.NewGuid());
        Directory.CreateDirectory(root);
        try {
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

