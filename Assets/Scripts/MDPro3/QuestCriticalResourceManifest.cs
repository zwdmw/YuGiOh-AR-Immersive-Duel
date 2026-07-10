using System;
using UnityEngine;

namespace MDPro3
{
    [Serializable]
    public sealed class QuestCriticalResourceEntry
    {
        public string Key = string.Empty;
        public string Kind = string.Empty;
        public bool Required = true;
        public bool CatalogRequired = true;
        public bool EmbeddedFallback;
        public string[] SourcePaths = Array.Empty<string>();
        public string[] FallbackKeys = Array.Empty<string>();
    }

    [Serializable]
    public sealed class QuestCriticalResourceManifestData
    {
        public int Version = 1;
        public QuestCriticalResourceEntry[] Entries = Array.Empty<QuestCriticalResourceEntry>();
    }

    public static class QuestCriticalResourceManifest
    {
        public const string ResourcePath = "Quest/critical_resource_manifest";

        public static QuestCriticalResourceManifestData Load()
        {
            var asset = Resources.Load<TextAsset>(ResourcePath);
            if (asset == null || string.IsNullOrWhiteSpace(asset.text))
                return null;
            try
            {
                return JsonUtility.FromJson<QuestCriticalResourceManifestData>(asset.text);
            }
            catch (Exception exception)
            {
                Debug.LogErrorFormat("Quest critical resource manifest parse failed: {0}", exception.Message);
                return null;
            }
        }
    }
}
