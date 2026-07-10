using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using YgomGame.Bg;

namespace MDPro3
{
    internal sealed class QuestDuelFieldPresentationAdapter : MonoBehaviour
    {
        private readonly List<Animator>[] sideAnimators =
        {
            new List<Animator>(),
            new List<Animator>()
        };
        private QuestDuelFieldProfileData profile;
        private int exactTriggerCount;

        public void Configure(GameObject nearField, GameObject farField, QuestDuelFieldProfileData fieldProfile)
        {
            profile = fieldProfile;
            CollectAnimators(nearField, sideAnimators[0]);
            CollectAnimators(farField, sideAnimators[1]);
            TriggerSide(0, "StartToPhase1", "StartToPhase1Extra");
            TriggerSide(1, "StartToPhase1", "StartToPhase1Extra");
            Debug.LogFormat(
                "Quest MDPro field animation adapter configured. Profile={0}, Near={1}, Far={2}, NearAnimators={3}, FarAnimators={4}",
                profile == null ? "default" : profile.Key,
                sideAnimators[0].Count,
                sideAnimators[1].Count,
                BuildAnimatorSummary(nearField, sideAnimators[0]),
                BuildAnimatorSummary(farField, sideAnimators[1]));
        }

        private void OnEnable()
        {
            QuestDuelFieldTriggerBridge.Triggered += HandleExactFieldTrigger;
        }

        private void OnDisable()
        {
            QuestDuelFieldTriggerBridge.Triggered -= HandleExactFieldTrigger;
        }

        private void HandleExactFieldTrigger(BgEffectManagerInner source, BgEffectSettingInner.TriggerLabelDefine label, string seLabel)
        {
            var core = Program.instance == null ? null : Program.instance.ocgcore;
            if (core == null || source == null)
                return;
            var side = ReferenceEquals(source, core.field0Manager) ? 0
                : ReferenceEquals(source, core.field1Manager) ? 1 : -1;
            if (side < 0)
                return;
            TriggerSide(side, label.ToString());
            exactTriggerCount += 1;
            if (QuestRuntimeDebugSettings.EventLog || QuestRuntimeDebugSettings.VerboseDiagnostics)
                Debug.LogFormat(
                    "Quest MDPro exact field trigger. Side={0}, Label={1}, Source={2}, Count={3}",
                    side,
                    label,
                    source.name,
                    exactTriggerCount);
        }

        private void TriggerAll(params string[] triggerNames)
        {
            TriggerSide(0, triggerNames);
            TriggerSide(1, triggerNames);
        }
        private void TriggerSide(int side, params string[] triggerNames)
        {
            if (side < 0 || side >= sideAnimators.Length || triggerNames == null)
                return;
            foreach (var animator in sideAnimators[side])
            {
                if (animator == null || !animator.isActiveAndEnabled)
                    continue;
                foreach (var triggerName in triggerNames)
                {
                    var resolvedTrigger = profile == null ? triggerName : profile.ResolveTriggerName(triggerName);
                    if (string.IsNullOrEmpty(resolvedTrigger) || !HasTrigger(animator, resolvedTrigger))
                        continue;
                    animator.ResetTrigger(resolvedTrigger);
                    animator.SetTrigger(resolvedTrigger);
                }
            }
        }
        private void CollectAnimators(GameObject root, List<Animator> output)
        {
            output.Clear();
            if (root == null)
                return;
            var speed = profile == null ? 1f : Mathf.Clamp(profile.EnvironmentAnimationSpeed, 0.1f, 3f);
            foreach (var animator in root.GetComponentsInChildren<Animator>(true))
            {
                if (animator == null || animator.runtimeAnimatorController == null)
                    continue;
                if (profile != null && profile.ShouldDisableAnimationPath(GetRelativePath(animator.transform, root.transform)))
                    continue;
                animator.enabled = true;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.speed = speed;
                output.Add(animator);
            }
        }
        private static bool HasTrigger(Animator animator, string triggerName)
        {
            if (animator == null || string.IsNullOrEmpty(triggerName))
                return false;
            foreach (var parameter in animator.parameters)
                if (parameter.type == AnimatorControllerParameterType.Trigger
                    && string.Equals(parameter.name, triggerName, StringComparison.Ordinal))
                    return true;
            return false;
        }
        private static string BuildAnimatorSummary(GameObject root, List<Animator> animators)
        {
            if (root == null || animators == null || animators.Count == 0)
                return "<none>";
            var summary = new StringBuilder();
            foreach (var animator in animators)
            {
                if (animator == null)
                    continue;
                if (summary.Length > 0)
                    summary.Append(" | ");
                summary.Append(GetRelativePath(animator.transform, root.transform));
                summary.Append('[');
                var first = true;
                foreach (var parameter in animator.parameters)
                {
                    if (parameter.type != AnimatorControllerParameterType.Trigger)
                        continue;
                    if (!first)
                        summary.Append(',');
                    summary.Append(parameter.name);
                    first = false;
                }
                summary.Append(']');
                if (summary.Length > 1200)
                {
                    summary.Append("...");
                    break;
                }
            }
            return summary.ToString();
        }
        private static string GetRelativePath(Transform target, Transform root)
        {
            if (target == null || root == null)
                return string.Empty;
            var names = new Stack<string>();
            for (var current = target; current != null && current != root; current = current.parent)
                names.Push(current.name);
            return string.Join("/", names).ToLowerInvariant();
        }
    }
}
