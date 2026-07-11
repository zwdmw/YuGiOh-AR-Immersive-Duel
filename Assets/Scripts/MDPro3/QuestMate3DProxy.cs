using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;

namespace MDPro3
{
    [DefaultExecutionOrder(32000)]
    public sealed class QuestMate3DProxy : MonoBehaviour
    {
        private Mate mate;
        private Transform animationRoot;
        private Vector3 lockedLocalPosition;
        private Quaternion lockedLocalRotation;
        private Vector3 lockedLocalScale;
        private bool initialized;
        private float nextIdleActionTime;
        private PlayableGraph actionGraph;
        private Animator actionAnimator;
        private float actionEndTime;
        private readonly System.Collections.Generic.HashSet<Material> convertedMaterials = new System.Collections.Generic.HashSet<Material>();

        public int Code => mate == null ? 0 : mate.code;

        public void Initialize(Mate source, Transform visualRoot)
        {
            mate = source;
            animationRoot = visualRoot;
            gameObject.name = nameof(QuestMate3DProxy) + ((char)95) + Code;
            if (mate != null)
            {
                mate.parent = animationRoot;
                mate.enabled = true;
            }

            DisableNonWorldPresentationComponents();
            ConvertModelMaterialsToWorldSpace();
            foreach (var animator in GetComponentsInChildren<Animator>(true))
            {
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }
            LockPose();
            ScheduleNextIdleAction();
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
            if (mate.type == Mate.MateType.MasterDuel)
                PlayMasterDuelAction(action);
            else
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
            PlayAnimatorAction(animationName);
        }

        private void PlayAnimatorAction(string animationName)
        {
            if (string.IsNullOrEmpty(animationName))
                return;
            AnimationClip fallbackClip = null;
            Animator fallbackAnimator = null;
            foreach (var animator in mate.GetComponentsInChildren<Animator>(true))
            {
                if (animator == null || animator.runtimeAnimatorController == null)
                    continue;
                var triggered = false;
                foreach (var parameter in animator.parameters)
                    if (parameter.name == animationName && parameter.type == AnimatorControllerParameterType.Trigger)
                    {
                        animator.SetTrigger(animationName);
                        triggered = true;
                        break;
                    }
                if (!triggered && animator.HasState(0, Animator.StringToHash(animationName)))
                {
                    animator.CrossFadeInFixedTime(animationName, 0.12f, 0);
                    return;
                }
                var clip = FindAnimationClip(animator.runtimeAnimatorController.animationClips, animationName);
                if (clip != null && (fallbackClip == null || clip.length > fallbackClip.length))
                {
                    fallbackClip = clip;
                    fallbackAnimator = animator;
                }
                if (triggered)
                    return;
            }
            if (fallbackAnimator != null && fallbackClip != null)
                PlayAnimationClip(fallbackAnimator, fallbackClip);
        }

        private static AnimationClip FindAnimationClip(AnimationClip[] clips, string requestedName)
        {
            if (clips == null)
                return null;
            var requested = NormalizeAnimationName(requestedName);
            AnimationClip fallback = null;
            foreach (var clip in clips)
            {
                if (clip == null)
                    continue;
                var candidate = NormalizeAnimationName(clip.name);
                if (candidate == requested)
                    return clip;
                if (candidate.Contains(requested) || requested.Contains(candidate))
                    fallback = clip;
                if (fallback == null && requested.StartsWith(NormalizeAnimationName(Mate.MateAction.Random.ToString())) && candidate.Contains(NormalizeAnimationName(Mate.MateAction.Random.ToString())))
                    fallback = clip;
                if (fallback == null && requested.StartsWith(NormalizeAnimationName(Mate.MateAction.Tap.ToString())) && candidate.Contains(NormalizeAnimationName(Mate.MateAction.Tap.ToString())))
                    fallback = clip;
            }
            return fallback;
        }

        private static string NormalizeAnimationName(string value)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;
            var chars = new System.Text.StringBuilder(value.Length);
            foreach (var character in value)
                if (char.IsLetterOrDigit(character))
                    chars.Append(char.ToLowerInvariant(character));
            return chars.ToString();
        }

        private void PlayAnimationClip(Animator animator, AnimationClip clip)
        {
            StopActionGraph(true);
            actionGraph = PlayableGraph.Create(nameof(QuestMate3DProxy) + Code);
            actionGraph.SetTimeUpdateMode(DirectorUpdateMode.UnscaledGameTime);
            var playable = AnimationClipPlayable.Create(actionGraph, clip);
            var output = AnimationPlayableOutput.Create(actionGraph, nameof(QuestMate3DProxy), animator);
            output.SetSourcePlayable(playable);
            actionAnimator = animator;
            actionEndTime = Time.unscaledTime + Mathf.Max(clip.length, 0.1f);
            actionGraph.Play();
        }

        private void StopActionGraph(bool rebindAnimator)
        {
            if (actionGraph.IsValid())
                actionGraph.Destroy();
            if (rebindAnimator && actionAnimator != null)
            {
                actionAnimator.Rebind();
                actionAnimator.Update(0f);
            }
            actionAnimator = null;
            actionEndTime = 0f;
        }

        private void ScheduleNextIdleAction()
        {
            nextIdleActionTime = Time.unscaledTime + Random.Range(5.5f, 9.5f);
        }

        private void UpdateIdleAction()
        {
            if (mate == null || Time.unscaledTime < nextIdleActionTime)
                return;
            Play(Random.Range(0, 3) == 0 ? Mate.MateAction.Tap : Mate.MateAction.Random);
            ScheduleNextIdleAction();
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
            var shader = Shader.Find(BuildAscii(85, 110, 105, 118, 101, 114, 115, 97, 108, 32, 82, 101, 110, 100, 101, 114, 32, 80, 105, 112, 101, 108, 105, 110, 101, 47, 85, 110, 108, 105, 116));
            if (shader == null)
                return;
            foreach (var renderer in GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null || renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer)
                    continue;
                var sourceMaterials = renderer.sharedMaterials;
                for (var i = 0; i < sourceMaterials.Length; i++)
                {
                    var source = sourceMaterials[i];
                    if (source == null || source.shader == null || source.shader.name.StartsWith(new string(new[] { (char)85, (char)110, (char)105, (char)118, (char)101, (char)114, (char)115, (char)97, (char)108, (char)32, (char)82, (char)101, (char)110, (char)100, (char)101, (char)114, (char)32, (char)80, (char)105, (char)112, (char)101, (char)108, (char)105, (char)110, (char)101 }), System.StringComparison.Ordinal))
                    {
                        continue;
                    }
                    var baseTextureProperty = FindTextureProperty(source, false);
                    var baseTexture = string.IsNullOrEmpty(baseTextureProperty) ? source.mainTexture : source.GetTexture(baseTextureProperty);
                    var baseColor = FindBaseColor(source);
                    var normalTextureProperty = FindTextureProperty(source, true);
                    var normalTexture = string.IsNullOrEmpty(normalTextureProperty) ? null : source.GetTexture(normalTextureProperty);
                    var normalScale = string.IsNullOrEmpty(normalTextureProperty) ? Vector2.one : source.GetTextureScale(normalTextureProperty);
                    var normalOffset = string.IsNullOrEmpty(normalTextureProperty) ? Vector2.zero : source.GetTextureOffset(normalTextureProperty);
                    var baseScale = string.IsNullOrEmpty(baseTextureProperty) ? Vector2.one : source.GetTextureScale(baseTextureProperty);
                    var baseOffset = string.IsNullOrEmpty(baseTextureProperty) ? Vector2.zero : source.GetTextureOffset(baseTextureProperty);
                    var alpha = baseColor.a;
                    var alphaClip = HasAlphaClip(source);
                    var cutoff = ResolveCutoff(source);
                    var transparent = !alphaClip && (alpha < 0.995f || source.renderQueue >= (int)RenderQueue.Transparent || ContainsAscii(source.shader.name.ToLowerInvariant(), 97, 108, 112, 104, 97));
                    source.shader = shader;
                    source.mainTexture = baseTexture;
                    source.color = baseColor;
                    if (source.HasProperty(BuildAscii(95, 66, 97, 115, 101, 77, 97, 112)))
                    {
                        var property = BuildAscii(95, 66, 97, 115, 101, 77, 97, 112);
                        source.SetTexture(property, baseTexture);
                        source.SetTextureScale(property, baseScale);
                        source.SetTextureOffset(property, baseOffset);
                    }
                    if (source.HasProperty(BuildAscii(95, 66, 97, 115, 101, 67, 111, 108, 111, 114)))
                        source.SetColor(BuildAscii(95, 66, 97, 115, 101, 67, 111, 108, 111, 114), baseColor);
                    if (normalTexture != null && source.HasProperty(BuildAscii(95, 66, 117, 109, 112, 77, 97, 112)))
                    {
                        var property = BuildAscii(95, 66, 117, 109, 112, 77, 97, 112);
                        source.SetTexture(property, normalTexture);
                        source.SetTextureScale(property, normalScale);
                        source.SetTextureOffset(property, normalOffset);
                    }
                    SetFloat(source, (float)CullMode.Off, 95, 67, 117, 108, 108);
                    SetFloat(source, transparent ? 1f : 0f, 95, 83, 117, 114, 102, 97, 99, 101);
                    SetFloat(source, transparent ? 0f : 1f, 95, 90, 87, 114, 105, 116, 101);
                    SetFloat(source, alphaClip ? 1f : 0f, 95, 65, 108, 112, 104, 97, 67, 108, 105, 112);
                    SetFloat(source, cutoff, 95, 67, 117, 116, 111, 102, 102);
                    SetFloat(source, transparent ? (float)BlendMode.SrcAlpha : (float)BlendMode.One, 95, 83, 114, 99, 66, 108, 101, 110, 100);
                    SetFloat(source, transparent ? (float)BlendMode.OneMinusSrcAlpha : (float)BlendMode.Zero, 95, 68, 115, 116, 66, 108, 101, 110, 100);
                    source.renderQueue = transparent ? (int)RenderQueue.Transparent : alphaClip ? (int)RenderQueue.AlphaTest : (int)RenderQueue.Geometry;
                    convertedMaterials.Add(source);
                }
            }
        }

        private static string FindTextureProperty(Material source, bool normal)
        {
            string best = null;
            var bestScore = int.MinValue;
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
                if (normal != isNormal)
                    continue;
                var score = Mathf.Clamp(texture.width, 0, 4096) + Mathf.Clamp(texture.height, 0, 4096);
                if (normal)
                    score += 12000;
                else
                {
                    if (ContainsAscii(lower, 109, 97, 105, 110)) score += 30000;
                    if (ContainsAscii(lower, 98, 97, 115, 101)) score += 26000;
                    if (ContainsAscii(lower, 97, 108, 98, 101, 100, 111)) score += 26000;
                    if (ContainsAscii(lower, 100, 105, 102, 102, 117, 115, 101)) score += 24000;
                    if (ContainsAscii(lower, 99, 111, 108, 111, 114)) score += 18000;
                    if (ContainsAscii(lower, 109, 97, 115, 107)) score -= 30000;
                    if (ContainsAscii(lower, 114, 97, 109, 112)) score -= 30000;
                    if (ContainsAscii(lower, 115, 104, 97, 100, 111, 119)) score -= 24000;
                    if (ContainsAscii(lower, 109, 101, 116, 97, 108)) score -= 24000;
                    if (ContainsAscii(lower, 101, 109, 105, 115, 115)) score -= 22000;
                }
                if (score > bestScore)
                {
                    bestScore = score;
                    best = name;
                }
            }
            return best;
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

        private static bool ContainsAscii(string value, params int[] characters)
        {
            var pattern = new char[characters.Length];
            for (var i = 0; i < characters.Length; i++)
                pattern[i] = (char)characters[i];
            return value.Contains(new string(pattern));
        }

        private static bool HasAlphaClip(Material source)
        {
            var shader = source.shader;
            for (var i = 0; i < shader.GetPropertyCount(); i++)
            {
                var lower = shader.GetPropertyName(i).ToLowerInvariant();
                if (ContainsAscii(lower, 99, 117, 116, 111, 102, 102) || ContainsAscii(lower, 99, 108, 105, 112))
                    return true;
            }
            return source.renderQueue >= (int)RenderQueue.AlphaTest && source.renderQueue < (int)RenderQueue.Transparent;
        }

        private static float ResolveCutoff(Material source)
        {
            var shader = source.shader;
            for (var i = 0; i < shader.GetPropertyCount(); i++)
            {
                var type = shader.GetPropertyType(i);
                if (type != ShaderPropertyType.Float && type != ShaderPropertyType.Range)
                    continue;
                var name = shader.GetPropertyName(i);
                var lower = name.ToLowerInvariant();
                if (ContainsAscii(lower, 99, 117, 116, 111, 102, 102) || ContainsAscii(lower, 99, 108, 105, 112))
                    return Mathf.Clamp01(source.GetFloat(name));
            }
            return 0.35f;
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
            if (actionGraph.IsValid() && Time.unscaledTime >= actionEndTime)
                StopActionGraph(true);
            UpdateIdleAction();
        }

        private void OnDestroy()
        {
            StopActionGraph(false);
            convertedMaterials.Clear();
        }
    }
}
