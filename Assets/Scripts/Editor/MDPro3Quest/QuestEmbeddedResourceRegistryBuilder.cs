using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace MDPro3.EditorTools
{
    internal static class QuestEmbeddedResourceRegistryBuilder
    {
        public const string AssetPath = "Assets/Resources/Quest/embedded_resource_registry.asset";

        public static QuestEmbeddedResourceRegistry Ensure(QuestCriticalResourceManifestData manifest)
        {
            if (manifest == null || manifest.Entries == null)
                throw new InvalidDataException("Quest embedded resource registry requires a valid manifest.");

            var registry = AssetDatabase.LoadAssetAtPath<QuestEmbeddedResourceRegistry>(AssetPath);
            if (registry == null)
            {
                registry = ScriptableObject.CreateInstance<QuestEmbeddedResourceRegistry>();
                AssetDatabase.CreateAsset(registry, AssetPath);
            }

            var embeddedEntries = new List<QuestEmbeddedResourceEntry>();
            foreach (var entry in manifest.Entries)
            {
                if (entry == null || !entry.EmbeddedFallback || string.IsNullOrWhiteSpace(entry.Key))
                    continue;
                var expectedType = ResolveExpectedType(entry.Kind);
                var asset = LoadFirstAsset(entry.SourcePaths, expectedType);
                if (asset == null)
                    throw new InvalidDataException(
                        "Quest embedded fallback source is missing or has the wrong type: " + entry.Key);
                embeddedEntries.Add(new QuestEmbeddedResourceEntry
                {
                    Key = entry.Key,
                    Asset = asset
                });
            }

            embeddedEntries.Sort((left, right) => string.Compare(left.Key, right.Key, StringComparison.OrdinalIgnoreCase));
            registry.SetEntries(embeddedEntries);
            EditorUtility.SetDirty(registry);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(AssetPath, ImportAssetOptions.ForceUpdate);
            Debug.LogFormat("Quest embedded resource registry ready. Entries={0}, Path={1}", embeddedEntries.Count, AssetPath);
            return registry;
        }

        private static UnityEngine.Object LoadFirstAsset(string[] paths, Type expectedType)
        {
            if (paths == null || expectedType == null)
                return null;
            foreach (var path in paths)
            {
                if (string.IsNullOrWhiteSpace(path))
                    continue;
                var asset = AssetDatabase.LoadAssetAtPath(path.Replace('\\', '/'), expectedType);
                if (asset != null)
                    return asset;
            }
            return null;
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
    }
}
