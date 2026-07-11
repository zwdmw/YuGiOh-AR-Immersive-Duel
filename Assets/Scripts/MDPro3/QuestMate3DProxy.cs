using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Playables;

namespace MDPro3
{
    public sealed class QuestMate3DProxy : MonoBehaviour
    {
        private readonly List<Animator> animators = new List<Animator>();
        private Vector3 lockedLocalPosition;
        private Quaternion lockedLocalRotation;
        private int code;

        public int Code => code;

        public void Initialize(Mate source)
        {
            code = source == null ? 0 : source.code;
            gameObject.name = nameof(QuestMate3DProxy) + ((char)95) + code;
            foreach (var camera in GetComponentsInChildren<Camera>(true)) Destroy(camera);
            foreach (var listener in GetComponentsInChildren<AudioListener>(true)) Destroy(listener);
            foreach (var canvas in GetComponentsInChildren<Canvas>(true)) Destroy(canvas);
            foreach (var collider in GetComponentsInChildren<Collider>(true)) Destroy(collider);
            foreach (var audioSource in GetComponentsInChildren<AudioSource>(true)) Destroy(audioSource);
            foreach (var director in GetComponentsInChildren<PlayableDirector>(true)) { director.Stop(); Destroy(director); }
            foreach (var behaviour in GetComponentsInChildren<MonoBehaviour>(true))
                if (behaviour != null && behaviour != this) Destroy(behaviour);

            animators.Clear();
            animators.AddRange(GetComponentsInChildren<Animator>(true));
            foreach (var animator in animators)
            {
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.updateMode = AnimatorUpdateMode.UnscaledTime;
            }
            foreach (var renderer in GetComponentsInChildren<Renderer>(true)) renderer.forceRenderingOff = false;
            LockPose();
        }

        public void LockPose() { lockedLocalPosition = transform.localPosition; lockedLocalRotation = transform.localRotation; }

        public int PrepareForDisplay()
        {
            var visibleRenderers = 0;
            foreach (var renderer in GetComponentsInChildren<Renderer>(true))
            {
                renderer.enabled = true;
                renderer.forceRenderingOff = false;
                if (renderer.gameObject.activeInHierarchy || renderer.gameObject.activeSelf)
                    visibleRenderers += 1;
            }
            return visibleRenderers;
        }

        public void Play(Mate.MateAction action)
        {
            switch (action)
            {
                case Mate.MateAction.Initial:
                case Mate.MateAction.Entry: SetTrigger(nameof(Mate.MateAction.Entry)); break;
                case Mate.MateAction.Tap: SetFirstAvailableTrigger(nameof(Mate.MateAction.Tap), nameof(Mate.MateAction.Tap) + 1, nameof(Mate.MateAction.Tap) + 2); break;
                case Mate.MateAction.BattlePhase: SetTrigger(nameof(Mate.MateAction.BattlePhase)); break;
                case Mate.MateAction.Attack: SetTrigger(nameof(Mate.MateAction.Attack)); break;
                case Mate.MateAction.GetDamage: SetFirstAvailableTrigger(nameof(Mate.MateAction.GetDamage), nameof(Mate.MateAction.GetDamage).Substring(3)); break;
                case Mate.MateAction.Victory: SetTrigger(nameof(Mate.MateAction.Victory)); break;
                case Mate.MateAction.Defeat: SetTrigger(nameof(Mate.MateAction.Defeat)); break;
                case Mate.MateAction.Random: SetFirstAvailableTrigger(nameof(Mate.MateAction.Random) + (Random.value < 0.5f ? 1 : 2), nameof(Mate.MateAction.Tap), nameof(Mate.MateAction.Tap) + 1); break;
            }
        }

        private void LateUpdate() { transform.localPosition = lockedLocalPosition; transform.localRotation = lockedLocalRotation; }

        private void SetFirstAvailableTrigger(params string[] names)
        {
            foreach (var name in names) if (SetTrigger(name)) return;
        }

        private bool SetTrigger(string triggerName)
        {
            var played = false;
            foreach (var animator in animators)
            {
                if (animator == null || !HasTrigger(animator, triggerName)) continue;
                animator.ResetTrigger(triggerName);
                animator.SetTrigger(triggerName);
                played = true;
            }
            return played;
        }

        private static bool HasTrigger(Animator animator, string triggerName)
        {
            foreach (var parameter in animator.parameters)
                if (parameter.type == AnimatorControllerParameterType.Trigger && parameter.name == triggerName) return true;
            return false;
        }
    }
}
