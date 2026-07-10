using UnityEngine;

namespace MDPro3
{
    internal sealed class QuestDuelFieldAnimatedProxy : MonoBehaviour
    {
        private Transform source;
        private Transform sourceRoot;
        private Renderer sourceRenderer;
        private Renderer targetRenderer;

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

            transform.localPosition = sourceRoot.InverseTransformPoint(source.position);
            transform.localRotation = Quaternion.Inverse(sourceRoot.rotation) * source.rotation;
            transform.localScale = DivideVector3(source.lossyScale, sourceRoot.lossyScale);
            if (sourceRenderer != null && targetRenderer != null)
                targetRenderer.enabled = sourceRenderer.enabled && sourceRenderer.gameObject.activeInHierarchy;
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
