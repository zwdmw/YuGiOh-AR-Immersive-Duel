# 游戏王AR沉浸决斗

**[下载 1.2.5][release]** · [安装](#安装指南) · [手柄操作](#手柄操作) · [开发](#开发指南) · [致谢](#项目致谢)

[![场地伙伴与模型浏览，点击播放 25 秒演示](Docs/QuestDemos/viewer.webp)][viewer]

**[▶ 场地伙伴与模型浏览 · 00:25][viewer]**　用手柄切换伙伴，把模型拉近、转动，或移到自己身边。

在 **Meta Quest** 中用手柄选牌、召唤怪兽、处理连锁。靠近场地看召唤演出，或缩小场地俯看双方布局。感谢 [MDPro3 原项目][original] 提供决斗系统和客户端基础。

## 决斗实录

| [![巨神兵对战](Docs/QuestDemos/obelisk.webp)][obelisk] | [![天空龙召唤](Docs/QuestDemos/summon.webp)][summon] |
| :---: | :---: |
| **[巨神兵对战 · 00:20][obelisk]** | **[天空龙召唤 · 00:54][summon]** |
| 从场上怪兽转向手牌，用射线选卡 | 选定场上目标，近看天空龙登场 |

[![决斗场地展示，查看卡片效果、连锁面板和场上的怪兽](Docs/QuestDemos/arena.webp)][arena]

**[决斗场地展示 · 02:24][arena]** · [1080p 下载][hd] · [视频目录][media]

**00:10** 手牌与效果文字　·　**00:41** 连锁顺序　·　**01:26** 召唤选项与怪兽站位

## 玩法与内容

- **单人对战**　从「单人模式」进入，使用内置卡组，或在「卡组编辑」中调整自己的卡组。1.2.5 提供 A35 对手模型、59 副内置卡组和 29,017 副随机对战卡组。
- **卡片与连锁**　射线指向卡片时，面板显示效果文字和当前可用操作。多张卡片进入连锁后，按 C1、C2 等编号查看发动顺序。
- **场地与伙伴**　调整决斗场大小和观察位置，查看召唤、攻击和伤害演出。进入模型预览后，摇杆改为控制模型的位置、距离与大小。

**显示模式**　1.2.5 使用虚拟决斗场，默认关闭摄像头透视。演示视频来自开发期间的头显录屏。重新整理资源后的发布包尚未在头显上实测。

## 安装指南

[**Quest 1.2.5 发布页**][release]　· [安装脚本][install] · [手动安装][manual] · [SHA-256][checksums]

| 首次安装 | 需要准备 |
| --- | --- |
| 设备 | 支持 OpenXR 的 Meta Quest，ARM64，Android API 32 或更高版本 |
| 下载 | **1 个 APK 和 47 个资源包**，约 7.81 GB。电脑和头显各预留 10 GB |
| 卡池 | 14,779 个 OCG / TCG 卡号，仅含官方卡片，支持简体中文 |

### Windows 快速安装

1. 在头显开启开发者模式，用 USB 数据线连接电脑，在头显中允许 USB 调试。
2. 把 [安装脚本][install] 存入空文件夹。下载并解压 [Android SDK Platform-Tools][adb]，将 `platform-tools` 文件夹放在脚本旁。如果已将 `adb` 加入 PATH，可跳过这一步的工具下载。
3. 在脚本所在文件夹打开 PowerShell，运行下面的命令。脚本会下载并校验全部文件，再安装应用和资源。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install-MDPro3-Quest.ps1
```

等脚本显示「安装及关键文件检查完成」，再从头显的「未知来源」打开 **MDPro3**。1.2.5 沿用原应用名称和包名 `com.ygo.mdpro3.quest`。

<details>
<summary><strong>手动安装、续传与升级</strong></summary>

- **手动安装**　下载 [APK][apk] 和 [发布页][release] 中全部 47 个 `Quest-*.zip`。先安装 APK，再按[手动安装说明][manual]合并解压各包。GitHub 自动生成的源码压缩包无需安装。
- **资源目录**　头显中的 `/sdcard/Android/data/com.ygo.mdpro3.quest/files/` 下应直接看到 `Data`、`Android`、`Picture` 等目录。保留 `Data/script.zip` 与 `DeckPools/usable_decks.zip` 的压缩格式。
- **中断与校验**　重跑脚本会跳过已校验的文件。命令末尾加 `-DownloadOnly` 可只下载，加 `-VerifyOnly` 可只检查本地文件。可对照[资源清单][manifest]排查缺失分包。
- **升级**　先备份个人卡组和存档。脚本会覆盖同名运行资源，保留现有卡组和其他扩展。若需要纯官方卡池，请移出旧版自定义扩展。

</details>

<details>
<summary><strong>找不到头显、缺基础包或签名冲突</strong></summary>

| 现象 | 处理方式 |
| --- | --- |
| 头显未授权 | 在 Platform-Tools 目录运行 `.\adb.exe devices`，戴上头显确认授权，看到状态为 `device` 后重试。 |
| 提示缺少基础包 | 关闭应用，检查 `files/Data/items.txt` 与 `files/Android/MasterDuel`，确认没有多套一层目录，再运行安装脚本。 |
| 部分卡图或演出缺失 | 先校验所有分包。原画、整卡图和特写的覆盖范围不同，部分卡号没有独立图片。 |
| 无法覆盖旧版本 | 1.2.5 使用 Android Debug 签名。若旧版证书不同，先备份个人数据，再考虑卸载旧版。 |

</details>

## 手柄操作

![决斗时的左右手柄按键和摇杆示意图](Docs/QuestDemos/controls.png)

**第一次出牌**　将射线对准手牌，按扳机选择卡片。以「太古的白石」为例，当面板列出「通常召唤」和「放置」时，选定动作，再按提示选择区域。想继续读效果时，对准卡片按下右摇杆固定详情，再按一次解除。

| 操作 | 决斗中 | 模型预览中 |
| --- | --- | --- |
| 左摇杆 | 上下调整视点高度，左右缩放场地 | 上下左右移动模型 |
| 右摇杆 | 按观察方向前后左右移动 | 上下调远近，左右调大小 |
| 右手扳机 | 点击卡片、区域或菜单 | 对准模型，按住并拖动以旋转 |
| A 键 | 按住加快移动、旋转和缩放 | 重置模型位置、角度和大小 |
| B 键 | 按住并左右推右摇杆转身 | 伙伴预览中会移除选中的展示对象 |

决斗外，按左手柄 **X** 键可重新对准主界面。决斗中切换阶段时，按面板提示选择「战斗阶段」「主要阶段2」或「结束阶段」。

## 开发指南

**[1.2.5 源码][source]**　·　[Quest 开发分支][dev]　·　[调试工具][debug]

要研究头显交互，可从发布标签 `quest-v1.2.5-20260711` 开始。下表以一次点选为例，说明输入、决斗逻辑和场景显示如何配合。

| 环节 | 源码入口 | 主要职责 |
| --- | --- | --- |
| 手柄输入 | [QuestXrBootstrap][xr] | 读取射线、扳机和摇杆，判断指向卡片、卡堆还是界面 |
| 操作选择 | [QuestDuelNativeUi][ui] | 显示卡片详情、可选动作和阶段按钮，将选择送回决斗逻辑 |
| 对局状态 | [OcgCore][ocg] | 处理决斗消息，更新卡片位置、阶段和行动状态 |
| 三维显示 | [QuestDuelWorldPresenter][world] | 把卡片和卡堆映射到场地，显示召唤、攻击、连锁和生命值变化 |
| 场地演出 | [场地动画][stage] · [伙伴模型][mate] | 将场地事件传给对应的动画与伙伴对象 |

<details>
<summary><strong>从源码构建 Android ARM64 APK</strong></summary>

使用 [Unity 6000.0.28f1][unity]，安装 Android Build Support、SDK、NDK 和 OpenJDK。工程使用 IL2CPP 和 OpenXR。下面的 Windows 示例沿用仓库脚本中的目录。

```powershell
git clone --depth 1 --branch quest-v1.2.5-20260711 https://github.com/zwdmw/YuGiOh-AR-Immersive-Duel.git D:\game\MDPro3-src
Set-Location D:\game\MDPro3-src
```

[构建脚本][build] 默认从 `D:\Unity\Editors\6000.0.28f1\Editor\Unity.exe` 启动编辑器。路径不同可用 `-UnityExe` 与 `-ProjectRoot` 指定。构建前按 [QuestBuild.cs][builder] 的资源检查逻辑准备本地文件。

- 工程中已有 `Assets/StreamingAssets/Android.zip` 时，构建会检查其中的 `Android/MasterDuel` 及场地、材质和特效目录。
- 使用外部资源时，准备 `D:\game\MDPro3` 和 `D:\game\MDPro3-AndroidAIO` 两个目录。前者存放解压的 `Data` 和 `Android`，缺少相应目录时，构建会在后者查找 `Data-V1.4.4F.zip` 和 `Android-V1.4.4F.zip`。发布页的分包需要合并解压后使用。

```powershell
.\Tools\CompileCheck-MDPro3Quest.ps1
.\Tools\Build-MDPro3Quest.ps1
```

编译和构建日志写入工程的 `Logs` 目录，APK 输出到 `D:\game\MDPro3-Quest\MDPro3-Quest.apk`。外部运行资源需另行部署。排查问题可查看[运行资源脚本][resources]和[调试会话说明][debug]。

</details>

<details>
<summary><strong>上游资源、工具与参与贡献</strong></summary>

- 修改翻译时编辑 [translations.csv][csv]，通过 [Translations 工具][translations] 生成配置，避免直接修改生成的 `translation.conf`。
- WindBot 的 `bot.conf` 从 [YGOMobile][mobile] 同步。着色器与 YGOPro 依赖工具见 [Tools][tools]。
- 上游工程使用 `Android` 或 `StandaloneWindows64` 平台资源，卡图来源包括 [原画][art] 和 [特写][closeup]。`Picture/DIY` 与 `Sound` 沿用原工程的资源目录结构。

</details>

## 项目致谢

感谢 **[MDPro3 原项目][original]** 及其社区贡献者。本仓库从 [SethPDA/MDPro3][fork] 派生，在原有 Unity 客户端和 YGOPro 决斗逻辑上，加入 Quest 手柄交互、三维场地和伙伴展示。[原始文件分支][origbranch] 可供对照。

本项目为社区衍生作品。仓库代码许可见 [GPL-3.0](LICENSE)。游戏商标、卡图、模型、音频等素材的权利归各自权利人所有。

[release]: https://github.com/zwdmw/YuGiOh-AR-Immersive-Duel/releases/tag/quest-v1.2.5-20260711
[install]: https://github.com/zwdmw/YuGiOh-AR-Immersive-Duel/releases/download/quest-v1.2.5-20260711/Install-MDPro3-Quest.ps1
[manual]: https://github.com/zwdmw/YuGiOh-AR-Immersive-Duel/releases/download/quest-v1.2.5-20260711/INSTALL-Quest.md
[apk]: https://github.com/zwdmw/YuGiOh-AR-Immersive-Duel/releases/download/quest-v1.2.5-20260711/MDPro3-Quest.apk
[checksums]: https://github.com/zwdmw/YuGiOh-AR-Immersive-Duel/releases/download/quest-v1.2.5-20260711/SHA256SUMS.txt
[manifest]: https://github.com/zwdmw/YuGiOh-AR-Immersive-Duel/releases/download/quest-v1.2.5-20260711/quest-resource-manifest.json
[adb]: https://developer.android.com/tools/releases/platform-tools
[viewer]: https://cdn.jsdelivr.net/gh/zwdmw/YuGiOh-AR-Immersive-Duel@16725506da9368273b16b5fe399008411fe38719/quest-viewer.mp4
[obelisk]: https://cdn.jsdelivr.net/gh/zwdmw/YuGiOh-AR-Immersive-Duel@16725506da9368273b16b5fe399008411fe38719/quest-field.mp4
[summon]: https://cdn.jsdelivr.net/gh/zwdmw/YuGiOh-AR-Immersive-Duel@16725506da9368273b16b5fe399008411fe38719/quest-summon.mp4
[arena]: https://cdn.jsdelivr.net/gh/zwdmw/YuGiOh-AR-Immersive-Duel@16725506da9368273b16b5fe399008411fe38719/quest-arena.mp4
[hd]: https://github.com/zwdmw/YuGiOh-AR-Immersive-Duel/raw/refs/heads/quest-demo-media/quest-duel.mp4
[media]: https://github.com/zwdmw/YuGiOh-AR-Immersive-Duel/tree/quest-demo-media
[source]: https://github.com/zwdmw/YuGiOh-AR-Immersive-Duel/tree/quest-v1.2.5-20260711
[dev]: https://github.com/zwdmw/YuGiOh-AR-Immersive-Duel/tree/quest-immersive-cleanup-msaa4-20260707
[debug]: https://github.com/zwdmw/YuGiOh-AR-Immersive-Duel/blob/quest-v1.2.5-20260711/Tools/QUEST_DEBUG_AUTOMATION.md
[xr]: https://github.com/zwdmw/YuGiOh-AR-Immersive-Duel/blob/quest-v1.2.5-20260711/Assets/Scripts/MDPro3/QuestXrBootstrap.cs
[ui]: https://github.com/zwdmw/YuGiOh-AR-Immersive-Duel/blob/quest-v1.2.5-20260711/Assets/Scripts/MDPro3/QuestDuelNativeUi.cs
[ocg]: https://github.com/zwdmw/YuGiOh-AR-Immersive-Duel/blob/quest-v1.2.5-20260711/Assets/Scripts/MDPro3/Servants/OcgCore.cs
[world]: https://github.com/zwdmw/YuGiOh-AR-Immersive-Duel/blob/quest-v1.2.5-20260711/Assets/Scripts/MDPro3/QuestDuelWorldPresenter.cs
[stage]: https://github.com/zwdmw/YuGiOh-AR-Immersive-Duel/blob/quest-v1.2.5-20260711/Assets/Scripts/MDPro3/QuestDuelFieldPresentationAdapter.cs
[mate]: https://github.com/zwdmw/YuGiOh-AR-Immersive-Duel/blob/quest-v1.2.5-20260711/Assets/Scripts/MDPro3/QuestMate3DProxy.cs
[unity]: https://github.com/zwdmw/YuGiOh-AR-Immersive-Duel/blob/quest-v1.2.5-20260711/ProjectSettings/ProjectVersion.txt
[build]: https://github.com/zwdmw/YuGiOh-AR-Immersive-Duel/blob/quest-v1.2.5-20260711/Tools/Build-MDPro3Quest.ps1
[builder]: https://github.com/zwdmw/YuGiOh-AR-Immersive-Duel/blob/quest-v1.2.5-20260711/Assets/Scripts/Editor/MDPro3Quest/QuestBuild.cs
[resources]: https://github.com/zwdmw/YuGiOh-AR-Immersive-Duel/blob/quest-v1.2.5-20260711/Tools/Install-QuestRuntimeResources.ps1
[csv]: https://github.com/zwdmw/YuGiOh-AR-Immersive-Duel/blob/quest-v1.2.5-20260711/Tools/Translations/translations.csv
[translations]: https://github.com/zwdmw/YuGiOh-AR-Immersive-Duel/tree/quest-v1.2.5-20260711/Tools/Translations
[tools]: https://github.com/zwdmw/YuGiOh-AR-Immersive-Duel/tree/quest-v1.2.5-20260711/Tools
[art]: https://code.mycard.moe/mycard/hd-arts
[closeup]: https://code.mycard.moe/mycard/ygopro2-closeup
[mobile]: https://github.com/fallenstardust/YGOMobile-cn-ko-en
[original]: https://code.moenext.com/sherry_chaos/MDPro3
[fork]: https://github.com/SethPDA/MDPro3
[origbranch]: https://github.com/zwdmw/YuGiOh-AR-Immersive-Duel/tree/originalFiles
