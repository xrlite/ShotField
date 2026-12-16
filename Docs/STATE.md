# ShotField 云端上下文（STATE）

> 云端 AI 的开工上下文。更新时间：2026-12-14。
> 本文件由本地 `05_验证记录/activeContext.md` 提炼，每轮**整体覆盖**，不要增量追加。

## 1. 仓库边界

- Git 仓库根 = `04_Project/ShotField`（Unity 工程），**不是**整个 `F:\pico`。
- `01_产品文档` / `05_验证记录` / `06_素材` / `07_提交包` 与所有 APK **不在版本控制内**，云端看不到。
- 二进制不入库：`*.apk`、`*.keystore`、`.env`、`ai_config.local.json`、`ai_credentials.json` 已被 `.gitignore` 排除。

## 2. 分支

| 分支 | 用途 |
| :--- | :--- |
| `art/w1-hero` | **唯一主线**，受保护，必须走 PR |
| `main` | 旧版 PXR 归档代码，**只读，勿动** |
| `art/w1-b2` | 美术线（材质分层） |
| `ui/w1-flow` | UI 线（文案与模板） |
| `review/w1-thumbnails` | 回看墙 / 参考帧 |
| `tooling/qoder-skill` | 工具与 skill |
| `art/w2-sandbox` | 本地有分支，远端尚未推送 |

## 3. 当前发布

- 最新 Release：`v0.2.0`（pre-release），锚定提交 `a3199c9`
- 产物：`ShotField_SP01_b0_v80.apk`（bundleVersion `0.0.1-sp01.80` / AndroidBundleVersionCode 80）
- 引擎：Unity 6000.6.5f1 + PICO SpatialAdapter 6.3.0（`Packages/manifest.json:3`，`Packages/packages-lock.json` 同为 6.3.0 / depth 0），强制 ARM64 + IL2CPP；**6.2.0 是历史归档口径，不再对外引用**

## 4. 验收三栏（云端不得改写）

| 能力 | 状态 |
| :--- | :--- |
| 编译 0 error、冷启动初始化、白屏回归修复、TMP 设备端出字 | 模拟器已验证 |
| 首屏引导卡与 9 键工具列可见性 | 未验证（UI 材质落在透明队列 2800–3000，空间相机未渲染该队列） |
| 1:1 成片过曝发白 | 未验证（待查自发光材质 / 环境光） |
| 空间交互输入、主验收全链路 | pending-真机（模拟器输入为已知死路） |

## 5. 已知债务（可认领）

| 项 | 现状 |
| :--- | :--- |
| 文件体量 | 200 行是**参考线不是红线**。当前 16 个文件在 200 行以上（最大 `Assets/Scripts/SP01/Sp01AssetPanel.Build.cs` 293 行），属正常分布；拆分的目的是职责清晰，不是凑行数，CI 只提示不阻断 |
| README 自述数据 | 徽章仍写「354 scripts / 0 oversize」，实际 **725 脚本 / 85,378 行 / 16 超限** |
| 门禁条目数 | **已冻结 34 项**（2026-12-14）：`Tools/gates/verifiers.map.json` 实有 34 个唯一 `id`，`verify_all.ps1` 按该 map 计数即 34，逐条清单见 README「门禁条目口径」小节；对外旧口径 36/36 无仓库内可复现证据（在库唯一基线 `34 run / 33 PASS / 1 FAIL`，红项 `console_clean`），权威源 `04_Project/巡检/` 是否另有 2 项**待本地确认** |
| `art/w2-sandbox` | 本地有分支、远端不存在 |
| 4 个工作副本 | `Armature_*_Normal.tif` 显示被删除，疑 LFS / 稀疏检出异常 |

## 6. 下一步优先级

1. 首屏 UI 可见性（透明队列 / 空间 UI 通道）
2. 1:1 成片过曝发白
3. 真机走主验收路径

## 7. 最近动向

<!-- AUTO:BEGIN -->
> 本节由 Tools/sync/Sync-State.ps1 自动生成，来源 05_验证记录/activeContext.md 最近 3 条，勿手改。

### 2026-12-16 10:20 Editor 终验（DeepSeek）：首页→示例→沙盘→调机位页（九键+更多页）→返回→开拍→停止→回看 全链路真实点击通过

**一句话**：当前 HEAD `56cc01a` + 工作树（v92 基线）在 Unity 6000.6.5f1 Play Mode 用真实指针事件（KitWright 鼠标注入）整链复验通过；调机位入口（工具条「机位A/机位B」→ 调机位页九键 → 更多页）全部生效并写回相机；模拟器输入仍卡在 SPR 未命中（未验证）。

- 启动：Editor 首次启动报 `Corrupted Library Detected`（10:01 由 Shell 启动的子进程被工具回收中断导致），点 **Rebuild Library** 重建完成，10:09:33 MCP 8765 恢复；未强杀任何进程。
- **Editor 已验证**（证据 `05_验证记录/2026-12/20261216_editor_final/e01..e07.png`）：
  1. 欢迎首页 6 键渲染正常（e01）；点击「示例 · 五毛便利店」→ 沙盘（e02），日志 `[SP01] tool rail built items=9 handle=1`、`[SP01ROOT] ready stage=Stage scale=sandbox`。
  2. 沙盘工具条九键：开拍/工作台/回看/保存/机位A/机位B/建景/撤销/片场。
  3. 点「机位A」→ 进入调机位页（e03）：工具条九键变为 推近(金)/拉远/左转/右转/左移/右移/升高/降低/更多 + 收起；右侧出现监视器卡（含机位A画面）；页眉隐藏；feedback `机位A · 下方九键调机位，监视器显示它的画面`。
  4. 调机位生效（相机与日志一致）：推近 A local (0.600,0.272,-1.280)→(0.587,0.268,-1.242)；左转 yaw 341.7→346.7（+5°）；俯视 pitch 5.3→0.3（-5°）；广角 FOV 50→54；换机位 → B local (0.816,0.320,-0.688) fov=38，feedback `机位B · 在画`；复位 → `机位B · 已复位`；更多页九键 = 俯视/仰视/广角/长焦/锁主体/复位/换机位/回机位/返回 + 收起（e04）。
  5. 点「返回」→ 回到沙盘工具条原九键（e05）。
  6. 回沙盘后点「开拍」→ 录制态工具条收起只剩「停止」（e06）→ 点停止 → `StopTake ok shot=SC01-S03 rev=1 takeFrames=106`、`停止：已保存` → 点「回看」→ 审片条出现、反馈 `回看：B 3.3s / 4.5s` 递减到 0.0s 后 `回看：B 播放中`（e07）。
- **未验证 / 阻塞**：模拟器（Pico_Emulator_6_3 / emulator-5554，v92）输入仍无效：`emulator input mode controller_right→eye_hand` 往返复位后，eye_hand drag 在首页按钮归一化坐标 (0.513,0.443)/(0.557,0.466) 仅产生 `PinchInputAction right touch down/up`，无 `SELECT_ENTERED`/`[SP01] spatial channel engaged`；controller_left/right tap 连 SPR 事件都没有；日志确认 `mFocusedApp=com.haoyunlai.shotfield`、wakefulness=Awake、`input status mode=eye_hand`。结论同 09:55：卡在 SPR 空间交互层未命中 interactable，非 v92 回归。真机未验证。
- 工具坑：PowerShell 5 按 ANSI 读无 BOM 的 .ps1，脚本内不要写中文字面量（曾误建 `05_楠岃瘉璁板綍`，已整体移到 `08_归档/20261216_误建乱码目录_from_editor_script/`，截图已复制到正确证据目录）。
- 状态：Editor 未在 Play（已退出 Play Mode，0 编译）；模拟器仍运行；v92 仍为唯一候选包（未重打）。
- 下一步：① 若需设备端点击，继续查 SPR 交互层（换冷启/重置 AVD / 查 Hit pad 碰撞登记）；② 或按任务书继续其余项；真机 pending。

---## 2026-12-16 09:55 模拟器点击无效定性（DeepSeek）：非 v92 回归，卡在 SPR 交互层

**一句话**：pico-cli emulator input tap Host completed 但应用无 `[SP01IP] ctrl=`。用 12-15 曾可点击的旧包 **v09** 复测同样无事件 → 排除 v92 / Teamwork 回归；失败点在 SPR 空间交互层：眼手 pinch 到了 SPR（09:47:02 `PinchInputAction pinch=1` + `GazePinchInteractor PreProcess allow=true`），但没有 `SPR-BaseSelectInteractor: SELECT_ENTERED`（今日 logcat 缓冲区 SELECT_ENTERED=0），射线没选中任何 interactable → Unity 收不到 phase。对照成功日志（12-14 v77_tap1_logcat.log）：pinch → allow=true → `InteractionSelectLifecycle action=1` → `SELECT_ENTERED touch down Entity 1375` → `[SP01IP] ctrl=primary type=2 phase=Began id=1` → `[SP01] began id=1 type=2 hit=Hit_idea`。

- 模拟器已重启（start_emu.ps1 WMI，emulator 15804 / qemu 31372，09:41:48），**已装回 v92** 并 monkey 启动：09:54:16 `[SP01IP] devices=60`；DIAG2 `labels=156 native=100 labelReg=156 pads=106 padReg=79`。设备侧 09:54:5x 再点一次 eye_hand 仍 0 事件。
- 操作备忘：`pico-cli emulator stop` 参数是 AVD 名 `Pico_Emulator_6_3`；`pico-cli emulator start` 起的进程会随 Shell 结束被杀；旧 launcher 进程占 `emu-manual-launch.log` 会让新启动 `Out-File` 失败（结束 7284 后恢复）；降级安装被系统拒（90 < 92），需 `adb uninstall` 后装旧包。
- 旁证非主因：`SPR-ServerResourceManager ... too many resources[1000+]` 在 12-13/12-14 成功的 v78/v79/v80 日志里也有，不是点击失效的直接原因，但仍记为待清技术债。

> （已截断，完整内容见本地 activeContext.md）

---

### 2026-12-16 09:30 v92 出包与模拟器初验（TRAE：打包/设备验证）

- **基线**：Teamwork 自测 Gate1/Gate2 PASS 后的工作树（HEAD `56cc01a`，M1–M4 与 UI 精进全部未提交）。编辑器 `request_recompile` 0 错 0 告警，场景 `SP01_Studio.unity` clean（dirty=False），`SP01` 四套 PlayMode 8/8 已由 Teamwork 复测通过。
- **构建（Editor 内调度 `BuildAndroid.BuildToPath`）**：
  - 输出：`f:\pico\04_Project\ShotField\Builds\Android\ShotField_SP01_b0_v92.apk`
  - 大小 114,153,662 B；SHA-256 `93520CEE7B2ED34B27CE844D3D60653929E21A687803F696931B3AD87940B71B`
  - aapt：包名 `com.haoyunlai.shotfield`，versionName `0.0.1-sp01.92`，versionCode `92`，minSdk 29 / targetSdk 36，native-code `arm64-v8a`，label「镜场 ShotField」
  - 日志：`BUILD_RESULT[IL2CPP-ARM64]=Succeeded ERRORS=0`（09:00→09:03）
  - 构建前/后回读 `Assets/Resources/PICOProjectSetting.asset`：`isEyeTracking: 1`、`isEyeTrackingCalibration: 1`
  - 构建副作用（`ProjectSettings.asset` 版本号 90→92、`SpatialAdapterResourceData.asset*` 哈希变动）已 `git restore` 回滚；HEAD 仍 `56cc01a`
- **模拟器（Pico_Emulator_6_3，emulator-5554）**：
  - `pico-cli app install ... --replace` 成功；`monkey -p com.haoyunlai.shotfield -c android.intent.category.LAUNCHER 1` 启动成功（09:09:47），`pidof` 存活、`mFocusedApp` 为 shotfield、`dumpsys power` awake、Activity RESUMED
  - 空间截图显示欢迎首页正确渲染（主按钮「从想法开始（AI 建景）」及新建/示例/新手教程/设置/继续创作全部可见，无白屏）
  - 启动日志含 `[SP01] spatial channel ready dev=65`、`[SP01IP] devices=60 ... id=65 ... enabled=True`、`[SP01DIAG2] labels=156 native=100 labelReg=156 pads=107 padReg=80 matPending=0 sdkNotRegistered=0 sdkInvalid=0 rt=True`；09:09:47–09:09:57 另有约 1437 行 `SPC-shot23-Resource Error[INVALID_OBJECT]`
  - **输入复验未通过（未验证）**：`pico-cli emulator input tap / drag`（eye_hand 与 controller_right、多组坐标，含 2D 截图归一化 `(0.5127, 0.4429)` 及模拟器窗口坐标）Host 均返回 completed，但 guest 日志始终无 `[SP01] spatial channel engaged` / `[SP01IP] ctrl=`，前后截图无变化，应用日志自 09:10:06 起无新增行 → 模拟器输入注入未抵达应用/点击未命中
  - 因此「首页→示例/想法→沙盘→开拍→回看→1:1→导出」在 v92 模拟器上**未能复验**；证据存档 `f:\pico\05_验证记录\2026-12\20261216_v92_emu\`
  - 曾尝试用 v90 做 A/B 对照，`--downgrade` 被拒绝，未做；模拟器已停止，Unity Editor 已正常退出
- **待下一轮排查**：① v92 模拟器点击无效（是 Teamwork 改动回归还是模拟器环境/窗口焦点）；② `pads=107 / padReg=80`（27 pads 未注册）与启动 1437 条 `INVALID_OBJECT`；③ 真机未验证
- **状态**：`Builds/Android/ShotField_SP01_b0_v92.apk` 为当前最新候选包（含 Teamwork M1–M4）；模拟器仅验证到首页渲染，交互与真机 = 未验证；Editor 8/8 门禁 = 已验证

---

### 2026-12-16 08:11 M1–M4 全流程打通、联机与观众实验室复活、UI 精进、零产品告警与 Gate 1/2 终验通过

**一句话**：按 `ORIGINAL_REQUEST.md` 与 `SPEC.md` 完成 R1 赛事对标审计 → M1 SP01 多人联机迁移与观众实验室复活 → M2 V4.1 云晶玻璃与同心圆角精进 → M3 产品侧零错误/零警告与门禁加固 → M4 自动化 PlayMode 回归与乱码孪生目录安全归档；Gate 1 与 Gate 2（Reviewer + Challenger）在最终干净代码树上全部 **PASS**。

- **Gate 1 终验硬指标（2026-12-16 08:06–08:11 +08:00，Editor 已验证）**：
  - **Unity `6000.6.5f1` 编译**：**0 产品 `error CS`**、**0 产品 `warning CS`**（`Logs/Editor.log` 仅剩 `Packages/` 内既有第三方包提示，已原文留档）。
  - **PlayMode 门禁套件**（`job_id=ddbfbc8b-350a-4a49-949e-bd2d3baf22bd`，`29.77s`）：**8/8 Passed**（`Sp01MultiplayerAndLabPlayTests` 4/4 含 Host 端拦截 `Observer` 写入与面板互斥、`Sp01CoreFlowEndToEndPlayTests` 1/1、`Sp01P0OnboardingPlayTests` 1/1、`Sp01HarnessPlayTests` 2/2）。
  - **核心网络验证器**：`NetworkSessionVerifier` **PASS (13/13)** + `NetworkSceneEditVerifier` **PASS (6/6)**、`NetworkRuntimeBindingVerifier` **PASS (5/5)**；旧 `SC01` 验证器按实记为历史场景不匹配（`NetworkEntryVerifier` FAIL 7/9 于 `PalmMenu`，`Phase2IntegrationVerifier` 报 `SC01_Main` `Missing saved workbench`）。
  - **静态与工程健康**：`entropy_check.ps1` **PASS**（724 文件 / 89,005 行、0 孤儿 `.meta`、11 asmdef 单向隔离）；`secret_scan.ps1 -Targets resources,tracked -Strict` **PASS**（3,202 文件、`hitCount=0`）；`Tools/gates/` 与 `04_Project/巡检/` SHA-256 **5/5 一致**；`e2e_common.py` `DIR_05 == F:\pico\05_验证记录`。
  - **收尾洁净态**：回滚 3 项 PlayMode 自动抖动资产并复验干净，恢复 `Assets/Editor/SpatialAdapterResourceData.asset*`，`SP01_Studio.unity` 激活且 `Is Dirty: False`。
- **核心交付与文档清单**：
  - **R1 审计与文档同步**：`05_验证记录\2026-12\R1_赛事对标与完成度审计_20261215.md`（含 Codex/TRAE 逐项对照、V4.0/V4.1 与赛道 `SpatialAdapter 6.3.0` 现实对齐、`CoastalLab` 全库 0 命中结论）；同步 `04_Project\ShotField\README.md`、`04_Project\CODE_MAP.md`、`04_Project\ShotField\Docs\STATE.md`。
  - **R2 联机与实验室**：`Sp01NetworkBridge`、`Sp01NetworkPanel`、`Sp01AudienceLab`、`Sp01LabPanel`、`LabFeatureFlags` `PlayerPrefs` 持久化、`NetworkSession.SceneId` 参数化 + Host 端 `Observer` 写入拦截、`Sp01GuideCard` / `Sp01DeliverBar` 双入口、`Sp01CaptureIsolation` 隔离、非 Editor 安全 `ACT_FILM_REVIEW` 与桌面夹持提示。
  - **R3 UI 精进**：`Sp01RailGfx` 分层透明度与 `3100–3120` 渲染队列、同心圆角、双行 `Sp01DeliverBar`、互斥让位、`Sp01EditDesk` 只读诚实性；7 组前后对比截图与 `DESIGN_NOTES.md` 位于 `05_验证记录\2026-12\ui_polish_before_after\`。
  - **R5 零删除归档**：抢救保留 2 张 v89 模拟器截图至 `05_验证记录\2026-12\`，将 `05_楠岃瘉璁板綍`（21 文件）与 `.kwtmp`（0 文件）整体迁入 `08_归档\`，清单见 `05_验证记录\2026-12\WORKSPACE_ARCHIVE_MANIFEST_20261215.md`。
- **验收三栏与下一步**：
  - **Editor 已验证**：本轮 M1–M4 全部编译、PlayMode 8/8、核心网络验证器、UI 前后对比、静态门禁均已通过。
  - **模拟器已验证**：仅限前序历史包（`v89` 等）；新改动的 M1–M4 尚未重出 APK 上模拟器。
  - **pending-真机 / 未验证**：重新打 clean ARM64 IL2CPP APK 并上 PICO Emulator 复验、真机高帧率/眼动硬件/Full Space 切换、物理双头显联机、真实大模型经 MCP 自主规划调用；另需项目负责人于 12-19 09:00 前最终拍板报名赛道技术栈文字口径。
<!-- AUTO:END -->
