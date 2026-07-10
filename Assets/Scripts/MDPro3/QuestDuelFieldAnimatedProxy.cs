using UnityEngine;

namespace MDPro3
{
    internal sealed class QuestDuelFieldAnimatedProxy : MonoBehaviour
    {
        private Transform source;
        private Transform sourceRoot;
        private Renderer sourceRenderer;
        private Renderer targetRenderer;
        private Vector3 lastLocalPosition;
        private Quaternion lastLocalRotation;
        private Vector3 lastLocalScale;
        private bool lastRendererEnabled;
        private bool initialized;

        public void Configure(
            Transform animatedSource,
            Transform stableSourceRoot,
            Renderer animatedSourceRenderer,
            Renderer animatedTargetRenderer)
        {
            source = animatedSource;
            sourceRoot = stableSourceRoot;
            sourceRenderer = animatedSourceRenderer;
            targetRenderer = animatedTargetRenderer;
            SyncTransform();
        }

        private void LateUpdate()
        {
            SyncTransform();
        }

        private void SyncTransform()
        {
            if (source == null || sourceRoot == null)
                return;

            var localPosition = sourceRoot.InverseTransformPoint(source.position);
            var localRotation = Quaternion.Inverse(sourceRoot.rotation) * source.rotation;
            var localScale = DivideVector3(source.lossyScale, sourceRoot.lossyScale);
            if (!initialized || (localPosition - lastLocalPosition).sqrMagnitude > 0.0000001f)
                transform.localPosition = localPosition;
            if (!initialized || Quaternion.Angle(localRotation, lastLocalRotation) > 0.001f)
                transform.localRotation = localRotation;
            if (!initialized || (localScale - lastLocalScale).sqrMagnitude > 0.0000001f)
                transform.localScale = localScale;
            if (sourceRenderer != null && targetRenderer != null)
            {
                var rendererEnabled = sourceRenderer.enabled && sourceRenderer.gameObject.activeInHierarchy;
                if (!initialized || rendererEnabled != lastRendererEnabled)
                    targetRenderer.enabled = rendererEnabled;
                lastRendererEnabled = rendererEnabled;
            }
            lastLocalPosition = localPosition;
            lastLocalRotation = localRotation;
            lastLocalScale = localScale;
            initialized = true;
        }

        private static Vector3 DivideVector3(Vector3 value, Vector3 divisor)
        {
            return new Vector3(
                Mathf.Abs(divisor.x) < 0.0001f ? value.x : value.x / divisor.x,
                Mathf.Abs(divisor.y) < 0.0001f ? value.y : value.y / divisor.y,
                Mathf.Abs(divisor.z) < 0.0001f ? value.z : value.z / divisor.z);
        }
    }
}
