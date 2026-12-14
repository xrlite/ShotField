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
- 引擎：Unity 6000.6.5f1 + PICO SpatialAdapter 6.3.0，强制 ARM64 + IL2CPP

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
| 单文件 ≤200 行 | **16 个文件超限**，最大 `Assets/Scripts/SP01/Sp01AssetPanel.Build.cs` 293 行。CI 采用棘轮：只许减不许增 |
| README 自述数据 | 徽章仍写「354 scripts / 0 oversize」，实际 **725 脚本 / 85,378 行 / 16 超限** |
| 门禁条目数 | 对外口径 36/36，云端审计报 34 vs 36 漂移，待冻结口径 |
| `art/w2-sandbox` | 本地有分支、远端不存在 |
| 4 个工作副本 | `Armature_*_Normal.tif` 显示被删除，疑 LFS / 稀疏检出异常 |

## 6. 下一步优先级

1. 首屏 UI 可见性（透明队列 / 空间 UI 通道）
2. 1:1 成片过曝发白
3. 真机走主验收路径

## 7. 最近动向

<!-- AUTO:BEGIN -->
> 本节由 Tools/sync/Sync-State.ps1 自动生成，来源 05_验证记录/activeContext.md 最近 3 条，勿手改。

### 2026-12-14 云端同步链路打通：仓库内有了云端可读的上下文 + CI 门禁 + 三把安全锁

**一句话**：查清云端口径漂移的根因是「仓库内 activeContext.md 停在 11-30，本地权威版在仓库外」，已补 `Docs/STATE.md` / `Docs/CLOUD_BRIEF.md` / `.github/workflows/guard.yml`，并开启 secret scanning、push protection 与 art/w1-hero 分支保护。

- **泄露排查（结论：干净）**：11 个远端分支逐分支扫描，唯一命中是 `Tools/tests/e2e/test_tier2_boundaries.py:69` 的刻意测试假串；历史无凭据文件入库；`.gitignore` 已挡 `*.key`/`*.keystore`/`.env`/`ai_config.local.json`/`ai_credentials.json`。
- **根因**：仓库是 public，且 `04_Project/ShotField` 里那份 `activeContext.md` 是 3 KB / 34 行 / 停在 2026-11-30；本地权威版是 269 KB / 1929 行 / 更新到 12-14。云端只能读到前者 → 分工方案里的 34 vs 36、354 vs 413、SDK 6.2 vs 6.3 三处漂移由此而来。
- **新增三个文件**：`Docs/STATE.md`（版本/分支/验收三栏/已知债务/下一步，每轮整体覆盖）、`Docs/CLOUD_BRIEF.md`（云端只写 `.cs`/文档，禁碰 manifest/ProjectSettings/场景/材质，禁出包）、`.github/workflows/guard.yml`（密钥扫描 + 凭据与安装包拦截 + 200 行棘轮，只查增量）。
- **安全开关**：secret_scanning=enabled、push_protection=enabled；`art/w1-hero` 已加保护（要求 PR、0 审批可自合、禁强推、禁删除）。首次 CI：run 49213382715，guard 三步全 success。
- **数据更正**：实测 725 个 `.cs` / 85,378 行 / **16 个文件超 200 行**（最大 `Sp01AssetPanel.Build.cs` 293）。README 徽章原「354 scripts | 0 oversize」失真，已改 725 / 16。
- **仍未解决**：云端 AI 依然拿不到 `05_验证记录` 实时原文，只能靠 `Docs/STATE.md` 转述；每轮发版后需人工覆盖该文件。若要全自动，下一步可加一个本地脚本「提炼 activeContext 尾部 → 覆盖 STATE.md → 提 PR」。
- **另需人查**：4 个工作副本同时显示 `Armature_*_Normal.tif` 被删除（疑 LFS/稀疏检出）；`art/w2-sandbox` 本地有、远端无；`w1-base` tag 未推送。

---

### 2026-12-14 GitHub 发布 v0.2.0（SP01 空间工作台 Demo）；本地进度已全部入库并推送

**一句话**：本地 175 个未提交改动按 5 个模块提交完毕，连同既有 9 个提交共 14 个推送到 `origin/art/w1-hero`（`a6c9788 → a3199c9`），打 `v0.2.0` tag 并建 prerelease，附件上传 `ShotField_SP01_b0_v80.apk`。

- **仓库边界（重要）**：Git 仓库根是 `F:\pico\04_Project\ShotField`，**整个 `F:\pico` 不是仓库**——`01_产品文档`/`05_验证记录`/`06_素材`/`07_提交包` 与所有 APK 都不在版本控制内。`main` 为旧版 PXR 归档代码，未动。
- **提交清单（5 个）**：`3006fbb` chore(project) 版本号 sp01.54→sp01.80 + 8 个剖视层 + 常驻 shader；`564f34d` feat(core) 世界编辑撤销接线 + 成片线性→sRGB 编码；`0e51cfe` feat(ui) TMP 图集材质丢字修复 + 玻璃令牌公开 + SpatialAdapter 资源清单；`ac7fd6e` feat(sp01) 阶段2 工作台 40 个新脚本 + PlayMode 首屏测试；`a3199c9` feat(assets) 房间白模 + 5 组 ModelBlock 预览 + 场景收口。
- **代码账目**：`git diff --cached --stat` 合计 176 文件（90 `.cs` / 58 `.meta` / 10 `.mat` / 9 `.asset` / 6 `.prefab` / 1 `.obj` / 1 `.unity` / 1 `.shader`）。提交前跑 `Tools/gates/secret_scan.ps1 -Targets tracked,resources`：**3165 文件，0 命中，PASS**。
- **产物与验收层**：附件 `ShotField_SP01_b0_v80.apk`（80,914,678 B，bundleVersion `0.0.1-sp01.80` / AndroidBundleVersionCode 80），验收层仍是 PICO Emulator，**无真机**。
- **【pending-真机 / 未验证】不因发版而改变**：首屏引导卡与 9 键工具列可见性仍未解决（v71 诊断确认 UI 材质全部落在透明队列 2800–3000，SpatialAdapter 空间相机不渲染该队列；layer 假设已在同期证伪——UI 本来就在 layer 0）；1:1 成片过曝、空间交互输入、主验收全链路仍为 `pending-真机`。
- **文档落后于代码**：本文件顶部此前停在 12-13 18:50 的 v62，而实际已出到 v80。以 Git 提交与 APK 构建号为准，本条目作为新锚点。
- **版本口径**：App 内 `bundleVersion` 仍为 `0.0.1-sp01.80`，Git Release 用 `v0.2.0`——两者尚未对齐，下一轮若要求一致，需改 PlayerSettings 后重新出包复验。
- **下一步**：①首屏 UI 可见性（透明队列 / 空间 UI 通道，需查 SpatialAdapter 官方 UI 挂载方式）→ ②1:1 过曝 → ③真机走主验收路径。**下一步动作请以用户指令为准，不要自行开新构建。**

---

### 2026-12-13 18:50 v62 已出包并模拟器验证：白屏不回归 + TMP 出字修复生效（残余 INVALID_OBJECT 待查）

**一句话**：v62 出包（`ShotField_SP01_b0_v61.apk`→复制为 `v62.apk`，80,847,298 B，18:43:30）落地两项永久修复——设备安全剖视 + TMP unlit 材质。模拟器实测：**白屏不回归、TMP 刷屏根除**。

- **改动（3 文件，已磁盘回读）**：①新建 `Sp01TmpCompat.cs`——设备端 `RuntimeInitializeOnLoadMethod(AfterSceneLoad)` 起隐藏扫描器，每 0.5s×10s 把 `TMP_Text.fontSharedMaterial` 换成 `ShotField/UIAtlasText`（unlit）并拷贝字体图集 `_MainTex`，幂等、Editor 不跑；②`Sp01Cutaway.cs` 设备端走 `LateUpdateDevice()`——观察者隐藏墙面改 `Renderer.enabled` 显隐（保留碰撞/物理），**绝不覆写 `Camera.main.cullingMask`**，1:1 全显示，Editor 路径保留原 cullingMask；③`Sp01RailGfx.Label` 末尾挂 `Sp01TmpCompat.Fix(tmp)` 覆盖动态新建标签。
- **【模拟器已验证】白屏不回归**：v62 空间截图 **2620.1 KB**（＝v61diag 内容基线 2620.2 KB，白屏为 2534 KB），与 v61diag 截图逐像素一致（同卧室 dollhouse 视角）→ 渲染正常、剖视改动未引入差异。
- **【模拟器已验证】TMP 出字修复生效**：`Expected unlit material` 从 v57–v61diag 的**持续刷屏**降为 **11 条**，且全部时间戳集中在 **18:44:58–59（启动后 7–8s）**，之后**零新增**——正是扫描器启动后换材质所致。启动瞬态残留，运行期根除。
- **【模拟器已验证】EntryPointNotFound=0**：本窗口未见 SF-AUDIT-001 的 `UpdateSpotLightComponent` 缺符号错误（Batch A 的 Spot→Point 已规避）。
- **init 正常**：`[SP01ROOT] ready`、`tool rail built items=9`、`[SP01RIG] cut A`。
- **残余（非致命、v62 之前就有）**：`SPC-shot23-Resource: Error[INVALID_OBJECT]` 持续刷屏（本窗口 1354 条；与 TMP 无关，自 Batch A 起存在）。场景照常渲染，但刷爆日志、可能对应某资源未显示。下一轮定位源头。
- **白色面板**：截图中央白色面板两版一致、纯白无字——很可能是**导演监视器里过曝发白的机位画面**（对应已知「1:1 过曝发白」），非 TMP 文字面板，待与过曝问题并查。
- **证据**：`20261213_v62_模拟器_空间截图_冷启动_v01.png`、`20261213_v62_logcat_early_v01.log`、`20261213_v62_logcat_full_v01.log`、`20261213_v62_build_log_v01.log`。
- **下一步**：定位 `SPC-shot23-Resource INVALID_OBJECT` 源头 → 查 1:1 过曝/白面板 → 设备端主验收路径仍 `pending-真机`（模拟器输入死路，只能验渲染+日志+截图）。
<!-- AUTO:END -->
