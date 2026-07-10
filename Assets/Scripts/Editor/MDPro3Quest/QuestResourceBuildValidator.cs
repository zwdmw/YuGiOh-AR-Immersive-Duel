using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace MDPro3.EditorTools
{
    internal static class QuestResourceBuildValidator
    {
        private const string CatalogPath = "Assets/StreamingAssets/aa/catalog.bin";

        public static void Validate()
        {
            var manifest = QuestCriticalResourceManifest.Load();
            if (manifest == null || manifest.Entries == null || manifest.Entries.Length == 0)
                throw new InvalidDataException("Quest critical resource manifest is missing or empty.");
            if (!File.Exists(CatalogPath))
                throw new FileNotFoundException("Quest Addressables catalog is missing.", CatalogPath);

            var catalogBytes = File.ReadAllBytes(CatalogPath);
            var failures = new List<string>();
            var warnings = new List<string>();
            var validated = 0;
            foreach (var entry in manifest.Entries)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.Key))
                    continue;
                var issues = entry.Required ? failures : warnings;
                ValidateSource(entry, issues);
                if (entry.CatalogRequired && !CatalogContains(catalogBytes, entry.Key))
                    issues.Add(entry.Key + ": key is missing from " + CatalogPath);
                ValidateFallbacks(catalogBytes, entry, warnings);
                validated += 1;
            }

            foreach (var warning in warnings)
                Debug.LogWarning("Quest resource manifest: " + warning);
            if (failures.Count > 0)
                throw new InvalidDataException(
                    "Quest critical resource validation failed:\n - " + string.Join("\n - ", failures));

            Debug.LogFormat(
                "Quest critical resource manifest validated. Version={0}, Entries={1}, Warnings={2}, CatalogBytes={3}",
                manifest.Version,
                validated,
                warnings.Count,
                catalogBytes.Length);
        }

        private static void ValidateSource(QuestCriticalResourceEntry entry, List<string> issues)
        {
            if (entry.SourcePaths == null || entry.SourcePaths.Length == 0)
            {
                issues.Add(entry.Key + ": no source path is declared");
                return;
            }

            foreach (var path in entry.SourcePaths)
            {
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                    continue;
                if (IsExpectedAssetType(path, entry.Kind))
                    return;
                issues.Add(entry.Key + ": source has wrong type for " + entry.Kind + " at " + path);
                return;
            }
            issues.Add(entry.Key + ": none of the declared source paths exist");
        }

        private static bool IsExpectedAssetType(string path, string kind)
        {
            if (string.Equals(kind, "Scene", StringComparison.OrdinalIgnoreCase))
                return path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase);
            var type = ResolveExpectedType(kind);
            if (type == null)
                return false;
            var asset = AssetDatabase.LoadAssetAtPath(path.Replace('\\', '/'), type);
            return asset != null;
        }

        private static Type ResolveExpectedType(string kind)
        {
            if (string.Equals(kind, "GameObject", StringComparison.OrdinalIgnoreCase))
                return typeof(GameObject);
            if (string.Equals(kind, "ScriptableObject", StringComparison.OrdinalIgnoreCase))
                return typeof(ScriptableObject);
            if (string.Equals(kind, "Sprite", StringComparison.OrdinalIgnoreCase))
                return typeof(Sprite);
            if (string.Equals(kind, "AudioClip", StringComparison.OrdinalIgnoreCase))
                return typeof(AudioClip);
            if (string.Equals(kind, "TMP_FontAsset", StringComparison.OrdinalIgnoreCase))
                return typeof(TMP_FontAsset);
            if (string.Equals(kind, "TextAsset", StringComparison.OrdinalIgnoreCase))
                return typeof(TextAsset);
            return null;
        }

        private static void ValidateFallbacks(byte[] catalogBytes, QuestCriticalResourceEntry entry, List<string> warnings)
        {
            if (entry.FallbackKeys == null)
                return;
            foreach (var fallback in entry.FallbackKeys)
                if (!string.IsNullOrWhiteSpace(fallback) && !CatalogContains(catalogBytes, fallback))
                    warnings.Add(entry.Key + ": fallback key is missing from catalog: " + fallback);
        }

        private static bool CatalogContains(byte[] catalogBytes, string key)
        {
            if (catalogBytes == null || catalogBytes.Length == 0 || string.IsNullOrEmpty(key))
                return false;
            var needle = Encoding.UTF8.GetBytes(key);
            for (var offset = 0; offset <= catalogBytes.Length - needle.Length; offset += 1)
            {
                var matched = true;
                for (var index = 0; index < needle.Length; index += 1)
                    if (catalogBytes[offset + index] != needle[index])
                    {
                        matched = false;
                        break;
                    }
                if (matched)
                    return true;
            }
            return false;
        }
    }
}
