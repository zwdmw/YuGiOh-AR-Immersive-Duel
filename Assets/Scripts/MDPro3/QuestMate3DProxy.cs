using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace MDPro3
{
    [DefaultExecutionOrder(32000)]
    public sealed class QuestMate3DProxy : MonoBehaviour
    {
        private struct LockedTransformPose
        {
            public Transform Transform;
            public Vector3 LocalPosition;
            public Quaternion LocalRotation;
        }

        private Mate mate;
        private Transform animationRoot;
        private LockedTransformPose[] lockedVisualRoots;
        private Vector3 lockedLocalPosition;
        private Quaternion lockedLocalRotation;
        private Vector3 lockedLocalScale;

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
            foreach (var animator in GetComponentsInChildren<Animator>(true))
            {
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }
            CacheVisualRootPoses();
            LockPose();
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

            if (mate.type == Mate.MateType.MasterDuel)
            {
                PlayMasterDuelAction(action);
                return;
            }

            PlayCrossDuelAction(action);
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
            foreach (var director in GetComponentsInChildren<PlayableDirector>(true))
            {
                director.Stop();
                director.enabled = false;
            }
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
                    || typeName.IndexOf(new string(new[] { (char)70, (char)111, (char)108, (char)108, (char)111, (char)119, (char)67, (char)97, (char)109, (char)101, (char)114, (char)97 }), System.StringComparison.OrdinalIgnoreCase) >= 0)
                    behaviour.enabled = false;
            }
        }

        private void CacheVisualRootPoses()
        {
            var roots = new System.Collections.Generic.List<Transform>();
            if (mate != null)
                roots.Add(mate.transform);
            foreach (var animator in GetComponentsInChildren<Animator>(true))
            {
                if (animator == null || roots.Contains(animator.transform))
                    continue;
                roots.Add(animator.transform);
            }

            lockedVisualRoots = new LockedTransformPose[roots.Count];
            for (var i = 0; i < roots.Count; i++)
            {
                lockedVisualRoots[i] = new LockedTransformPose
                {
                    Transform = roots[i],
                    LocalPosition = roots[i].localPosition,
                    LocalRotation = roots[i].localRotation
                };
            }
        }

        private void RestoreVisualRootPoses()
        {
            if (lockedVisualRoots == null)
                return;
            foreach (var pose in lockedVisualRoots)
            {
                if (pose.Transform == null)
                    continue;
                pose.Transform.localPosition = pose.LocalPosition;
                pose.Transform.localRotation = pose.LocalRotation;
            }
        }

        private void LateUpdate()
        {
            DisableNonWorldPresentationComponents();
            transform.localPosition = lockedLocalPosition;
            transform.localRotation = lockedLocalRotation;
            transform.localScale = lockedLocalScale;
            RestoreVisualRootPoses();
        }
    }
}
