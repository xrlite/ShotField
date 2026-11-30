# ShotField activeContext

> 更新时间：2026-11-30 20:00（UTC+8）

## 当前目标

第二轮已收口：首屏三层拱入场 + 镜场字标 + 透视暖调已在官方模拟器冷启动复现。下一轮只做欢迎面板去摩尔纹与单屏单动作重排，不得顺带改大厅电影感或云端配置。

## 当前事实

- 工程：Unity 6000.6.5f1 / PICO SDK 6.2.0 / Unity OpenXR / URP；分支 `art/w1-hero`。
- 本轮文件：新增 `Assets/Scripts/RuntimeUI/FirstScreenBrandMoment.cs`（186 行）；改 `WarmHallVisualController.cs`、`ShotField.RuntimeUI.asmdef`、`ProjectSettings/ProjectSettings.asset`、`activeContext.md`。
- 品牌实现：三层 V4 规范色拱门 + “镜场 ShotField”字标；设备 WorldSpace Canvas / sortingOrder 10000；拱门 Image 使用 UI/Default 实例材质并设 renderQueue 4000。
- 冷启动节奏：`Time.unscaledDeltaTime` 单帧钳制 0.05 s，避免设备首帧大 delta 把 1.6 s 动画直接跳完。
- 透视暖调：OpenXR VST 可用时调用 `SetColorMapbyMonoToRgba` + `SetPassthroughStyle`，256 色 LUT 为暖中性；环境光手动 Flat `0.16/0.135/0.11`。
- Editor：固定机位峰值截图已确认三层拱门与字标同屏；编译 0 错 0 警；EditMode 34/34；Gate2 PASS。
- 模拟器：官方 PICO Emulator 6.2.1 / `emulator-5554`；dev.11 安装成功，versionName `0.1.1-dev.11` / versionCode 13 / ARM64-only。
- APK：`05_验证记录/2026-11/ShotField_0.1.1-dev.11.apk`；74,726,958 bytes；SHA256 `f70c02cc4d549bf57ad51a589164df899b8a039a741874bf5f6741354eb7a2d7`。
- 设备日志：暖调 19:58:58.797；overlay-start 19:58:59.039；overlay-end 19:59:00.892；时长 1.853 s；进程 pid 3508 存活；crash buffer 0 行。
- 同机位 dev.10→dev.11：变化 >10 像素 326,897 px / 15.76%；中央 ROI 金色 25,986 px、银灰 147,826 px；dev.11 峰值→结束变化 6.32%，确认拱门退场回欢迎面板。
- 证据：`05_验证记录/2026-11/20261130_模拟器_品牌拱_同机位对照_v01.png`、`20261130_模拟器_dev11_品牌_序列_抽帧_v01.png`、`gate_logs/emu_dev11_brand_20261130_summary.txt`。

## 刚踩的坑

- WorldSpace 下默认 UI 材质 queue 3000 会被欢迎面板玻璃遮住；同 Canvas 的 TMP 字标仍可见，不能据此判断整层正常。实例材质 queue 4000 后设备三层拱门恢复。
- Unity 未自动拾取外部脚本改动时，先 `AssetDatabase.Refresh()` 再编译；Play Mode 中看到的仍是旧程序集。
- 模拟器启动只设 `ANDROID_AVD_HOME` / `ANDROID_SDK_HOME` / `ANDROID_SDK_ROOT`，加 `-gpu angle_indirect -no-snapshot-save` 并补 emulator PATH；不要重跑 `pico-cli setup`。
- 工作树有其他 AI/Unity 生成的未提交差异；提交只暂存本轮文件，不暂存 `ActorA_Clay.mat`、字体 SDF 或 `DefaultVolumeProfile.asset`。

## 下一步

1. 仅提交本轮文件；不推送、不动云端文案、不跑 `pico-release-cli-cn commit`。
2. 第三轮先固定 Editor 机位，按已定规格只改 `WelcomeHubOverlay.cs`：去高光玻璃、平面底色 + Outline、主卡 380×220、次卡 270×94、单屏单动作。
3. 第三轮验收：边缘 ±4 px Laplacian ≤基线 45%；27/27 命中、24/24 扩边 miss、三回调各一次、文案 hash 不变。
4. 真机能力继续 `pending-真机`；不得把模拟器结果写成真机已验证。
