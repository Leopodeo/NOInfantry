using System;
using System.IO;

namespace NOInfantry.Squads
{
    // Installs only flat, game-native mission data. Existing player missions are
    // never modified, even if they contain only one of the expected files.
    public static class BundledMissionInstaller
    {
        public static int Install(string pluginFolder, string persistentDataPath, Action<string> info, Action<string> warning)
        {
            int installed = 0;
            try
            {
                string bundled = Path.GetFullPath(Path.Combine(pluginFolder, "Missions"));
                if (!Directory.Exists(bundled)) return 0;
                string playerData = Path.GetFullPath(persistentDataPath);
                string destination = Path.GetFullPath(Path.Combine(playerData, "Missions"));
                if (String.Equals(bundled, destination, StringComparison.OrdinalIgnoreCase)) return 0;
                RequireOrdinaryDirectory(bundled);
                RequireNoReparseAncestors(destination);

                foreach (string mission in Directory.GetDirectories(bundled))
                {
                    try
                    {
                        string name = Path.GetFileName(mission);
                        if (!SafeName(name)) throw new IOException("Invalid mission folder name");
                        RequireOrdinaryDirectory(mission);
                        string main = Path.Combine(mission, name + ".json");
                        string meta = Path.Combine(mission, "meta.json");
                        RequireOrdinaryFile(main);
                        RequireOrdinaryFile(meta);
                        // No executable, scripts, archives, sidecar or spare files are copied.
                        // Reject anything except the native two-file mission format.
                        if (Directory.GetDirectories(mission).Length != 0 ||
                            Directory.GetFiles(mission).Length != 2)
                            throw new IOException("Expected exactly the mission JSON and meta.json");
                        Directory.CreateDirectory(destination);
                        RequireOrdinaryDirectory(destination);
                        string target = Path.Combine(destination, name);
                        if (Exists(target))
                        {
                            info?.Invoke("Bundled mission unchanged (player copy already exists): " + name);
                            continue;
                        }
                        // Stage beside the Missions directory, then rename atomically on
                        // the same volume; a failed copy cannot leave a partial mission.
                        string stage = Path.Combine(playerData, "NOInfantry-MissionInstall-" + Guid.NewGuid().ToString("N"));
                        if (Exists(stage)) throw new IOException("Temporary folder collision");
                        Directory.CreateDirectory(stage);
                        try
                        {
                            RequireOrdinaryDirectory(stage);
                            File.Copy(main, Path.Combine(stage, name + ".json"), false);
                            File.Copy(meta, Path.Combine(stage, "meta.json"), false);
                            RequireOrdinaryDirectory(destination);
                            if (Exists(target))
                            {
                                info?.Invoke("Bundled mission unchanged (player copy appeared): " + name);
                                continue;
                            }
                            // Unlike a copy/replace operation, Move refuses existing destinations.
                            Directory.Move(stage, target);
                            installed++;
                            info?.Invoke("Bundled mission installed: " + name);
                        }
                        finally
                        {
                            // Delete only our known temporary files, never a user's directory.
                            if (Directory.Exists(stage))
                            {
                                try
                                {
                                    RequireOrdinaryDirectory(stage);
                                    File.Delete(Path.Combine(stage, name + ".json"));
                                    File.Delete(Path.Combine(stage, "meta.json"));
                                    Directory.Delete(stage, false);
                                }
                                catch (Exception ex) { warning?.Invoke("Could not clean temporary mission folder: " + ex.Message); }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        warning?.Invoke("Skipped bundled mission '" + Path.GetFileName(mission) + "': " + ex.Message);
                    }
                }
            }
            catch (Exception ex) { warning?.Invoke("Bundled mission installation skipped: " + ex.Message); }
            return installed;
        }

        private static bool SafeName(string name)
        {
            if (String.IsNullOrWhiteSpace(name) || name == "." || name == ".." ||
                name.Equals("meta", StringComparison.OrdinalIgnoreCase) ||
                name.EndsWith(".") || name.EndsWith(" ") ||
                name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                return false;
            string stem = name.Split('.')[0].ToUpperInvariant();
            if (stem == "CON" || stem == "PRN" || stem == "AUX" || stem == "NUL" ||
                (stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) &&
                 stem[3] >= '1' && stem[3] <= '9')) return false;
            return true;
        }

        private static bool Exists(string path)
        {
            try { File.GetAttributes(path); return true; }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }

        private static void RequireNoReparseAncestors(string path)
        {
            for (DirectoryInfo d = new DirectoryInfo(path); d != null; d = d.Parent)
            {
                if (!Exists(d.FullName)) continue;
                FileAttributes a = File.GetAttributes(d.FullName);
                if ((a & FileAttributes.ReparsePoint) != 0 || (a & FileAttributes.Directory) == 0)
                    throw new IOException("Non-ordinary directory in mission path");
            }
        }

        private static void RequireOrdinaryDirectory(string path)
        {
            RequireNoReparseAncestors(path);
            if (!Directory.Exists(path)) throw new DirectoryNotFoundException(path);
        }

        private static void RequireOrdinaryFile(string path)
        {
            FileAttributes a = File.GetAttributes(path);
            if ((a & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new IOException("Non-ordinary mission file");
        }
    }
}

