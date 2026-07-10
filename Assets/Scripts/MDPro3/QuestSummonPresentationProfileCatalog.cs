using System;
using UnityEngine;

namespace MDPro3
{
    [Serializable]
    public sealed class QuestSummonPresentationProfileData
    {
        public string Kind = string.Empty;
        public string PrimaryColor = string.Empty;
        public string SecondaryColor = string.Empty;
        public float GeometryScale = 1f;
        public float DurationScale = 1f;
        public float PulseSize = 0f;
        public float HapticScale = 1f;

        public Color ResolvePrimaryColor(Color fallback)
        {
            return ResolveColor(PrimaryColor, fallback);
        }

        public Color ResolveSecondaryColor(Color fallback)
        {
            return ResolveColor(SecondaryColor, fallback);
        }

        private static Color ResolveColor(string value, Color fallback)
        {
            if (string.IsNullOrWhiteSpace(value))
                return fallback;
            if (ColorUtility.TryParseHtmlString(value, out var color))
                return color;
            return fallback;
        }
    }

    [Serializable]
    public sealed class QuestSummonPresentationProfileCollection
    {
        public int Version = 1;
        public QuestSummonPresentationProfileData[] Profiles = Array.Empty<QuestSummonPresentationProfileData>();
    }

    public static class QuestSummonPresentationProfileCatalog
    {
        private const string ResourcePath = "Quest/summon_presentation_profiles";

        private static readonly QuestSummonPresentationProfileData DefaultProfile = new QuestSummonPresentationProfileData();
        private static QuestSummonPresentationProfileCollection collection;
        private static bool loaded;

        public static QuestSummonPresentationProfileCollection LoadForValidation()
        {
            var asset = Resources.Load<TextAsset>(ResourcePath);
            if (asset == null || string.IsNullOrWhiteSpace(asset.text))
                return null;
            return JsonUtility.FromJson<QuestSummonPresentationProfileCollection>(asset.text);
        }

        public static QuestSummonPresentationProfileData Resolve(DuelPresentationSummonKind kind)
        {
            EnsureLoaded();
            var kindName = kind.ToString();
            if (collection != null && collection.Profiles != null)
            {
                foreach (var profile in collection.Profiles)
                    if (profile != null && string.Equals(profile.Kind, kindName, StringComparison.OrdinalIgnoreCase))
                        return Normalize(profile);
            }
            return DefaultProfile;
        }

        private static QuestSummonPresentationProfileData Normalize(QuestSummonPresentationProfileData profile)
        {
            profile.GeometryScale = Mathf.Clamp(profile.GeometryScale, 0.5f, 2.5f);
            profile.DurationScale = Mathf.Clamp(profile.DurationScale, 0.4f, 2.5f);
            profile.PulseSize = Mathf.Clamp(profile.PulseSize, 0f, 4f);
            profile.HapticScale = Mathf.Clamp(profile.HapticScale, 0f, 2f);
            return profile;
        }

        private static void EnsureLoaded()
        {
            if (loaded)
                return;
            loaded = true;
            var asset = Resources.Load<TextAsset>(ResourcePath);
            if (asset == null || string.IsNullOrWhiteSpace(asset.text))
            {
                Debug.LogWarning("Quest summon presentation profile catalog is missing; using built-in effects.");
                collection = new QuestSummonPresentationProfileCollection();
                return;
            }

            try
            {
                collection = JsonUtility.FromJson<QuestSummonPresentationProfileCollection>(asset.text)
                    ?? new QuestSummonPresentationProfileCollection();
                Debug.LogFormat(
                    "Quest summon presentation profiles loaded. Version={0}, Profiles={1}",
                    collection.Version,
                    collection.Profiles == null ? 0 : collection.Profiles.Length);
            }
            catch (Exception exception)
            {
                Debug.LogErrorFormat("Quest summon presentation profiles failed to parse: {0}", exception.Message);
                collection = new QuestSummonPresentationProfileCollection();
            }
        }
    }
}
