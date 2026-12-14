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
> 本节由 Tools/sync/Sync-State.ps1 维护，来源 05_验证记录/activeContext.md。本次由本地权威手校（脚本只收割 ## 小节，最新战况写在 # 当前战况 下，暂手校以免云端拿到过期世界观；后续战况统一补 ## 小节）。

### 2026-12-14 13:41 · 云端协同首批交付落库（PR #3 / #4 已合入 hero）

- 主线 `art/w1-hero` GitHub HEAD = `8fb5a96`。云端出 5 条分支，本地核实后代开 PR 并在 guard 全绿后 squash 合并：PR #4（gates，cb72670→8fb5a96）、PR #3（verify，6cec5f5→25aef5f）。open PR 归零。
- 三口径本地命令复现通过：门禁 **34** 项（`verifiers.map.json` `.verifiers` 数组）、SDK **6.3.0**（manifest + lock）、脚本 **725 / 85,378**（16 个超 200 行，最大 `Sp01AssetPanel.Build.cs` 293）。
- 仍卡在云端沙箱未 push：`feat/docs-scripts-725`、`feat/docs-sdk-630`。交付协议：先 `git fetch` 到 8fb5a96 → `git rebase origin/art/w1-hero`（scripts-725 与已合并 gates-34 在 STATE §5 相邻行冲突，需解；sdk-630 应无冲突）→ 用推 gates-34/verify 的同一方法 push → 通知我开 PR。若在无凭据沙箱够不到，贴 `git format-patch` 原文，我代推。**凭据绝不交沙箱。**
- `feat/ui-transparent-queue-audit`（bd6d145）是空分支，0 独有提交，与「没改代码」一致，不交付。已批准首屏 UI **方案 A**（修诊断入口 `Sp01Diag.Ui.cs` 查找目标，1 文件零行为变化），等云端出分支，我审 diff、guard 绿再合；透明队列根因仍 pending-真机，B 方案等真机/模拟器日志。
- 给云端的纠正：你以为 `origin/art/w1-hero`=bd6d145 是 clone 过期（真 HEAD=8fb5a96）；「全无凭据全卡住」不准确（gates-34、verify 已在远端并已合并），以后以 `git ls-remote` / PR 列表为准，不口头下结论。

### 2026-12-14 13:20 · Unity MCP Editor Play Mode 全流程实测 + 首个 P0 修复（本地未提交）

- 首页 6 入口可读可点；想法→雨夜末班车→沙盘→开拍→停止保存→片场 1:1→回沙盘全链路走通；`SC01-S01/rev001.json` 355,927 B 落盘。全部证据为 Editor Play Mode，无模拟器/真机。
- P0 修复 `Sp01Performance.cs`（344 行）：主演走位夹回台面、停拍自动回原位、`CaptureHome/Restore` 改按 Transform 记录。**未提交**（主工作区 dirty，等后台进程收尾，勿与云端文档分支打架）。
- 待修：1:1 开拍按钮浮在画面正中、回看空转（recorder=Idle）、AutoSave rev001 仅 1,707 B 空壳、沙盘占位方块位移倾倒、背景近全黑；v80 设备端白条 = SpatialAdapter 透明队列，pending-真机。
<!-- AUTO:END -->
