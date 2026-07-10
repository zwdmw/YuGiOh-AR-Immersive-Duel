using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace MDPro3
{
    public static class AddressablesSafe
    {
        private const string AliasRoot = "AddressableAliases/";
        private static readonly HashSet<string> ReportedMissingAssets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static void InstantiateAsync(string key, Transform parent, Action<GameObject> completed, Action failed = null)
        {
            AddressablesResourceAliases.Register();
            key = AddressablesResourceAliases.ResolveCanonicalKey(key);
            var locationsHandle = Addressables.LoadResourceLocationsAsync(key, typeof(GameObject));
            locationsHandle.Completed += locationsResult =>
            {
                var location = locationsResult.Status == AsyncOperationStatus.Succeeded
                    && locationsResult.Result != null
                    && locationsResult.Result.Count > 0
                    ? locationsResult.Result[0]
                    : null;
                if (locationsResult.IsValid())
                    Addressables.Release(locationsResult);

                if (location == null)
                {
                    CompleteResourceInstantiation(key, parent, completed, failed, "no addressable location");
                    return;
                }

                var handle = Addressables.InstantiateAsync(location, parent, false);
                handle.Completed += result =>
                {
                    if (result.Status == AsyncOperationStatus.Succeeded && result.Result != null)
                    {
                        completed?.Invoke(result.Result);
                        return;
                    }

                    var message = result.OperationException != null ? result.OperationException.Message : "null result";
                    if (result.IsValid())
                        Addressables.Release(result);
                    CompleteResourceInstantiation(key, parent, completed, failed, message);
                };
            };
        }

        private static void CompleteResourceInstantiation(
            string key,
            Transform parent,
            Action<GameObject> completed,
            Action failed,
            string message)
        {
            var fallback = InstantiateFromResources(key, parent);
            if (fallback != null)
            {
                completed?.Invoke(fallback);
                return;
            }

            if (ReportedMissingAssets.Add("GameObject|" + key))
                Debug.LogWarning("AddressablesSafe: failed to instantiate " + key + ": " + message);
            failed?.Invoke();
        }

        public static void LoadAssetAsync<T>(string key, Action<T> completed, Action failed = null) where T : UnityEngine.Object
        {
            LoadAssetAsync(new[] { key }, completed, failed);
        }

        public static void LoadAssetAsync<T>(IEnumerable<string> keys, Action<T> completed, Action failed = null, bool logFailure = true)
            where T : UnityEngine.Object
        {
            AddressablesResourceAliases.Register();
            var candidates = BuildCandidateList(keys);
            TryLoadCandidate(candidates, 0, completed, failed, logFailure);
        }

        private static void TryLoadCandidate<T>(
            IReadOnlyList<string> candidates,
            int index,
            Action<T> completed,
            Action failed,
            bool logFailure) where T : UnityEngine.Object
        {
            if (index >= candidates.Count)
            {
                var keySummary = candidates.Count == 0 ? "<empty>" : string.Join(" -> ", candidates);
                if (logFailure && ReportedMissingAssets.Add(typeof(T).Name + "|" + keySummary))
                    Debug.LogWarning("AddressablesSafe: no valid " + typeof(T).Name + " location for " + keySummary);
                failed?.Invoke();
                return;
            }

            var key = candidates[index];
            var resource = LoadFromResources<T>(key);
            if (resource != null)
            {
                completed?.Invoke(resource);
                return;
            }

            var locationsHandle = Addressables.LoadResourceLocationsAsync(key, typeof(T));
            locationsHandle.Completed += locationsResult =>
            {
                var location = locationsResult.Status == AsyncOperationStatus.Succeeded
                    && locationsResult.Result != null
                    && locationsResult.Result.Count > 0
                    ? locationsResult.Result[0]
                    : null;
                if (locationsResult.IsValid())
                    Addressables.Release(locationsResult);

                if (location == null)
                {
                    TryLoadCandidate(candidates, index + 1, completed, failed, logFailure);
                    return;
                }

                var assetHandle = Addressables.LoadAssetAsync<T>(location);
                assetHandle.Completed += assetResult =>
                {
                    if (assetResult.Status == AsyncOperationStatus.Succeeded && assetResult.Result != null)
                    {
                        completed?.Invoke(assetResult.Result);
                        return;
                    }

                    if (assetResult.IsValid())
                        Addressables.Release(assetResult);
                    TryLoadCandidate(candidates, index + 1, completed, failed, logFailure);
                };
            };
        }

        private static List<string> BuildCandidateList(IEnumerable<string> keys)
        {
            var candidates = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (keys == null)
                return candidates;

            foreach (var rawKey in keys)
            {
                if (string.IsNullOrWhiteSpace(rawKey))
                    continue;
                var key = AddressablesResourceAliases.ResolveCanonicalKey(rawKey.Trim());
                if (!string.IsNullOrEmpty(key) && seen.Add(key))
                    candidates.Add(key);
            }
            return candidates;
        }

        private static GameObject InstantiateFromResources(string key, Transform parent)
        {
            var prefab = LoadFromResources<GameObject>(key);
            if (prefab == null)
                return null;

            var instance = UnityEngine.Object.Instantiate(prefab, parent, false);
            instance.name = prefab.name;
            return instance;
        }

        private static T LoadFromResources<T>(string key) where T : UnityEngine.Object
        {
            var asset = Resources.Load<T>(AliasRoot + key);
            if (asset == null)
                asset = Resources.Load<T>(key);
            if (asset == null)
                asset = QuestEmbeddedResourceRegistry.Load<T>(key);
            return asset;
        }
    }
}
