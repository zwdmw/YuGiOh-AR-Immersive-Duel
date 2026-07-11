using UnityEngine;

namespace MDPro3
{
    public sealed class QuestMate3DProxy : MonoBehaviour
    {
        private Mate mate;
        private Vector3 lockedLocalPosition;
        private Quaternion lockedLocalRotation;

        public int Code => mate == null ? 0 : mate.code;

        public void Initialize(Mate source)
        {
            mate = source;
            gameObject.name = nameof(QuestMate3DProxy) + ((char)95) + Code;
            if (mate != null)
            {
                mate.parent = transform.parent;
                mate.enabled = false;
            }

            foreach (var camera in GetComponentsInChildren<Camera>(true)) camera.enabled = false;
            foreach (var listener in GetComponentsInChildren<AudioListener>(true)) listener.enabled = false;
            foreach (var canvas in GetComponentsInChildren<Canvas>(true)) canvas.enabled = false;
            foreach (var collider in GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            foreach (var animator in GetComponentsInChildren<Animator>(true))
            {
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }
            LockPose();
        }

        public void LockPose()
        {
            lockedLocalPosition = transform.localPosition;
            lockedLocalRotation = transform.localRotation;
            if (mate != null)
                mate.parent = transform.parent;
        }

        public int PrepareForDisplay()
        {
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
            mate.parent = transform.parent;
            mate.Play(action);
            LockPose();
        }

        private void LateUpdate()
        {
            if (mate != null && mate.parent != transform.parent)
                mate.parent = transform.parent;
            if (transform.localPosition != lockedLocalPosition)
                transform.localPosition = lockedLocalPosition;
            if (transform.localRotation != lockedLocalRotation)
                transform.localRotation = lockedLocalRotation;
        }
    }
}
