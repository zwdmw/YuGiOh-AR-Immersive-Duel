using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace MDPro3.EditorTools
{
    public static class QuestFieldCompatibilityAudit
    {
        private const string SourceRoot = "D:/game/MDPro3/MDPro3_Data/StandaloneWindows64/MasterDuel/Mat";
        private const string OutputPath = "D:/game/MDPro3-Quest/QuestFieldCompatibilityAudit.csv";
        private const string DetailOutputPath = "D:/game/MDPro3-Quest/QuestFieldRendererAudit.csv";
        private const string ComponentOutputPath = "D:/game/MDPro3-Quest/QuestFieldComponentAudit.csv";
        private const string MaterialOutputPath = "D:/game/MDPro3-Quest/QuestFieldMaterialAudit.csv";

        [MenuItem("MDPro3/Quest/Audit Duel Fields")]
        public static void Run()
        {
            var rows = new StringBuilder("field,side,renderers,staticCandidates,destroyAlternates,effectMeshes,skinned,materials,boundsX,boundsY,boundsZ,paths\n");
            var details = new StringBuilder("field,side,path,enabled,staticCandidate,material,shader,renderQueue,alpha,boundsX,boundsY,boundsZ,textures\n");
            var components = new StringBuilder("field,side,type,count\n");
            var materials = new StringBuilder("field,side,material,shader,properties\n");
            foreach (var file in Directory.GetFiles(SourceRoot, "Mat_*"))
                AuditBundle(file, rows, details, components, materials);
            Directory.CreateDirectory(Path.GetDirectoryName(OutputPath));
            File.WriteAllText(OutputPath, rows.ToString(), Encoding.UTF8);
            File.WriteAllText(DetailOutputPath, details.ToString(), Encoding.UTF8);
            File.WriteAllText(ComponentOutputPath, components.ToString(), Encoding.UTF8);
            File.WriteAllText(MaterialOutputPath, materials.ToString(), Encoding.UTF8);
            Debug.Log("Quest field compatibility audit written: " + OutputPath + ", " + DetailOutputPath + ", " + ComponentOutputPath + " and " + MaterialOutputPath);
        }

        private static void AuditBundle(string path, StringBuilder rows, StringBuilder details, StringBuilder components, StringBuilder materials)
        {
            var bundle = AssetBundle.LoadFromFile(path);
            if (bundle == null)
                return;

            var renderers = new List<Renderer>();
            var roots = bundle.LoadAllAssets<GameObject>();
            foreach (var root in roots)
                renderers.AddRange(root.GetComponentsInChildren<Renderer>(true));

            var staticRenderers = renderers.OfType<MeshRenderer>().ToArray();
            var candidates = staticRenderers.Where(renderer => IsStaticCandidate(GetPath(renderer.transform))).ToArray();
            var bounds = CalculateBounds(candidates);
            var names = string.Join("|", staticRenderers.Select(renderer => GetPath(renderer.transform))
                .Where(IsDiagnosticPath).Distinct().Take(60));
            var fileName = Path.GetFileName(path);
            var side = fileName.EndsWith("_near", StringComparison.OrdinalIgnoreCase) ? "near" : "far";
            var field = fileName.Substring(0, fileName.Length - side.Length - 1);

            foreach (var material in staticRenderers.SelectMany(renderer => renderer.sharedMaterials)
                .Where(material => material != null)
                .Distinct())
            {
                materials.Append(Escape(field)).Append(',').Append(side).Append(',')
                    .Append(Escape(material.name)).Append(',')
                    .Append(Escape(material.shader == null ? string.Empty : material.shader.name)).Append(',')
                    .Append(Escape(DescribeMaterialProperties(material))).AppendLine();
            }

            foreach (var group in roots.SelectMany(root => root.GetComponentsInChildren<Component>(true))
                .Where(component => component != null)
                .GroupBy(component => component.GetType().FullName)
                .OrderBy(group => group.Key))
            {
                components.Append(Escape(field)).Append(',').Append(side).Append(',')
                    .Append(Escape(group.Key)).Append(',').Append(group.Count()).AppendLine();
            }

            foreach (var renderer in staticRenderers)
            {
                var rendererPath = GetPath(renderer.transform);
                var material = renderer.sharedMaterials.FirstOrDefault(candidate => candidate != null);
                var color = material != null && material.HasProperty("_Color") ? material.color : Color.white;
                details.Append(Escape(field)).Append(',').Append(side).Append(',')
                    .Append(Escape(rendererPath)).Append(',').Append(renderer.enabled).Append(',')
                    .Append(IsStaticCandidate(rendererPath)).Append(',')
                    .Append(Escape(material == null ? string.Empty : material.name)).Append(',')
                    .Append(Escape(material == null || material.shader == null ? string.Empty : material.shader.name)).Append(',')
                    .Append(material == null ? -1 : material.renderQueue).Append(',')
                    .Append(color.a.ToString("F3")).Append(',')
                    .Append(renderer.bounds.size.x.ToString("F2")).Append(',')
                    .Append(renderer.bounds.size.y.ToString("F2")).Append(',')
                    .Append(renderer.bounds.size.z.ToString("F2")).Append(',')
                    .Append(Escape(DescribeTextures(material))).AppendLine();
            }

            rows.Append(Escape(field)).Append(',').Append(side).Append(',')
                .Append(renderers.Count).Append(',').Append(candidates.Length).Append(',')
                .Append(staticRenderers.Count(renderer => IsDestroyPath(GetPath(renderer.transform)))).Append(',')
                .Append(staticRenderers.Count(renderer => IsEffectPath(GetPath(renderer.transform)))).Append(',')
                .Append(renderers.OfType<SkinnedMeshRenderer>().Count()).Append(',')
                .Append(candidates.SelectMany(renderer => renderer.sharedMaterials).Where(material => material != null)
                    .Select(material => material.name).Distinct().Count()).Append(',')
                .Append(bounds.size.x.ToString("F2")).Append(',')
                .Append(bounds.size.y.ToString("F2")).Append(',')
                .Append(bounds.size.z.ToString("F2")).Append(',')
                .Append(Escape(names)).AppendLine();
            bundle.Unload(true);
        }

        private static Bounds CalculateBounds(IEnumerable<MeshRenderer> renderers)
        {
            var initialized = false;
            var bounds = new Bounds(Vector3.zero, Vector3.zero);
            foreach (var renderer in renderers)
            {
                if (!initialized) { bounds = renderer.bounds; initialized = true; }
                else bounds.Encapsulate(renderer.bounds);
            }
            return bounds;
        }

        private static bool IsStaticCandidate(string path)
        {
            return !IsDestroyPath(path) && !IsEffectPath(path)
                && !path.Contains("card") && !path.Contains("hand") && !path.Contains("grave")
                && !path.Contains("banish") && !path.Contains("exclude");
        }

        private static bool IsDestroyPath(string path)
        {
            return path.Contains("destroy");
        }

        private static bool IsEffectPath(string path)
        {
            return path.Contains("/eff") || path.StartsWith("eff") || path.Contains("effect")
                || path.Contains("godray") || path.Contains("glow") || path.Contains("mask")
                || path.Contains("fog") || path.Contains("soul") || path.Contains("lightdummy")
                || path.Contains("sky") || path.Contains("background") || path.Contains("shadow");
        }

        private static bool IsDiagnosticPath(string path)
        {
            return IsDestroyPath(path) || IsEffectPath(path) || path.Contains("out")
                || path.Contains("shell") || path.Contains("dome") || path.Contains("wall");
        }

        private static string GetPath(Transform transform)
        {
            var path = transform.name.ToLowerInvariant();
            for (var parent = transform.parent; parent != null; parent = parent.parent)
                path = parent.name.ToLowerInvariant() + "/" + path;
            return path;
        }

        private static string Escape(string value)
        {
            return "\"" + (value ?? string.Empty).Replace("\"", "\"\"") + "\"";
        }

        private static string DescribeTextures(Material material)
        {
            if (material == null)
                return string.Empty;

            try
            {
                return string.Join(";", material.GetTexturePropertyNames().Select(property =>
                {
                    var texture = material.GetTexture(property);
                    return property + "=" + (texture == null
                        ? "<null>"
                        : texture.name + "[" + texture.width + "x" + texture.height + "]");
                }));
            }
            catch (Exception exception)
            {
                return "<error:" + exception.GetType().Name + ">";
            }
        }

        private static string DescribeMaterialProperties(Material material)
        {
            if (material == null || material.shader == null)
                return string.Empty;

            var values = new List<string>();
            var count = ShaderUtil.GetPropertyCount(material.shader);
            for (var index = 0; index < count; index++)
            {
                var name = ShaderUtil.GetPropertyName(material.shader, index);
                var type = ShaderUtil.GetPropertyType(material.shader, index);
                try
                {
                    switch (type)
                    {
                        case ShaderUtil.ShaderPropertyType.Color:
                            values.Add(name + "=" + material.GetColor(name));
                            break;
                        case ShaderUtil.ShaderPropertyType.Vector:
                            values.Add(name + "=" + material.GetVector(name));
                            break;
                        case ShaderUtil.ShaderPropertyType.Float:
                        case ShaderUtil.ShaderPropertyType.Range:
                            values.Add(name + "=" + material.GetFloat(name).ToString("F3"));
                            break;
                    }
                }
                catch (Exception exception)
                {
                    values.Add(name + "=<error:" + exception.GetType().Name + ">");
                }
            }
            return string.Join(";", values);
        }
    }
}
