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

### 2026-12-14 门禁收口：guard 设为合并必过、缺失 .tif 已恢复、STATE 同步脚本落地

**一句话**：`art/w1-hero` 的合并现在必须过 `guard` 检查（管理员可豁免直推）；4 个工作副本缺失的 3 个 `Armature_*_Normal.tif` 已恢复；新增 `Tools/sync/Sync-State.ps1` 把本地 activeContext 自动同步进 `Docs/STATE.md`。

- **分支保护完整口径**：要求 PR、`guard` 必过、0 审批可自合、禁强推、禁删除；`enforce_admins=false` 所以管理员仍可直推（实测推送时 GitHub 回显 `Bypassed rule violations`）。
- **`.tif` 异常定性**：不是 LFS（无 `.gitattributes`，`check-attr filter` = unspecified）。主工作副本 `ShotField` 三个文件在；`ShotField_art` / `_review` / `_tooling` / `_ui` 四个副本磁盘上确实没有。已用 `git checkout --` 全部恢复，四副本 `dirty=0`。
- **`art/w2-sandbox`**：无 upstream，且相对 `origin/art/w1-hero` **没有独有提交**（ahead=0），内容已包含在主线，无需推送。
- **`w1-base` tag**：仅本地存在，远端没有；`v0.1-previs` 与 `v0.2.0` 远端都在。
- **同步脚本**：`Tools/sync/Sync-State.ps1` 从 `05_验证记录/activeContext.md` 取最近 N 条（默认 3，每条截 24 行），只覆盖 `Docs/STATE.md` 的 `AUTO:BEGIN/END` 区块，不碰手写部分；`-Push` 会建 `docs/state-sync-时间戳` 分支、提交、推送并打印 PR 链接。文件以 UTF-8 BOM 保存，规避 PowerShell 5.1 的 ANSI 解析乱码。
- **仍未验证**：脚本的 `-Push` 分支链路当时尚未实测（下一段即为实测记录）。

---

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
<!-- AUTO:END -->
