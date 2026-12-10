using Jotunn.Entities;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;

namespace DvergerAutomation.Common {
    internal static class LocalizationLoader {

        internal static string LocalizationFolder = "Localizations";
        private const string BuiltInFolder = "Built-in";

        // Each embedded Localizations/<Language>.json is copied into the config folder, where players may edit it.
        // The language name must be one of Jotunn's folder names:
        // https://valheim-modding.github.io/Jotunn/data/localization/language-list.html
        // Built-in/<Language>.json beside it records the text this version shipped. The next version compares the
        // player's file with it to tell text the player changed, which stays, from text the mod has reworded since.
        internal static void AddLocalizations() {
            CustomLocalization localization = DvergerAutomation.Localization;
            string folder = Path.Combine(BepInEx.Paths.ConfigPath, ValConfig.cfgFolder, LocalizationFolder);
            string builtInFolder = Path.Combine(folder, BuiltInFolder);
            Directory.CreateDirectory(builtInFolder);
            foreach (string resource in Assembly.GetExecutingAssembly().GetManifestResourceNames()) {
                if (!resource.Contains(LocalizationFolder)) { continue; }
                // Resource names look like DvergerAutomation.Localizations.English.json.
                string language = resource.Split('.')[2];
                // The embedded files may carry // comments, which JSON does not allow.
                string builtInText = Regex.Replace(ReadEmbeddedResourceFile(resource), @"\/\/.*", "");
                string playerPath = Path.Combine(folder, language + ".json");
                string builtInPath = Path.Combine(builtInFolder, language + ".json");
                string text = builtInText;
                if (File.Exists(playerPath)) {
                    try {
                        Dictionary<string, string> player = Parse(File.ReadAllText(playerPath));
                        Merge(Parse(builtInText), player, ReadLastBuiltIn(builtInPath));
                        text = SimpleJson.SimpleJson.SerializeObject(player);
                    } catch (Exception ex) {
                        Logger.LogWarning($"The translation file {playerPath} could not be read ({ex.Message}); it is replaced with the built-in one.");
                    }
                }
                File.WriteAllText(playerPath, text);
                File.WriteAllText(builtInPath, builtInText);
                localization.AddJsonFile(language, text);
                Logger.LogDebug($"Added localization: '{language}'");
            }
        }

        // The player's file takes keys added since, drops keys the mod no longer has, and follows the mod's
        // rewording wherever the player left the text as it was shipped.
        private static void Merge(Dictionary<string, string> builtIn, Dictionary<string, string> player, Dictionary<string, string> lastBuiltIn) {
            foreach (string key in new List<string>(player.Keys)) {
                if (!builtIn.ContainsKey(key)) { player.Remove(key); }
            }
            foreach (KeyValuePair<string, string> entry in builtIn) {
                if (!player.TryGetValue(entry.Key, out string text) || (text != entry.Value && AsShipped(entry.Key, text, entry.Value, lastBuiltIn))) {
                    player[entry.Key] = entry.Value;
                }
            }
        }

        private static bool AsShipped(string key, string text, string current, Dictionary<string, string> lastBuiltIn) {
            if (lastBuiltIn != null) {
                return lastBuiltIn.TryGetValue(key, out string shipped) && text == shipped;
            }
            // Files from 0.12.4 and earlier came without a Built-in copy. Since then the text changed only by
            // spelling Dvergr and Autosorter as the game and the piece name do, and in the Hopper panel's description.
            return text.Replace("Dverger", "Dvergr").Replace("AutoSorter", "Autosorter") == current
                || (key == "DA_hopper_targets_desc" && text == "Configure Targets.");
        }

        private static Dictionary<string, string> ReadLastBuiltIn(string path) {
            if (!File.Exists(path)) { return null; }
            try {
                return Parse(File.ReadAllText(path));
            } catch (Exception) {
                return null;
            }
        }

        private static Dictionary<string, string> Parse(string json) {
            return SimpleJson.SimpleJson.DeserializeObject<Dictionary<string, string>>(json);
        }

        private static string ReadEmbeddedResourceFile(string filename) {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(filename)) {
                using (var reader = new StreamReader(stream)) {
                    return reader.ReadToEnd();
                }
            }
        }
    }
}
