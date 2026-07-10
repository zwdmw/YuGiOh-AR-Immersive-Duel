using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.ResourceManagement.ResourceLocations;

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

            var embeddedRegistry = QuestEmbeddedResourceRegistryBuilder.Ensure(manifest);
            var locator = LoadCatalogLocator();
            var failures = new List<string>();
            var warnings = new List<string>();
            var validated = 0;
            foreach (var entry in manifest.Entries)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.Key))
                    continue;
                var issues = entry.Required ? failures : warnings;
                var expectedType = ResolveExpectedType(entry.Kind);
                ValidateSource(entry, issues);
                if (entry.CatalogRequired)
                {
                    var catalogIssues = new List<string>();
                    ValidateCatalogEntry(locator, entry.Key, expectedType, catalogIssues);
                    if (catalogIssues.Count > 0
                        && entry.EmbeddedFallback
                        && embeddedRegistry != null
                        && embeddedRegistry.Contains(entry.Key, expectedType))
                    {
                        warnings.Add(entry.Key + ": using verified embedded fallback because the prebuilt catalog has no valid location");
                    }
                    else
                    {
                        issues.AddRange(catalogIssues);
                    }
                }
                ValidateFallbacks(locator, entry, expectedType, warnings);
                validated += 1;
            }

            ValidateSummonProfiles(failures);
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
                new FileInfo(CatalogPath).Length);
        }

        private static IResourceLocator LoadCatalogLocator()
        {
            var method = typeof(ContentCatalogData).GetMethod(
                "LoadFromFile",
                BindingFlags.Static | BindingFlags.NonPublic,
                null,
                new[] { typeof(string), typeof(int) },
                null);
            if (method == null)
                throw new MissingMethodException(typeof(ContentCatalogData).FullName, "LoadFromFile");
            var catalog = method.Invoke(null, new object[] { CatalogPath, 1024 }) as ContentCatalogData;
            if (catalog == null)
                throw new InvalidDataException("Quest Addressables catalog could not be parsed: " + CatalogPath);
            var createMethod = typeof(ContentCatalogData).GetMethod(
                "CreateCustomLocator",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (createMethod == null)
                throw new MissingMethodException(typeof(ContentCatalogData).FullName, "CreateCustomLocator");
            var parameters = createMethod.GetParameters();
            var arguments = new object[parameters.Length];
            for (var index = 0; index < parameters.Length; index += 1)
                arguments[index] = parameters[index].HasDefaultValue
                    ? parameters[index].DefaultValue
                    : parameters[index].ParameterType == typeof(int) ? 100 : string.Empty;
            var locator = createMethod.Invoke(catalog, arguments) as IResourceLocator;
            if (locator == null)
                throw new InvalidDataException("Quest Addressables locator could not be created: " + CatalogPath);
            return locator;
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
            return AssetDatabase.LoadAssetAtPath(path.Replace('\\', '/'), type) != null;
        }

        private static Type ResolveExpectedType(string kind)
        {
            if (string.Equals(kind, "Scene", StringComparison.OrdinalIgnoreCase))
                return typeof(UnityEngine.ResourceManagement.ResourceProviders.SceneInstance);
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

        private static void ValidateCatalogEntry(
            IResourceLocator locator,
            string key,
            Type expectedType,
            List<string> issues)
        {
            if (expectedType == null)
            {
                issues.Add(key + ": unknown expected resource type");
                return;
            }
            if (!locator.Locate(key, null, out var untypedLocations) || untypedLocations == null || untypedLocations.Count == 0)
            {
                issues.Add(key + ": exact key is missing from " + CatalogPath);
                return;
            }
            if (!locator.Locate(key, expectedType, out var locations) || locations == null || locations.Count == 0)
            {
                issues.Add(key + ": catalog key exists but not as " + expectedType.Name);
                return;
            }

            foreach (var location in locations)
            {
                if (location == null)
                    continue;
                if (location.ResourceType == null || !expectedType.IsAssignableFrom(location.ResourceType))
                    issues.Add(key + ": catalog resource type is " + (location.ResourceType == null ? "<null>" : location.ResourceType.FullName));
                ValidateBundleDependencies(key, location, issues);
            }
        }

        private static void ValidateBundleDependencies(string key, IResourceLocation location, List<string> issues)
        {
            if (location.Dependencies == null)
                return;
            foreach (var dependency in location.Dependencies)
            {
                if (dependency == null
                    || string.IsNullOrEmpty(dependency.ProviderId)
                    || dependency.ProviderId.IndexOf("AssetBundleProvider", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                if (!TryResolveStreamingAsset(dependency.InternalId, out var resolvedPath))
                    issues.Add(key + ": local dependency bundle is missing: " + dependency.InternalId);
                else if (new FileInfo(resolvedPath).Length <= 0)
                    issues.Add(key + ": local dependency bundle is empty: " + resolvedPath);
            }
        }

        private static bool TryResolveStreamingAsset(string internalId, out string resolvedPath)
        {
            resolvedPath = string.Empty;
            if (string.IsNullOrWhiteSpace(internalId)
                || internalId.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || internalId.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                return true;

            var normalized = internalId.Replace('\\', '/');
            const string runtimeToken = "{UnityEngine.AddressableAssets.Addressables.RuntimePath}/";
            if (normalized.StartsWith(runtimeToken, StringComparison.OrdinalIgnoreCase))
                normalized = "Assets/StreamingAssets/aa/" + normalized.Substring(runtimeToken.Length);
            if (Path.IsPathRooted(normalized) && File.Exists(normalized))
            {
                resolvedPath = normalized;
                return true;
            }
            if (File.Exists(normalized))
            {
                resolvedPath = normalized;
                return true;
            }

            var fileName = Path.GetFileName(normalized);
            if (string.IsNullOrEmpty(fileName))
                return false;
            foreach (var candidate in Directory.GetFiles("Assets/StreamingAssets/aa", fileName, SearchOption.AllDirectories))
            {
                resolvedPath = candidate;
                return true;
            }
            return false;
        }

        private static void ValidateFallbacks(
            IResourceLocator locator,
            QuestCriticalResourceEntry entry,
            Type expectedType,
            List<string> warnings)
        {
            if (entry.FallbackKeys == null)
                return;
            foreach (var fallback in entry.FallbackKeys)
                if (!string.IsNullOrWhiteSpace(fallback)
                    && (!locator.Locate(fallback, expectedType, out var locations) || locations == null || locations.Count == 0))
                    warnings.Add(entry.Key + ": fallback key is missing or has the wrong type: " + fallback);
        }

        private static void ValidateSummonProfiles(List<string> failures)
        {
            QuestSummonPresentationProfileCollection collection;
            try
            {
                collection = QuestSummonPresentationProfileCatalog.LoadForValidation();
            }
            catch (Exception exception)
            {
                failures.Add("Quest summon profiles could not be parsed: " + exception.Message);
                return;
            }
            if (collection == null || collection.Profiles == null)
            {
                failures.Add("Quest summon profiles are missing");
                return;
            }
            if (collection.Version <= 0)
                failures.Add("Quest summon profile version must be positive");

            var kinds = new HashSet<DuelPresentationSummonKind>();
            foreach (var profile in collection.Profiles)
            {
                if (profile == null || !Enum.TryParse(profile.Kind, true, out DuelPresentationSummonKind kind))
                {
                    failures.Add("Quest summon profile has an unknown kind: " + (profile == null ? "<null>" : profile.Kind));
                    continue;
                }
                if (!kinds.Add(kind))
                    failures.Add("Quest summon profile is duplicated: " + kind);
                ValidateColor(kind, "PrimaryColor", profile.PrimaryColor, failures);
                ValidateColor(kind, "SecondaryColor", profile.SecondaryColor, failures);
                ValidateRange(kind, "GeometryScale", profile.GeometryScale, 0.5f, 2.5f, failures);
                ValidateRange(kind, "DurationScale", profile.DurationScale, 0.4f, 2.5f, failures);
                ValidateRange(kind, "PulseSize", profile.PulseSize, 0.1f, 4f, failures);
                ValidateRange(kind, "HapticScale", profile.HapticScale, 0f, 2f, failures);
            }
            foreach (DuelPresentationSummonKind kind in Enum.GetValues(typeof(DuelPresentationSummonKind)))
                if (!kinds.Contains(kind))
                    failures.Add("Quest summon profile is missing: " + kind);
        }

        private static void ValidateColor(
            DuelPresentationSummonKind kind,
            string field,
            string value,
            List<string> failures)
        {
            if (string.IsNullOrWhiteSpace(value) || !ColorUtility.TryParseHtmlString(value, out _))
                failures.Add("Quest summon profile " + kind + " has invalid " + field + ": " + value);
        }

        private static void ValidateRange(
            DuelPresentationSummonKind kind,
            string field,
            float value,
            float minimum,
            float maximum,
            List<string> failures)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < minimum || value > maximum)
                failures.Add("Quest summon profile " + kind + " has out-of-range " + field + ": " + value);
        }
    }
}
