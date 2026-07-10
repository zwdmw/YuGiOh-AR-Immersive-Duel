using System;
using UnityEngine;

namespace MDPro3
{
    [Serializable]
    internal sealed class QuestDuelFieldTriggerMap
    {
        public string Source = string.Empty;
        public string Target = string.Empty;
    }

    [Serializable]
    internal sealed class QuestDuelFieldProfileData
    {
        public string Key = "default";
        public string[] PathTokens = Array.Empty<string>();
        public Vector3 LocalOffset = Vector3.zero;
        public Vector3 LocalEulerAngles = Vector3.zero;
        public Color EnvironmentColor = new Color(0.09f, 0.12f, 0.155f, 1f);
        public string[] HiddenPathTokens = Array.Empty<string>();
        public string[] AnimatedPathTokens = Array.Empty<string>();
        public string[] DisableAnimationPathTokens = Array.Empty<string>();
        public string[] DisabledTriggerNames = Array.Empty<string>();
        public QuestDuelFieldTriggerMap[] TriggerMappings = Array.Empty<QuestDuelFieldTriggerMap>();
        public float EnvironmentAnimationSpeed = 1f;

        public bool Matches(string resourcePath)
        {
            if (string.IsNullOrEmpty(resourcePath) || PathTokens == null)
                return false;

            foreach (var token in PathTokens)
            {
                if (!string.IsNullOrEmpty(token)
                    && resourcePath.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        public bool ShouldHidePath(string normalizedPath)
        {
            if (string.IsNullOrEmpty(normalizedPath) || HiddenPathTokens == null)
                return false;

            foreach (var token in HiddenPathTokens)
            {
                if (!string.IsNullOrEmpty(token)
                    && normalizedPath.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        public bool ShouldTrackAnimationPath(string normalizedPath, bool hasAnimatorAncestor)
        {
            if (ShouldDisableAnimationPath(normalizedPath))
                return false;
            if (MatchesAny(normalizedPath, AnimatedPathTokens))
                return true;
            return hasAnimatorAncestor && (AnimatedPathTokens == null || AnimatedPathTokens.Length == 0);
        }

        public bool ShouldDisableAnimationPath(string normalizedPath)
        {
            return MatchesAny(normalizedPath, DisableAnimationPathTokens);
        }

        public string ResolveTriggerName(string sourceTrigger)
        {
            if (string.IsNullOrEmpty(sourceTrigger) || MatchesExact(sourceTrigger, DisabledTriggerNames))
                return string.Empty;
            if (TriggerMappings != null)
            {
                foreach (var mapping in TriggerMappings)
                    if (mapping != null
                        && string.Equals(mapping.Source, sourceTrigger, StringComparison.OrdinalIgnoreCase))
                        return mapping.Target ?? string.Empty;
            }
            return sourceTrigger;
        }

        private static bool MatchesAny(string normalizedPath, string[] tokens)
        {
            if (string.IsNullOrEmpty(normalizedPath) || tokens == null)
                return false;
            foreach (var token in tokens)
                if (!string.IsNullOrEmpty(token)
                    && normalizedPath.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            return false;
        }

        private static bool MatchesExact(string value, string[] candidates)
        {
            if (string.IsNullOrEmpty(value) || candidates == null)
                return false;
            foreach (var candidate in candidates)
                if (!string.IsNullOrEmpty(candidate)
                    && string.Equals(value, candidate, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }
    }

    internal static class QuestDuelFieldProfileCatalog
    {
        private const string ResourcePath = "Quest/duel_field_profiles";

        [Serializable]
        private sealed class ProfileCollection
        {
            public QuestDuelFieldProfileData[] Profiles = Array.Empty<QuestDuelFieldProfileData>();
        }

        private static readonly QuestDuelFieldProfileData DefaultProfile = new QuestDuelFieldProfileData();
        private static ProfileCollection collection;
        private static bool loaded;

        public static QuestDuelFieldProfileData Resolve(string nearPath, string farPath)
        {
            EnsureLoaded();
            var combinedPath = ((nearPath ?? string.Empty) + "|" + (farPath ?? string.Empty))
                .Replace('\\', '/');
            if (collection != null && collection.Profiles != null)
            {
                foreach (var profile in collection.Profiles)
                    if (profile != null && profile.Matches(combinedPath))
                        return profile;
            }
            return DefaultProfile;
        }

        private static void EnsureLoaded()
        {
            if (loaded)
                return;
            loaded = true;

            var asset = Resources.Load<TextAsset>(ResourcePath);
            if (asset == null)
            {
                Debug.LogWarningFormat(
                    "Quest duel field profile catalog missing at Resources/{0}.json; using default layout.",
                    ResourcePath);
                collection = new ProfileCollection();
                return;
            }

            try
            {
                collection = JsonUtility.FromJson<ProfileCollection>(asset.text) ?? new ProfileCollection();
                Debug.LogFormat(
                    "Quest duel field profile catalog loaded. Profiles={0}",
                    collection.Profiles == null ? 0 : collection.Profiles.Length);
            }
            catch (Exception exception)
            {
                collection = new ProfileCollection();
                Debug.LogErrorFormat("Quest duel field profile catalog parse failed: {0}", exception);
            }
        }
    }
}
