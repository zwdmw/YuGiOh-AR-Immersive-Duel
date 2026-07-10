using System;
using System.Collections;
using System.Collections.Generic;
using MDPro3.YGOSharp.OCGWrapper.Enums;
using UnityEngine;

namespace MDPro3
{
    internal sealed class QuestDuelFieldPresentationAdapter : MonoBehaviour
    {
        private readonly List<Animator>[] sideAnimators =
        {
            new List<Animator>(),
            new List<Animator>()
        };
        private readonly int[] lifePhases = { 1, 1 };
        private QuestDuelFieldProfileData profile;
        private readonly Coroutine[] damageRecoveryCoroutines = new Coroutine[2];

        public void Configure(GameObject nearField, GameObject farField, QuestDuelFieldProfileData fieldProfile)
        {
            profile = fieldProfile;
            CollectAnimators(nearField, sideAnimators[0]);
            CollectAnimators(farField, sideAnimators[1]);
            lifePhases[0] = 1;
            lifePhases[1] = 1;
            TriggerSide(0, "StartToPhase1", "StartToPhase1Extra");
            TriggerSide(1, "StartToPhase1", "StartToPhase1Extra");
        }

        private void OnEnable()
        {
            DuelPresentationDirector.EventRaised += HandlePresentationEvent;
        }

        private void OnDisable()
        {
            DuelPresentationDirector.EventRaised -= HandlePresentationEvent;
            CancelDamageRecovery(0);
            CancelDamageRecovery(1);
        }

        private void HandlePresentationEvent(DuelPresentationEvent evt)
        {
            if (evt == null)
                return;
            var side = Mathf.Clamp(evt.Controller, 0, 1);
            switch (evt.Kind)
            {
                case DuelPresentationKind.CardSet:
                case DuelPresentationKind.CardSummoned:
                case DuelPresentationKind.CardActivated:
                case DuelPresentationKind.AttackDeclared:
                    TriggerSide(side, "TapPhase" + Mathf.Clamp(lifePhases[side], 1, 4));
                    break;
                case DuelPresentationKind.Damage:
                    PlayDamageReaction(side, evt.RemainingLife, evt.Final);
                    break;
                case DuelPresentationKind.PhaseChanged:
                    if (evt.Phase == DuelPhase.BattleStart)
                        TriggerAll("TapAll");
                    break;
            }
        }

        private void PlayDamageReaction(int side, int remainingLife, bool final)
        {
            TriggerSide(side, "PhaseToDamagePhaseAll");
            TriggerSide(1 - side, "OtherSidePhaseToDamagePhaseAll");
            var lifeLimit = Program.instance?.ocgcore == null ? 8000 : Mathf.Max(1, Program.instance.ocgcore.lpLimit);
            var nextPhase = remainingLife <= 0 ? 5
                : remainingLife < lifeLimit * 0.25f ? 4
                : remainingLife < lifeLimit * 0.5f ? 3
                : remainingLife < lifeLimit * 0.75f ? 2 : 1;

            while (lifePhases[side] < Mathf.Min(nextPhase, 4))
            {
                var fromPhase = lifePhases[side];
                var toPhase = fromPhase + 1;
                TriggerSide(side, string.Format("DamagePhase{0}ToPhase{1}", fromPhase, toPhase));
                TriggerSide(1 - side, string.Format("OtherSideDamagePhase{0}ToPhase{1}", fromPhase, toPhase));
                lifePhases[side] = toPhase;
            }

            if (final || remainingLife <= 0)
            {
                CancelDamageRecovery(0);
                CancelDamageRecovery(1);
                TriggerSide(side, "DamagePhase4ToEnd", "EndLose");
                TriggerSide(1 - side, "EndWin");
                return;
            }

            CancelDamageRecovery(side);
            damageRecoveryCoroutines[side] = StartCoroutine(RestoreAfterDamage(side));
        }

        private IEnumerator RestoreAfterDamage(int side)
        {
            yield return new WaitForSecondsRealtime(0.72f);
            TriggerSide(side, "DamagePhaseToPhaseAll");
            TriggerSide(1 - side, "OtherSideDamagePhaseToPhaseAll");
            damageRecoveryCoroutines[side] = null;
        }

        private void CancelDamageRecovery(int side)
        {
            if (side < 0 || side >= damageRecoveryCoroutines.Length)
                return;
            var coroutine = damageRecoveryCoroutines[side];
            if (coroutine != null)
                StopCoroutine(coroutine);
            damageRecoveryCoroutines[side] = null;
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
                    if (!HasTrigger(animator, triggerName))
                        continue;
                    animator.ResetTrigger(triggerName);
                    animator.SetTrigger(triggerName);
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
