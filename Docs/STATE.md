# ShotField 云端上下文（STATE）

> 云端 AI 与跨会话协作的开工上下文。更新时间：2026-12-16（M4 干净克隆复现与赛道/文档对账）。  
> 本文件由本地 `05_验证记录/activeContext.md` 与当前仓库实况提炼，手写区块按实更新，`AUTO` 区块由 `Tools/sync/Sync-State.ps1` 维护。

## 1. 仓库边界

- Git 仓库根 = `04_Project/ShotField`（Unity 工程），**不是**整个 `F:\pico`。
- `01_产品文档` / `05_验证记录` / `06_素材` / `07_提交包` / `08_归档` 与所有 APK **不在版本控制内**。
- 二进制与凭据不入库：`*.apk`、`*.keystore`、`.env`、`ai_config.local.json`、`ai_credentials.json` 已被 `.gitignore` 排除。

## 2. 分支

| 分支 | 用途 |
| :--- | :--- |
| `fix/sp01-p0-loop` | **当前活跃主开发线**（含 SP01 P0 全流程、AI 创作权保护、M1–M4 与冲刺收口；当前 `91eceb5` 对应 tag `submission-sp01-v94`，历史 `cc02a2c` 对应 tag `submission-sp01-v93`） |
| `main` | **默认分支 / 公开展示主线**（已同步至 `91eceb5`；后续须经 PR 或显式授权安全合入，禁止 force-push） |
| `art/w1-hero` | 前序主线（受保护，需走 PR 合入） |
| `art/w1-b2` / `ui/w1-flow` / `review/w1-thumbnails` / `tooling/qoder-skill` / `art/w2-sandbox` / `docs/state-sync-20261216-1040` | 历史并行工作树分支 |

## 3. 当前构建基线与干净克隆复现

- 唯一启用构建场景：**`Assets/Scenes/SP01_Studio.unity`**（`ProjectSettings/EditorBuildSettings.asset`；`SC01_Main.unity` 等未进构建）。
- 引擎与 SDK：Unity `6000.6.5f1` + `com.bytedance.pico.spatialadapter#6.3.0` + `OpenXR 1.18.0`，强制 Android **ARM64 + IL2CPP + ASTC**；`AndroidManifest.xml` 主入口为 `SpatialAdapterPlayerActivity`（`worldscaletype=2`、`volumebasepanel=1`）。
- 构建入口：`SpatialMvpBuild.BuildMvp`（必须新进程加 `-quit` 且不加 `-batchmode`）或 Editor 内 `BuildAndroid.BuildToPath`；构建前必须回读 `Assets/Resources/PICOProjectSetting.asset` 确认 `isEyeTracking=1` 且 `isEyeTrackingCalibration=1`。
- **干净克隆音频复现**：`Sp01SoundBuild.cs` 打包前要求 7 首 `.ogg`（`Atrium`/`Workprint`/`LastLight`/`Canopy`/`Open`/`Set`/`Cut`）。`Tools/ComposeStudio.py` 默认写入仓库内 `Tools/GeneratedAudio/Studio_v01`（支持 `--ogg-only` / `--legacy-dir` / `--sync-legacy`），`Assets/Scripts/Core/StudioSoundCatalog.cs` 已同步优先解析仓库内 `Tools/GeneratedAudio/Studio_v01` 并回退旧目录（`.gitignore` 排除的 `LocalGenerated/`、`TianGong*`、`com.kitwright.unity.mcp/`、`SpatialMVP/*.png` 与 `/Tools/GeneratedAudio/` 无阻塞性引用）。
- **版本与可追溯基线**：
  - 历史 `v93`：`cc02a2c7919430c69ffd9168fb371c3b6015deec`（tag `submission-sp01-v93`，12:09 包 `114,156,862` B / `0CA6B8901357FBFF40F625F8B71362B837C7939652E9EFEA017378C1354E58AC`；14:01 本机同源覆盖 `114,153,310` B / `A8B4FF67FD39B705C95F13DA05C5BF3FF97BCB55CE84C49A5E59035B1158ADEB`，签名 `CN=Android Debug` 指纹 `231ea515...c1a`）。
  - 当前候选 `v94`：`91eceb57c995a127c71d46c7bef807deff0957df`（tag `submission-sp01-v94`，`main` 与 `fix/sp01-p0-loop` 同步，GitHub guard success）；`ShotField_SP01_b0_v94.apk`，`114,169,658` B / SHA-256 `48917F88C1FF8B7571BE8AFD4C7489091E28A442D108BB9CF36270269345516D`，`0.0.1-sp01.94` / versionCode `94`，2026-12-16 16:02:21 构建，签名 `CN=Android Debug`（`231ea515...c1a`）；构建守卫要求后续 `>= v95` 且拒绝覆盖既有 APK。
  - 模拟器已验证截至 `v94` 主链路（`20261216_v94_emu/`：安装/monkey 启动→设置/教程→想法→雨夜末班车→开拍/停拍→回看暂停恢复退出→1:1→回沙盘→重启恢复作品，`v94_full_logcat.log` 140,023 行，FATAL=0）；冷启动需约 2–3 分钟输入预热（`20261216_m2_triage/M2_EMULATOR_INPUT_TRIAGE.md`）。

## 4. 验收三栏（严格遵守，禁止越级宣称）

| 能力 | 状态 | 说明 |
| :--- | :--- | :--- |
| 单人空间导演全链路（引导/建景/摆位/拍摄/剪辑/审片/导出/1:1） | Editor 已验证 / 部分模拟器已验证 | v04–v13/v89 模拟器已验冷启动、首页、沙盘、录 Take、回看审片条、1:1 开拍与回沙盘；M1 边界提示与安全 `ACT_FILM_REVIEW` 已落地 |
| AI 创作权四环保护（锁定/暂停/撤销/需确认）+ MCP 文件 IPC | Editor 已验证 | `999eac3` / `f489ef2` 等已入库；真实大模型经 MCP 自主规划调用仍为 `未验证` |
| SP01 多人联机（`Sp01NetworkBridge` + `Sp01NetworkPanel`） | Editor 已验证 / 双头显 `pending-真机` | 已复用 `Core/NetworkSession`（`SceneId="SP01"`）与 `ToBase/FromBase` 双尺度同步、Host 端 `Observer` 拦截；`Sp01MultiplayerAndLabPlayTests` + `NetworkSessionVerifier`（13/13+6/6）+ `NetworkRuntimeBindingVerifier`（5/5）均 PASS |
| SP01 观众实验室 & 实验开关（`Sp01AudienceLab` + `Sp01LabPanel` + `LabFeatureFlags`） | Editor 已验证 / 真机眼动 `pending-真机` | 已实现 10Hz 穿玻璃视线采样（标明头向射线近似）、Layer 5 无碰撞热区、面板互斥、导出隔离与 JSON 报告；PlayMode 自动化测试 PASS |
| V4.1 云晶玻璃 UI 精进（M2） | Editor 已验证 / 模拟器已验证（界面渲染） / 真机 `未验证` | 分层透明度、3100–3120 渲染队列防穿帮、同心圆角与让位排版已附 7 组 `before/after` 截图；v94 已上模拟器验证主链路 |
| 空间交互输入与双端实机协同、高帧率实测、硬件 MP4 编码 | `pending-真机` | 模拟器空间输入经 2–3 分钟预热已验证可用（M2 排障结论，v94 终验）；真机与双端协同仍未验证 |

## 5. 已知债务与工作区状态

| 项 | 现状 |
| :--- | :--- |
| 文件体量 | 200 行是**熵增参考线，不是红线**。`Assets/Scripts/` 现 **724 个脚本 / 89,005 行**（`entropy_check.ps1` 终验），**40 个文件**在 200 行参考线以上（最大 `Sp01NetworkBridge.cs` 666 行、其次 `Sp01AudienceLab.cs` 583 行、`Sp01EditDesk.cs` 396 行），属正常按职责划分。 |
| M3 健康修复 | 已清理 `Sp01World.cs` `CS0105` 重复 `using`、补齐 `EnhancedTouchSupport.enabled` 守卫、改 `VideoComparisonPlayer` 为惰性 RT 绑定、恢复 `Assets/Editor/SpatialAdapterResourceData.asset`、加固 `Tools/gates/*` 与 `e2e_common.py` 的 `05_验证记录` 解析。 |
| 工作区归档 | 编码错乱孪生目录 `05_楠岃瘉璁板綍`（21 文件，已抢救保留 2 张规范命名 v89 截图）与空目录 `05_验证记录\.kwtmp` 已安全移入 `08_归档\`，详见 `05_验证记录/2026-12/WORKSPACE_ARCHIVE_MANIFEST_20261215.md`。 |
| 赛道与 Vibe Lab 可追溯 | 2026-12-16 人类已锁定「最佳沉浸内容创作（Unity / Unreal OpenXR）」。鉴于工程同时使用 `SpatialAdapter 6.3.0`（`SpatialAdapterPlayerActivity` + `worldscaletype=2`），需负责人在 `12-19 09:00` 前向官方答疑确认兼容口径；`xrlite/ShotField` 公开在 `91eceb5`，`xrlite/ShotField-VibeLab-Build` 公开 API 404（未公开或未建仓），本地无 `vibelab.yaml`（`pico-release-cli-cn state` 报 `STATE_MISSING`），云端草稿状态需人类登录网页端核对。 |

## 6. 下一步优先级

1. ~~Gate 1/2 终验~~（**已完成**：SP01 PlayMode **15/15 Passed**、0 产品编译错/警告、Gate1/Gate2 PASS；已登记 CHANGELOG/activeContext）。
2. ~~提交推送 / v94 出包 / 模拟器验证~~（**已完成**：`91eceb5` + tag `submission-sp01-v94`，`main` 与 `fix/sp01-p0-loop` 同步；v94 APK 114,169,658 B / SHA-256 `48917F88…5516D`；模拟器主链路终验通过，见 `20261216_v94_emu/`）。
3. 剩余：人类执行 `07_提交包` 归位草案；路演 3 分钟成片/PPT/海报；报名表与 VibeLab 网页回填（赛道/Commit SHA）；3 条非阻塞 UX 观察项仅记录为已知风险（不出 v95）。

## 7. 最近动向

<!-- AUTO:BEGIN -->
### 2026-12-15 M1–M4 全流程打通、UI 精进、健康修复与 R1 审计收口

- **R1 赛事对标与完成度审计**：已产出 `05_验证记录/2026-12/R1_赛事对标与完成度审计_20261215.md`，逐项核对前序 AI（Codex & TRAE）交接实况与 V4.0/V4.1 规划；全库/全分支/7 worktree 实证 `CoastalLab` 命中为 0，明确以复活 SP01 观众实验室 + 多人联机 + 水岸视觉通透感作为比赛核心亮点。
- **M1 联机迁移 & 观众实验室复活**：新增 `Sp01NetworkBridge`、`Sp01NetworkPanel`、`Sp01AudienceLab`、`Sp01LabPanel`；参数化 `NetworkSession.SceneId`；完善 `LabFeatureFlags` `PlayerPrefs` 持久化；在 `Sp01GuideCard` 设置页与 `Sp01DeliverBar` 打通双入口，并补齐 `Sp01CaptureIsolation` 隔离与非 Editor 平台安全的 `ACT_FILM_REVIEW`。
- **M2 V4.1 UI 精进**：修复玻璃压锁、3D `ContactShadow` 穿帮与屋檐文字剔除、状态行偏移、交付条折行与只读检查器误导，留档 7 组 `before/after` 截图与 `DESIGN_NOTES.md`。
- **M3 & 工作区清理**：消除 `Sp01World.cs` `CS0105` 警告与触摸探针/RT 风险，恢复 `SpatialAdapterResourceData.asset`，加固 `05_*` 目录解析脚本，并将 `05_楠岃瘉璁板綍` 与 `.kwtmp` 安全归档至 `08_归档\`。
<!-- AUTO:END -->
