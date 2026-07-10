using ICSharpCode.SharpZipLib.Zip;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace MDPro3
{
    public static class A35RandomDeckZipProvider
    {
        private const string ZipOption = "A35RandomDeckZip";
        private const string DeckNameOption = "A35RandomDeckName";
        private const string DefaultDeckName = "A35RandomQuest";
        private static readonly object RandomLock = new object();
        private static readonly System.Random Random = new System.Random();

        public static bool HasRandomDeckZipCommand(string command)
        {
            return !string.IsNullOrWhiteSpace(GetCommandValue(command, ZipOption));
        }

        public static bool TryPrepareDeckFromCommand(
            string command,
            out string deckName,
            out string selectedEntry,
            out string error
        )
        {
            deckName = GetSafeDeckName(GetCommandValue(command, DeckNameOption), DefaultDeckName);
            selectedEntry = string.Empty;
            error = string.Empty;

            string zipPath = GetCommandValue(command, ZipOption);
            if (string.IsNullOrWhiteSpace(zipPath))
            {
                error = "missing " + ZipOption;
                return false;
            }

            zipPath = NormalizeLocalPath(zipPath);
            if (!File.Exists(zipPath))
            {
                error = "deck zip not found: " + Path.GetFullPath(zipPath);
                return false;
            }

            try
            {
                using (FileStream file = File.OpenRead(zipPath))
                using (ZipFile zip = new ZipFile(file))
                {
                    List<ZipEntry> decks = FindDeckEntries(zip);
                    if (decks.Count == 0)
                    {
                        error = "no .ydk deck files in zip: " + zipPath;
                        return false;
                    }

                    string content = null;
                    ZipEntry selected = null;
                    int attempts = Math.Min(64, decks.Count);
                    for (int i = 0; i < attempts; i++)
                    {
                        selected = decks[Next(decks.Count)];
                        content = ReadEntryText(zip, selected);
                        if (IsUsableYdk(content))
                            break;

                        selected = null;
                        content = null;
                    }

                    if (selected == null || string.IsNullOrWhiteSpace(content))
                    {
                        error = "could not sample a usable .ydk from zip: " + zipPath;
                        return false;
                    }

                    Directory.CreateDirectory(Program.deckPath);
                    string deckPath = Path.Combine(Program.deckPath, deckName + Program.ydkExpansion);
                    File.WriteAllText(deckPath, NormalizeYdk(content), new UTF8Encoding(false));

                    selectedEntry = selected.Name;
                    WriteMetadata(deckPath, zipPath, selectedEntry);
                    Config.Set("A35LastRandomDeckZip", zipPath);
                    Config.Set("A35LastRandomDeckEntry", selectedEntry);
                    Config.Set("A35LastRandomDeckName", deckName);
                    Config.Save();

                    Debug.LogFormat(
                        "A35 random deck selected: zip={0}, entry={1}, deck={2}",
                        zipPath,
                        selectedEntry,
                        deckPath);
                    return true;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Debug.LogWarning("A35 random deck setup failed: " + ex);
                return false;
            }
        }

        private static List<ZipEntry> FindDeckEntries(ZipFile zip)
        {
            var result = new List<ZipEntry>();
            foreach (ZipEntry entry in zip)
            {
                if (entry == null || !entry.IsFile || entry.Size <= 0)
                    continue;
                if (!entry.Name.EndsWith(".ydk", StringComparison.OrdinalIgnoreCase))
                    continue;
                result.Add(entry);
            }
            return result;
        }

        private static string ReadEntryText(ZipFile zip, ZipEntry entry)
        {
            using (Stream stream = zip.GetInputStream(entry))
            using (StreamReader reader = new StreamReader(stream, Encoding.UTF8, true))
                return reader.ReadToEnd();
        }

        private static bool IsUsableYdk(string content)
        {
            if (string.IsNullOrWhiteSpace(content))
                return false;

            int cardLines = 0;
            using (StringReader reader = new StringReader(content))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    line = line.Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith("!"))
                        continue;

                    int cardId;
                    if (int.TryParse(line, out cardId) && cardId > 0)
                        cardLines++;
                }
            }
            return cardLines >= 40 && cardLines <= 90;
        }

        private static string NormalizeYdk(string content)
        {
            return content.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n").Trim() + "\r\n";
        }

        private static void WriteMetadata(string deckPath, string zipPath, string entry)
        {
            string metaPath = deckPath + ".a35.txt";
            string text =
                "zip=" + zipPath + Environment.NewLine +
                "entry=" + entry + Environment.NewLine +
                "selectedUtc=" + DateTime.UtcNow.ToString("O") + Environment.NewLine;
            File.WriteAllText(metaPath, text, new UTF8Encoding(false));
        }

        private static int Next(int maxValue)
        {
            lock (RandomLock)
                return Random.Next(maxValue);
        }

        private static string NormalizeLocalPath(string path)
        {
            path = path.Trim().Trim('"').Trim('\'').Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
            return path;
        }

        private static string GetSafeDeckName(string value, string defaultValue)
        {
            if (string.IsNullOrWhiteSpace(value))
                value = defaultValue;
            value = Regex.Replace(value.Trim(), @"[^A-Za-z0-9._-]+", "_");
            return string.IsNullOrWhiteSpace(value) ? defaultValue : value;
        }

        private static string GetCommandValue(string command, string key)
        {
            if (string.IsNullOrWhiteSpace(command) || string.IsNullOrWhiteSpace(key))
                return string.Empty;

            string pattern = @"(?:^|\s)" + Regex.Escape(key) + @"=(?:""([^""]*)""|'([^']*)'|(\S+))";
            Match match = Regex.Match(command, pattern, RegexOptions.IgnoreCase);
            if (!match.Success)
                return string.Empty;

            for (int i = 1; i < match.Groups.Count; i++)
            {
                if (match.Groups[i].Success)
                    return match.Groups[i].Value;
            }
            return string.Empty;
        }
    }
}
