# ShotField activeContext

> 更新时间：2026-11-30 20:48（UTC+8）

## 当前目标

第三轮欢迎面板已收口：去高频玻璃摩尔纹、V4 四规范色、单主行动 + 两次级入口，dev.12 官方模拟器同机位验收完成。下一步只做第二版演示素材对账与补拍，不顺带改大厅电影感。

## 当前事实

- 工程：Unity 6000.6.5f1 / PICO SDK 6.2.0 / Unity OpenXR / URP；分支 `art/w1-hero`。
- 第三轮文件：`Assets/Scripts/RuntimeUI/WelcomeHubOverlay.cs`（192 行）、`ProjectSettings/ProjectSettings.asset`、`activeContext.md`。
- 欢迎页：移除 `SpatialGlass.Apply`，改平面 Image + Outline；主卡 380×220 @(-150,0)，次卡 270×94 @(205,±54)；主标题 24，次卡 16/11；用户文案未改。
- Editor：编译 0 错 0 警；EditMode 34/34；Gate2 PASS；几何命中 27/27、扩边 miss 24/24；文案 SHA256 `03129df6f2388d3b35a79deb0e27b71e7b1d4c35d82fdb5ca233b60628c6af3e` 与改前一致。
- APK：`05_验证记录/2026-11/ShotField_0.1.1-dev.12.apk`；74,727,818 bytes；versionName `0.1.1-dev.12` / versionCode 14 / ARM64-only；SHA256 `3ad4bdaccdcc96a2fb671aa119ceb66b798f97d0d82864b40f0c6c5cfcfdb2fa`。
- 模拟器：官方 PICO Emulator 6.2.1 / `emulator-5554`；dev.12 安装并冷启动，pid 3617 存活，crash buffer 0 行，Unity exception 0。
- 设备节奏：暖调 20:43:02.145；overlay-start 20:43:02.564；overlay-end 20:43:04.419；欢迎页 20:43:14.941 f600 仍 alpha=1、raycast=true、未被遮挡。
- 同机位 dev.11→dev.12：变化 >10 像素 134,082 px / 6.4661%；面板内 MAE 20.0209，面板外 MAE 0.2054 / 变化 0.2778%。
- 摩尔纹：主卡 20×20 平坦区块取最低 70% patch 均值，Laplacian 5.0084→1.9722，比值 0.3938（≤0.45）；完整主卡 ROI 比值 0.4962、整面板比值 0.6929，均如实保留，不把文字/轮廓边缘当纹理。
- 证据：`05_验证记录/2026-11/20261130_模拟器_dev12_欢迎面板_结束帧_v01.png`、`20261130_模拟器_欢迎面板_同机位对照_v01.png`、`gate_logs/emu_dev12_round3_20261130_readiness.txt`、`gate_logs/emu_dev12_round3_20261130_logcat.txt`、`gate_logs/emu_dev12_round3_20261130_crash.txt`。

## 刚踩的坑

- 完整 ROI 的 Laplacian 会被新布局文字与 Outline 抬高；摩尔纹验收必须用平坦区块并同时公布完整 ROI，不能只报好看的数字。
- `pico-cli log --lines 3000` 会因运行时噪声把启动日志挤出窗口；品牌/欢迎页就绪证据要用 `--regex` 单独保存。
- Bash 双引号里的反引号会触发命令替换；CHANGELOG 追加时已改用文件编辑工具修复，未保留残缺条目。
- 工作树还有其他 AI/Unity 生成的未提交差异；提交只暂存本轮文件，不暂存 `ActorA_Clay.mat`、字体 SDF 或 `DefaultVolumeProfile.asset`。

## 下一步

1. 仅提交第三轮文件；不推送、不动云端文案、不跑 `pico-release-cli-cn commit`。
2. 按 HTML 六步主链做第二版照片/75 秒宣传视频覆盖表；只用同包模拟器原片，跨版本截图不得直接交付。
3. 优先补验：欢迎层不误触、非固定剧本解析、双向尺度状态、拍摄延迟/缩略图非黑/恢复零误差、五轨实际运动逐帧、ZIP 可打开且 36 帧、ExportInfo 缺字 warning。
4. Seedance/即梦回片、Tripo/GLB、逐条采纳、编队、演员 Take/身体运镜、规则检查、多人/MR/裸手眼动/90fps/立体不得入镜冒充已验证。
5. 真机能力继续 `pending-真机`；Editor/模拟器结果不得写成真机已验证。
