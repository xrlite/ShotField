# ShotField activeContext

> 更新时间：2026-11-30 17:52（UTC+8）

## 当前目标

第一轮已收口：修复 VST 沙盘下圆桌与演员死黑。下一轮只做首屏品牌时刻（三层拱入场 + 透视层暖调），不得顺带改欢迎面板或云端配置。

## 当前事实

- 工程：Unity 6000.6.5f1 / PICO SDK 6.2.0 / Unity OpenXR / URP。
- 分支：`art/w1-hero`；本轮改 `Assets/Scripts/RuntimeUI/WarmHallVisualController.cs`、`Assets/Materials/WarmHall/MAT_WarmHall_Charcoal.mat`、`ProjectSettings/ProjectSettings.asset` 与 `activeContext.md`。
- 根因：设备开启 VST 后 `WarmHallVisualController` 关闭大厅灯光，但圆桌和演员仍显示；Editor 因 `Application.isEditor` 分支不关灯，所以正常。
- 修复：VST 沙盘保留暖中性 Spot `28`、冷中性 Point `5`、暖中性 Directional `0.85`；圆桌炭色基色改为 `0.125/0.110/0.095`。
- Editor 单变量复现：圆桌主体 ROI 平均亮度 `24.53 → 101.00`，提升 `4.12x`。
- 模拟器同机位 ROI：桌柱 `16.60 → 92.87`（`5.59x`），近零黑像素 `62.78% → 0.01%`；桌顶 `44.67 → 149.29`，近零黑像素 `8.02% → 0.05%`；三具代理 `34.14 → 136.30`，近零黑像素 `1.51% → 0.06%`。
- 演员证据：dev.5 同机位右侧演员近零黑像素 `23.33% → 0%`；dev.6 冷启动帧未出现全身演员，不能把该 ROI 的 `96.43` 冒充演员复测。
- 构建：dev.6 `0 error / 51 warnings`；`console_clean` PASS；`mr_tabletop_config` FAIL（2/3）、`tabletop_scale` NO-VERDICT（演员数断言）仍是既有失败，不能写成全绿。
- APK：`Build/ShotField_0.1.1-dev.6.apk`；`versionName=0.1.1-dev.6` / `versionCode=8` / ARM64-only / 74,725,098 bytes / SHA-256 `10e16d8ed73ab782e64f3628996785d0377a7bfc5855b3a181ad34620022b213`。
- 设备：官方 PICO Emulator 6.2.1 / `emulator-5554`；dev.6 进程存活，crash buffer 0 行。
- 证据：`05_验证记录/2026-11/20261130_1741_模拟器_dev6_同机位终验.png`、`gate_logs/emu_dev6_roi_20261130.txt`、`gate_logs/emu_dev6_app_20261130.log`。

## 刚踩的坑

- 不要用 Editor 正常画面推断设备正常；VST 分支只在非 Editor 生效。
- 冷启动截图可能早于全身演员出现；演员 ROI 必须在对象确实入画后采样。
- 工作树存在其他 AI/Unity 生成的未提交差异；提交时只暂存本轮文件，不暂存 `DefaultVolumeProfile.asset`、字体 SDF 或 ActorA 材质。
- Unity 正常关闭用标题匹配 `ShotField` 的 `CloseMainWindow()`；不要强杀，也不要关闭其他 Unity 实例。

## 下一步

1. 仅提交本轮四个文件；不推送、不动云端文案。
2. 第二轮先读 V4.0 总纲与现有首屏实现，固定 Editor 机位做三层拱入场和透视暖调 before/after。
3. 第三轮再处理欢迎面板摩尔纹与单屏单动作重排。
4. 真机能力继续 `pending-真机`；不得把模拟器结果写成真机已验证。
