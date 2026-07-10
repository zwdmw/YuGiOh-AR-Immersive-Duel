using System;
using YgomGame.Bg;
using TriggerLabelDefine = YgomGame.Bg.BgEffectSettingInner.TriggerLabelDefine;

namespace MDPro3
{
    internal static class QuestDuelFieldTriggerBridge
    {
        public static event Action<BgEffectManagerInner, TriggerLabelDefine, string> Triggered;

        public static void Publish(BgEffectManagerInner source, TriggerLabelDefine label, string seLabel)
        {
            Triggered?.Invoke(source, label, seLabel);
        }
    }
}
