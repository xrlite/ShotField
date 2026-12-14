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

### 2026-12-14 三条尾巴已清 + 一键同步脚本 Sync-Repo

**一句话**：旧 `activeContext.md` 已标废弃、远端已合并分支已删、`w1-base` tag 已补推；新增 `Tools/sync/Sync-Repo.ps1`，本地与远端各一条命令完成同步。

- **仓库根 `activeContext.md`**：顶部加废弃声明，指向 `Docs/STATE.md` / `COLLAB.md` / `CLOUD_BRIEF.md`，只作历史归档保留。
- **远端分支**：已删除合并过的 `docs/state-sync-20261214-1239`。
- **tag**：`w1-base` 已推送到远端，现三个 tag（`w1-base` / `v0.1-previs` / `v0.2.0`）本地远端一致。
- **新脚本 `Tools/sync/Sync-Repo.ps1`**：`-Status` 看落后/领先/未提交；`-Pull` 走 `fetch + pull --ff-only`（分叉时报错不 reset）；`-Push -Message "..."` 走 `add -A + commit + push`。只做 git 动作，不编译不打包。UTF-8 BOM 保存。
- **实测**：用该脚本自身完成提交推送 `97e5269`，guard 绿。
- **远端仍存冗余分支**：`trae/agent-52ec3a23641d524e`、`trae/agent-6c283909a604cc2c`、`trae/agent-8b02b9f2f0e16bc0` 三条都指向 `main` 的 `34ebbf1`，属云端会话残留，可择日清理。

---

### 2026-12-14 协同协议成文：Docs/COLLAB.md

**一句话**：把「本地 ↔ 云端不是自动同步」这件事写成了协议文件，云端每轮必读，避免靠人复述规矩。

- **核心结论**：本地与云端之间没有自动通道，只有 `commit → push → PR → 合并 → pull`。不 pull 看不见云端成果，不 push 云端不知道本地改了什么。
- **三条规矩**：①本地权威、云端只提 PR；②所有权按文件划（`.cs` 两边可改但同一时间只归一方，`*.unity`/`*.mat`/`ProjectSettings`/`Packages` 只有本地）；③谁先改谁先推，避免基于旧基点开 PR。
- **每日两条命令**：开工 `git fetch` + `pull --ff-only`；收工 `commit` + `push` + `Sync-State.ps1 -Push`。
- **多副本收敛**：`ShotField` 是唯一可出包的主线副本，其余副本只做代码分支并定期 `merge origin/art/w1-hero`；主线合并不会自动传播到其他副本，这是设计不是故障。
- **落地**：`Docs/COLLAB.md` 新建；`CLOUD_BRIEF.md` 必读顺序加入 COLLAB；README 状态行同步引用。提交 `1a4b9c9`，guard 绿。
- **仍待人处理**：仓库根那份过期 `activeContext.md`（11-30）尚未标注废弃；远端已合并的 `docs/state-sync-20261214-1239` 分支待删；`w1-base` tag 仍只在本地。

---

### 2026-12-14 200 行口径更正：**参考线，不是红线**（人拍板）

**一句话**：单文件 200 行的定位由「硬性验收红线」改回「熵增参考线」——熵增无法避免、只能减少，文件拆得太碎本身也是熵，要动态平衡。CI 相应从阻断改为提示。

- **人的原话口径**：「这个当时是为了防止熵增，想以后好维护，但熵增无法避免，我们只能减少，但是文件拆的太多也不好，所以要动态平衡，不是硬性要求。」
- **改动 4 处**：`guard.yml` 的「200 行棘轮」改为「体量观察（不阻断）」并双向提示（>200 行提示确认职责是否更清楚；<80 行提示避免为凑行数碎拆）；`CLOUD_BRIEF.md`、`STATE.md` 已知债务行、`README.md` 徽章同步改口径（徽章只留 `725 scripts`，不再标 oversize）。
- **CI 误判根因（已修）**：新建分支首次 push 时 `github.event.before` 是全零，脚本回退到根提交比较，把全部 `.cs` 当作新增 → 16 个 200 行以上文件直接判 `error`。改为 `notice` 后不再阻断。
- **验证**：`Docs/STATE.md` 的 AUTO 区块由 `Tools/sync/Sync-State.ps1 -Push` 自动产出 → PR #2 → guard 双绿 → squash 合并 `bd6d145`。本地已切回 `art/w1-hero`，`dirty=0`。
- **遗留**：远端 `docs/state-sync-20261214-1239` 分支已合并，可删；`w1-base` tag 仍只在本地。
<!-- AUTO:END -->
