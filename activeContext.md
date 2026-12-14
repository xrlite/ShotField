# ShotField activeContext

> **本文件已废弃（2026-11-30 后停更），仅作历史归档保留。**
> 当前上下文一律以 [`Docs/STATE.md`](Docs/STATE.md) 为准；协作规矩见 [`Docs/COLLAB.md`](Docs/COLLAB.md)、权限边界见 [`Docs/CLOUD_BRIEF.md`](Docs/CLOUD_BRIEF.md)。

> 更新时间：2026-11-30 22:53（UTC+8）

## 当前目标

修复 Android 端 TMP 字体透明/错误渲染；只做这一轮，设备画面验收后再进入欢迎页布局重排。

## 当前事实

- 工程：Unity 6000.6.5f1 / PICO SDK 6.2.0 / Unity OpenXR / URP；分支 `art/w1-hero`。
- 根因：`RuntimeUiFactory` 强制把 SDFAA 字体材质替换为 `ShotField/UIAtlasText`，该 shader 不解码 SDF 距离场。
- 本轮文件：`Assets/Scripts/RuntimeUI/RuntimeUiFactory.cs`（156 行）、`ProjectSettings/GraphicsSettings.asset`、`ProjectSettings/ProjectSettings.asset`、`activeContext.md`。
- 具体改法：克隆 `font.material` 保留 `TextMeshPro/Mobile/Distance Field`，绑定 `font.atlasTexture`；Always Included Shaders 改用 TMP SDF Mobile GUID `fe393ace9b354375a9cb14cdbbc28be4`。
- Editor：编译 0 错 0 警；项目 EditMode 34/34 PASS；Play Mode 回读材质 `ShotFieldUIText (Instance)` / `TextMeshPro/Mobile/Distance Field`。
- APK：`0.1.1-dev.14` / versionCode 16 / ARM64-only；SHA256 `cbeaf00cb02437353dd6b1a383b69b9b3c045c30c1b87db47b1e97d675df0763`；构建 0 error、46 warning。
- 模拟器：官方 PICO Emulator 6.2.1 / `emulator-5554`；冷启动后 `HUBDIAG reveal-done alpha=1.00 raycast=True`，欢迎面板文字不透明，卡片金色核心像素 RGB `(208,167,83)` 共 9437 px。
- 证据：`05_验证记录/2026-11/20261130_模拟器_dev14_欢迎面板_结束帧_v02.png`、`emu_dev14_restored_20261130.log`、`emu_dev14_hubdiag_20261130.log`；crash buffer 0 行。
- 工作树仍有其他 AI/Unity 产生的未提交差异：`ActorA_Clay.mat`、字体 SDF asset、`DefaultVolumeProfile.asset`、`TimeManager.asset`；提交只暂存本轮文件。

## 刚踩的坑

- Unity 打开时外改 `ProjectSettings.asset` 会被内存状态回写；版本号必须用 Editor API `PlayerSettings.bundleVersion` / `PlayerSettings.Android.bundleVersionCode` 设置并 `AssetDatabase.SaveAssets()`。
- dev.14 冷启动日志仍出现 `level0` split 读取错误、4 条脚本序列化布局警告和 AssetPack 类缺失；画面与交互仍正常，crash buffer 为空。不得写成“运行期零错误”，需另轮定位。
- 模拟器不允许 versionCode 降级，dev.13 A/B 安装被系统拒绝；已恢复 dev.14/code16。
- `pico-cli capture screenshot --spatial` 可用于同机位取证；WorldSpace UI 验收继续走官方右柄射线，不用 adb tap。

## 下一步

1. 字体修复已提交（f4d01ee），CHANGELOG 已登记；不推送、不动云端文案、不跑 `pico-release-cli-cn commit`。
2. 下一轮单独重排欢迎页：降低面板感、强化单主行动与空间层次；不连带改沙盘。
3. 再下一轮把桌面胶囊占位改成可读的微缩场景；先出固定机位 before/after，不碰待裁定场景资产。
4. `level0` 与序列化警告单列卡点，先比对 dev.13 同环境日志再定根因。
5. 真机能力继续 `pending-真机`；五轨实际运动、GLB Android、九步连续录屏仍 `未验证`。
