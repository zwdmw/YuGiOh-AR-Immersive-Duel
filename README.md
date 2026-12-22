# MDPro3 · Quest 实机演示

在 Quest 头显里用手柄射线选牌、查看效果和处理连锁。点击动图可打开或下载带声音的 MP4 视频。

[Quest 开发分支](https://github.com/zwdmw/MDPro3/tree/quest-immersive-cleanup-msaa4-20260707) · [查看全部视频](https://github.com/zwdmw/MDPro3/tree/quest-demo-media)

### 对战实录 · 02:24

[![Quest 对战实录，展示卡片操作、连锁结算和怪兽召唤](Docs/QuestDemos/quest-duel.webp)](https://raw.githubusercontent.com/zwdmw/MDPro3/quest-demo-media/quest-duel.mp4)

[观看 1080p 对战视频](https://raw.githubusercontent.com/zwdmw/MDPro3/quest-demo-media/quest-duel.mp4)　从手牌查看卡片效果，选择召唤或放置，再看连锁如何结算。

| 场上怪兽与选牌 · 00:20 | 模型浏览 · 00:25 |
| :--- | :--- |
| [![切换视角查看场上怪兽，用手柄指向卡片](Docs/QuestDemos/quest-field.webp)](https://raw.githubusercontent.com/zwdmw/MDPro3/quest-demo-media/quest-field.mp4) | [![打开列表并切换展示模型](Docs/QuestDemos/quest-viewer.webp)](https://raw.githubusercontent.com/zwdmw/MDPro3/quest-demo-media/quest-viewer.mp4) |
| [观看场上视角](https://raw.githubusercontent.com/zwdmw/MDPro3/quest-demo-media/quest-field.mp4) | [观看模型切换](https://raw.githubusercontent.com/zwdmw/MDPro3/quest-demo-media/quest-viewer.mp4) |

---

## Mirrored from the chinese repo: https://code.moenext.com/sherry_chaos/MDPro3



## I'll be making changes to this as I want to make my own version, but I'll keep the original files in a seperate branch.

## MDPro3

A new version of YGOPro in Unity with MasterDuel Assets.

Unity version: 6000.0.10f1

Download link for the exact Unity: https://unity.com/releases/editor/whats-new/6000.0.10#installs

### Other required folders

* Android: You can find it from the Android apk.

* StandaloneWindows64: You can find it from the released MDPro3(windows).

* Picture/Art: https://code.mycard.moe/mycard/hd-arts

* Picture/Closeup: https://code.mycard.moe/mycard/ygopro2-closeup

* Picture/DIY: You can find it from the released MDPro3

* Sound: You can find it from the released MDPro3

### Tools

* DumpShaders: Used for replacement during built-in assets packaging.

* YGO Classes: Used to compile dependencies from YGOPro in this project.

* Translations: python scripts used to split translation.csv to translation.conf.

* QuickBMS: decrypt IDS_ITEM.bytes(names of items in Master Duel) and IDS_ITEMDESC.bytes(descriptions of items in Master Duel);

### For Contributors:

* If you want to edit in-game translations, please edit Tools/Translations/translations.csv with Excel. Do not edit translation.conf.

* If you want to edit bot.conf(Windbot), please edit it on YGOMobile(https://github.com/fallenstardust/YGOMobile-cn-ko-en), this project copy these files from it.
