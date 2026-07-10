using System;
using System.Collections.Generic;
using UnityEngine;

namespace MDPro3
{
    [Serializable]
    public sealed class QuestEmbeddedResourceEntry
    {
        public string Key = string.Empty;
        public UnityEngine.Object Asset;
    }

    public sealed class QuestEmbeddedResourceRegistry : ScriptableObject
    {
        public const string ResourcePath = "Quest/embedded_resource_registry";

        [SerializeField] private List<QuestEmbeddedResourceEntry> entries = new List<QuestEmbeddedResourceEntry>();
        private static QuestEmbeddedResourceRegistry instance;

        public static T Load<T>(string key) where T : UnityEngine.Object
        {
            var registry = GetInstance();
            if (registry == null || string.IsNullOrWhiteSpace(key))
                return null;
            foreach (var entry in registry.entries)
                if (entry != null
                    && string.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase)
                    && entry.Asset is T asset)
                    return asset;
            return null;
        }

        public bool Contains(string key, Type expectedType)
        {
            if (string.IsNullOrWhiteSpace(key) || expectedType == null)
                return false;
            foreach (var entry in entries)
                if (entry != null
                    && string.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase)
                    && entry.Asset != null
                    && expectedType.IsAssignableFrom(entry.Asset.GetType()))
                    return true;
            return false;
        }

        public void SetEntries(List<QuestEmbeddedResourceEntry> value)
        {
            entries = value ?? new List<QuestEmbeddedResourceEntry>();
            instance = this;
        }

        private static QuestEmbeddedResourceRegistry GetInstance()
        {
            if (instance == null)
                instance = Resources.Load<QuestEmbeddedResourceRegistry>(ResourcePath);
            return instance;
        }
    }
}
