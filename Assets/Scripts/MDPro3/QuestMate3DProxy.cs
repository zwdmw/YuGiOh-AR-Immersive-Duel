using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;

namespace MDPro3
{
    [DefaultExecutionOrder(32000)]
    public sealed class QuestMate3DProxy : MonoBehaviour
    {
        private sealed class MaterialBinding
        {
            public Material Source;
            public Material Target;
            public string BaseTextureProperty;
            public string NormalTextureProperty;
            public string EmissionTextureProperty;
        }

        private Mate mate;
        private Transform animationRoot;
        private Vector3 lockedLocalPosition;
        private Quaternion lockedLocalRotation;
        private Vector3 lockedLocalScale;
        private bool initialized;
        private readonly System.Collections.Generic.List<Material> convertedMaterials = new System.Collections.Generic.List<Material>();
        private readonly System.Collections.Generic.List<MaterialBinding> materialBindings = new System.Collections.Generic.List<MaterialBinding>();

        public int Code => mate == null ? 0 : mate.code;

        public void Initialize(Mate source, Transform visualRoot)
        {
            mate = source;
            animationRoot = visualRoot;
            gameObject.name = nameof(QuestMate3DProxy) + ((char)95) + Code;
            if (mate != null)
            {
                mate.parent = animationRoot;
                mate.enabled = false;
            }

            DisableNonWorldPresentationComponents();
            ConvertModelMaterialsToWorldSpace();
            foreach (var animator in GetComponentsInChildren<Animator>(true))
            {
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }
            LockPose();
            initialized = true;
        }

        public void LockPose()
        {
            lockedLocalPosition = transform.localPosition;
            lockedLocalRotation = transform.localRotation;
            lockedLocalScale = transform.localScale;
        }

        public int PrepareForDisplay()
        {
            DisableNonWorldPresentationComponents();
            var count = 0;
            foreach (var renderer in GetComponentsInChildren<Renderer>(true))
            {
                renderer.enabled = true;
                renderer.forceRenderingOff = false;
                count += 1;
            }
            return count;
        }

        public void Play(Mate.MateAction action)
        {
            if (mate == null)
                return;
            mate.parent = animationRoot;
            mate.Play(action);
        }

        private void PlayMasterDuelAction(Mate.MateAction action)
        {
            var animationName = action switch
            {
                Mate.MateAction.Entry => Mate.MateAction.Entry.ToString(),
                Mate.MateAction.Attack => Mate.MateAction.Attack.ToString(),
                Mate.MateAction.GetDamage => new string(new[] { (char)68, (char)97, (char)109, (char)97, (char)103, (char)101 }),
                Mate.MateAction.Victory => Mate.MateAction.Victory.ToString(),
                Mate.MateAction.Defeat => Mate.MateAction.Defeat.ToString(),
                Mate.MateAction.Random => Mate.MateAction.Random.ToString() + Random.Range(1, 3),
                Mate.MateAction.Tap => Mate.MateAction.Tap.ToString() + (Random.Range(0, 3) == 0 ? string.Empty : Random.Range(1, 3).ToString()),
                _ => string.Empty
            };
            if (!string.IsNullOrEmpty(animationName))
                Tools.PlayAnimation(mate.transform, animationName);
        }

        private void PlayCrossDuelAction(Mate.MateAction action)
        {
            var animator = mate.GetComponent<Animator>();
            if (animator == null)
                animator = mate.GetComponentInChildren<Animator>(true);
            if (animator == null)
                return;

            if (action == Mate.MateAction.Entry || action == Mate.MateAction.Initial)
            {
                SetBoolIfPresent(animator, new string(new[] { (char)73, (char)115, (char)86, (char)105, (char)115, (char)105, (char)98, (char)108, (char)101 }), true);
                SetBoolIfPresent(animator, new string(new[] { (char)73, (char)115, (char)70, (char)97, (char)99, (char)101, (char)85, (char)112 }), true);
                SetBoolIfPresent(animator, new string(new[] { (char)73, (char)115, (char)65, (char)116, (char)116, (char)97, (char)99, (char)107, (char)80, (char)111, (char)115, (char)105, (char)116, (char)105, (char)111, (char)110 }), true);
                SetTriggerIfPresent(animator, new string(new[] { (char)85, (char)112, (char)100, (char)97, (char)116, (char)101 }));
                return;
            }

            var trigger = action switch
            {
                Mate.MateAction.Attack => Mate.MateAction.Attack.ToString(),
                Mate.MateAction.GetDamage => new string(new[] { (char)68, (char)97, (char)109, (char)97, (char)103, (char)101 }),
                Mate.MateAction.Victory => Mate.MateAction.Victory.ToString(),
                Mate.MateAction.Defeat => Mate.MateAction.Defeat.ToString(),
                Mate.MateAction.Random => Mate.MateAction.Random.ToString(),
                Mate.MateAction.Tap => Mate.MateAction.Tap.ToString(),
                _ => string.Empty
            };
            SetTriggerIfPresent(animator, trigger);
        }

        private static void SetBoolIfPresent(Animator animator, string parameterName, bool value)
        {
            foreach (var parameter in animator.parameters)
                if (parameter.name == parameterName && parameter.type == AnimatorControllerParameterType.Bool)
                {
                    animator.SetBool(parameterName, value);
                    return;
                }
        }

        private static void SetTriggerIfPresent(Animator animator, string parameterName)
        {
            if (string.IsNullOrEmpty(parameterName))
                return;
            foreach (var parameter in animator.parameters)
                if (parameter.name == parameterName && parameter.type == AnimatorControllerParameterType.Trigger)
                {
                    animator.SetTrigger(parameterName);
                    return;
                }
        }

        private void DisableNonWorldPresentationComponents()
        {
            foreach (var camera in GetComponentsInChildren<Camera>(true)) camera.enabled = false;
            foreach (var listener in GetComponentsInChildren<AudioListener>(true)) listener.enabled = false;
            foreach (var canvas in GetComponentsInChildren<Canvas>(true)) canvas.enabled = false;
            foreach (var collider in GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            foreach (var volume in GetComponentsInChildren<Volume>(true)) volume.enabled = false;
            foreach (var constraint in GetComponentsInChildren<ParentConstraint>(true)) constraint.constraintActive = false;
            foreach (var constraint in GetComponentsInChildren<PositionConstraint>(true)) constraint.constraintActive = false;
            foreach (var constraint in GetComponentsInChildren<RotationConstraint>(true)) constraint.constraintActive = false;
            foreach (var constraint in GetComponentsInChildren<AimConstraint>(true)) constraint.constraintActive = false;
            foreach (var constraint in GetComponentsInChildren<LookAtConstraint>(true)) constraint.constraintActive = false;
            foreach (var behaviour in GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (behaviour == null || behaviour == this || behaviour == mate)
                    continue;
                var typeName = behaviour.GetType().Name;
                if (typeName.IndexOf(new string(new[] { (char)66, (char)105, (char)108, (char)108, (char)98, (char)111, (char)97, (char)114, (char)100 }), System.StringComparison.OrdinalIgnoreCase) >= 0
                    || typeName.IndexOf(new string(new[] { (char)76, (char)111, (char)111, (char)107, (char)65, (char)116, (char)67, (char)97, (char)109, (char)101, (char)114, (char)97 }), System.StringComparison.OrdinalIgnoreCase) >= 0
                    || typeName.IndexOf(new string(new[] { (char)70, (char)111, (char)108, (char)108, (char)111, (char)119, (char)67, (char)97, (char)109, (char)101, (char)114, (char)97 }), System.StringComparison.OrdinalIgnoreCase) >= 0
                    || typeName.IndexOf(new string(new[] { (char)67, (char)97, (char)109, (char)101, (char)114, (char)97, (char)83, (char)121, (char)110, (char)99 }), System.StringComparison.OrdinalIgnoreCase) >= 0
                    || typeName.IndexOf(new string(new[] { (char)67, (char)105, (char)110, (char)101, (char)109, (char)97, (char)99, (char)104, (char)105, (char)110, (char)101 }), System.StringComparison.OrdinalIgnoreCase) >= 0)
                    behaviour.enabled = false;
            }
        }

        private void ConvertModelMaterialsToWorldSpace()
        {
            var shader = Shader.Find(new string(new[] { (char)85, (char)110, (char)105, (char)118, (char)101, (char)114, (char)115, (char)97, (char)108, (char)32, (char)82, (char)101, (char)110, (char)100, (char)101, (char)114, (char)32, (char)80, (char)105, (char)112, (char)101, (char)108, (char)105, (char)110, (char)101, (char)47, (char)76, (char)105, (char)116 }));
            if (shader == null)
                return;
            foreach (var renderer in GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null || renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer)
                    continue;
                var sourceMaterials = renderer.sharedMaterials;
                var targetMaterials = new Material[sourceMaterials.Length];
                for (var i = 0; i < sourceMaterials.Length; i++)
                {
                    var source = sourceMaterials[i];
                    if (source == null || source.shader == null || source.shader.name.StartsWith(new string(new[] { (char)85, (char)110, (char)105, (char)118, (char)101, (char)114, (char)115, (char)97, (char)108, (char)32, (char)82, (char)101, (char)110, (char)100, (char)101, (char)114, (char)32, (char)80, (char)105, (char)112, (char)101, (char)108, (char)105, (char)110, (char)101 }), System.StringComparison.Ordinal))
                    {
                        targetMaterials[i] = source;
                        continue;
                    }
                    var target = new Material(shader);
                    target.name = source.name + nameof(QuestMate3DProxy);
                    var baseTextureProperty = FindTextureProperty(source, false);
                    var baseTexture = string.IsNullOrEmpty(baseTextureProperty) ? source.mainTexture : source.GetTexture(baseTextureProperty);
                    var baseColor = FindBaseColor(source);
                    target.mainTexture = baseTexture;
                    target.color = baseColor;
                    if (target.HasProperty(new string(new[] { (char)95, (char)66, (char)97, (char)115, (char)101, (char)77, (char)97, (char)112 })))
                    {
                        var property = new string(new[] { (char)95, (char)66, (char)97, (char)115, (char)101, (char)77, (char)97, (char)112 });
                        target.SetTexture(property, baseTexture);
                        if (!string.IsNullOrEmpty(baseTextureProperty))
                        {
                            target.SetTextureScale(property, source.GetTextureScale(baseTextureProperty));
                            target.SetTextureOffset(property, source.GetTextureOffset(baseTextureProperty));
                        }
                    }
                    if (target.HasProperty(new string(new[] { (char)95, (char)66, (char)97, (char)115, (char)101, (char)67, (char)111, (char)108, (char)111, (char)114 })))
                        target.SetColor(new string(new[] { (char)95, (char)66, (char)97, (char)115, (char)101, (char)67, (char)111, (char)108, (char)111, (char)114 }), baseColor);
                    CopySpecialTexture(source, target, true);
                    if (target.HasProperty(new string(new[] { (char)95, (char)67, (char)117, (char)108, (char)108 })))
                        target.SetFloat(new string(new[] { (char)95, (char)67, (char)117, (char)108 }), (float)CullMode.Off);
                    targetMaterials[i] = target;
                    convertedMaterials.Add(target);
                    materialBindings.Add(new MaterialBinding
                    {
                        Source = source,
                        Target = target,
                        BaseTextureProperty = baseTextureProperty,
                        NormalTextureProperty = FindTextureProperty(source, true),
                        EmissionTextureProperty = FindEmissionTextureProperty(source)
                    });
                }
                renderer.sharedMaterials = targetMaterials;
            }
        }

        private static string FindTextureProperty(Material source, bool normal)
        {
            string fallback = null;
            var shader = source.shader;
            for (var i = 0; i < shader.GetPropertyCount(); i++)
            {
                if (shader.GetPropertyType(i) != ShaderPropertyType.Texture)
                    continue;
                var name = shader.GetPropertyName(i);
                var texture = source.GetTexture(name);
                if (texture == null)
                    continue;
                var lower = name.ToLowerInvariant();
                var isNormal = ContainsAscii(lower, 110, 111, 114, 109, 97, 108) || ContainsAscii(lower, 98, 117, 109, 112);
                if (normal == isNormal)
                {
                    if (normal || ContainsAscii(lower, 98, 97, 115, 101) || ContainsAscii(lower, 97, 108, 98, 101, 100, 111) || ContainsAscii(lower, 100, 105, 102, 102, 117, 115, 101) || ContainsAscii(lower, 109, 97, 105, 110) || ContainsAscii(lower, 99, 111, 108, 111, 114))
                        return name;
                    if (fallback == null && !ContainsAscii(lower, 109, 97, 115, 107) && !ContainsAscii(lower, 109, 101, 116, 97, 108) && !ContainsAscii(lower, 114, 111, 117, 103, 104) && !ContainsAscii(lower, 101, 109, 105, 115, 115, 105, 111, 110))
                        fallback = name;
                }
            }
            return fallback;
        }

        private static Color FindBaseColor(Material source)
        {
            var shader = source.shader;
            Color fallback = Color.white;
            var hasFallback = false;
            for (var i = 0; i < shader.GetPropertyCount(); i++)
            {
                if (shader.GetPropertyType(i) != ShaderPropertyType.Color)
                    continue;
                var name = shader.GetPropertyName(i);
                var color = source.GetColor(name);
                var lower = name.ToLowerInvariant();
                if (ContainsAscii(lower, 98, 97, 115, 101) || lower == new string(new[] { (char)95, (char)99, (char)111, (char)108, (char)111, (char)114 }) || ContainsAscii(lower, 116, 105, 110, 116))
                    return color;
                if (!hasFallback)
                {
                    fallback = color;
                    hasFallback = true;
                }
            }
            return hasFallback ? fallback : source.color;
        }

        private static string FindEmissionTextureProperty(Material source)
        {
            var shader = source.shader;
            for (var i = 0; i < shader.GetPropertyCount(); i++)
            {
                if (shader.GetPropertyType(i) != ShaderPropertyType.Texture)
                    continue;
                var name = shader.GetPropertyName(i);
                if (source.GetTexture(name) != null && ContainsAscii(name.ToLowerInvariant(), 101, 109, 105, 115, 115))
                    return name;
            }
            return null;
        }

        private static bool ContainsAscii(string value, params int[] characters)
        {
            var pattern = new char[characters.Length];
            for (var i = 0; i < characters.Length; i++)
                pattern[i] = (char)characters[i];
            return value.Contains(new string(pattern));
        }

        private static void CopySpecialTexture(Material source, Material target, bool normal)
        {
            var sourceProperty = FindTextureProperty(source, normal);
            if (string.IsNullOrEmpty(sourceProperty))
                return;
            var targetProperty = normal
                ? new string(new[] { (char)95, (char)66, (char)117, (char)109, (char)112, (char)77, (char)97, (char)112 })
                : new string(new[] { (char)95, (char)66, (char)97, (char)115, (char)101, (char)77, (char)97, (char)112 });
            if (!target.HasProperty(targetProperty))
                return;
            target.SetTexture(targetProperty, source.GetTexture(sourceProperty));
            target.SetTextureScale(targetProperty, source.GetTextureScale(sourceProperty));
            target.SetTextureOffset(targetProperty, source.GetTextureOffset(sourceProperty));
            if (normal)
                target.EnableKeyword(new string(new[] { (char)95, (char)78, (char)79, (char)82, (char)77, (char)65, (char)76, (char)77, (char)65, (char)80 }));
        }

        private void SyncMaterialBindings()
        {
            foreach (var binding in materialBindings)
            {
                if (binding.Source == null || binding.Target == null)
                    continue;
                var color = FindBaseColor(binding.Source);
                binding.Target.color = color;
                SetColor(binding.Target, 95, 66, 97, 115, 101, 67, 111, 108, 111, 114, color);
                SyncTexture(binding.Source, binding.Target, binding.BaseTextureProperty, 95, 66, 97, 115, 101, 77, 97, 112);
                SyncTexture(binding.Source, binding.Target, binding.NormalTextureProperty, 95, 66, 117, 109, 112, 77, 97, 112);
                SyncTexture(binding.Source, binding.Target, binding.EmissionTextureProperty, 95, 69, 109, 105, 115, 115, 105, 111, 110, 77, 97, 112);
                ConfigureSurface(binding.Source, binding.Target, color.a);
            }
        }

        private static void SyncTexture(Material source, Material target, string sourceProperty, params int[] targetCharacters)
        {
            if (string.IsNullOrEmpty(sourceProperty))
                return;
            var targetProperty = BuildAscii(targetCharacters);
            if (!target.HasProperty(targetProperty))
                return;
            target.SetTexture(targetProperty, source.GetTexture(sourceProperty));
            target.SetTextureScale(targetProperty, source.GetTextureScale(sourceProperty));
            target.SetTextureOffset(targetProperty, source.GetTextureOffset(sourceProperty));
        }

        private static void SetColor(Material target, int c0, int c1, int c2, int c3, int c4, int c5, int c6, int c7, int c8, int c9, Color value)
        {
            var property = BuildAscii(c0, c1, c2, c3, c4, c5, c6, c7, c8, c9);
            if (target.HasProperty(property))
                target.SetColor(property, value);
        }

        private static void ConfigureSurface(Material source, Material target, float alpha)
        {
            var transparent = alpha < 0.995f || source.renderQueue >= (int)RenderQueue.Transparent;
            SetFloat(target, transparent ? 1f : 0f, 95, 83, 117, 114, 102, 97, 99, 101);
            SetFloat(target, transparent ? 0f : 1f, 95, 90, 87, 114, 105, 116, 101);
            SetFloat(target, transparent ? (float)BlendMode.SrcAlpha : (float)BlendMode.One, 95, 83, 114, 99, 66, 108, 101, 110, 100);
            SetFloat(target, transparent ? (float)BlendMode.OneMinusSrcAlpha : (float)BlendMode.Zero, 95, 68, 115, 116, 66, 108, 101, 110, 100);
            target.renderQueue = transparent ? (int)RenderQueue.Transparent : (int)RenderQueue.Geometry;
        }

        private static void SetFloat(Material target, float value, params int[] characters)
        {
            var property = BuildAscii(characters);
            if (target.HasProperty(property))
                target.SetFloat(property, value);
        }

        private static string BuildAscii(params int[] characters)
        {
            var value = new char[characters.Length];
            for (var i = 0; i < characters.Length; i++)
                value[i] = (char)characters[i];
            return new string(value);
        }

        private void LateUpdate()
        {
            if (!initialized)
                return;
            DisableNonWorldPresentationComponents();
            transform.localPosition = lockedLocalPosition;
            transform.localRotation = lockedLocalRotation;
            transform.localScale = lockedLocalScale;
            SyncMaterialBindings();
        }

        private void OnDestroy()
        {
            foreach (var material in convertedMaterials)
                if (material != null)
                    Destroy(material);
            convertedMaterials.Clear();
        }
    }
}
