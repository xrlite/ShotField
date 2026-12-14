# 本地 ↔ 云端协同协议（COLLAB）

> 本地（Unity 工程 + 出包机）与云端 AI 之间**没有自动同步**。所有交接都靠 commit / push / PR / pull 四步。
> 本文件是双方共同遵守的协作规矩；与 `Docs/CLOUD_BRIEF.md`（权限边界）配套阅读。

## 1. 同步路径

```
云端 AI 改代码
  → 推到自己的分支（art/w1-b2、ui/w1-flow…）
  → 开 PR → guard 全绿
  → 合并进 art/w1-hero
  → 本地 git pull            ← 只有这一步之后，本地才看得到云端成果
本地改完
  → commit + push（管理员可直推，GitHub 会记一条 Bypassed rule violations）
  → 云端下一轮 git fetch     ← 只有这一步之后，云端才看得到本地成果
```

两条铁律：
- 不 `pull`，云端改了也看不见。
- 不 `push`，云端永远不知道本地改了什么。

`01_产品文档` / `05_验证记录` / `06_素材` / `07_提交包` **不在仓库内**，云端无法读取。本地 ↔ 云端的事实桥只有 `Docs/STATE.md`。

## 2. 三条协同规矩

**规矩一：本地是权威，云端是提案。**
云端只准开 PR，合不合由本地决定。场景、材质、ProjectSettings、打包这些禁区，本地独占。

**规矩二：所有权按文件划，不按人划。**
最容易出事的不是谁改错，是两边同时改同一个文件。

| 文件类型 | 归属 |
| :--- | :--- |
| `Assets/**/*.cs` | 云端可改（开 PR），本地也可改（直推）。**同一文件同一时间只归一方** |
| `*.unity` / `*.mat` / `*.prefab` | 只有本地。Unity YAML 无法可靠自动合并，冲突基本等于重做 |
| `ProjectSettings/**` / `Packages/**` | 只有本地 |
| `Docs/**` / `README.md` | 云端可改；`Docs/STATE.md` 的 AUTO 区块只有本地脚本可写 |

**规矩三：谁先改谁先推。**
- 本地正在改某个 `.cs`：先 push（WIP 分支也算），否则云端基于旧基点开 PR，合并时必冲突。
- 云端 PR 已声明在改某文件：本地先别动，等合完再改。

## 3. 本地每日操作

**开工（拉云端成果）**

```powershell
cd F:\pico\04_Project\ShotField
git fetch origin
git status -sb          # 看 behind N
git pull --ff-only
```

**收工（把本地交给云端）**

```powershell
git add -A
git commit -m "feat(sp01): ..."
git push origin art/w1-hero
powershell -File Tools\sync\Sync-State.ps1 -Push
```

`Sync-State.ps1 -Push` 不可省。不跑它，云端下一轮还用过期世界观做方案。

## 4. 冲突处理

| 场景 | 处理 |
| :--- | :--- |
| 云端 PR 与本地未推送改动冲突 | 本地先推，让云端 rebase；不要本地 `git reset` 去迎合 PR |
| 场景 / 材质冲突 | 一律以本地为准，云端撤回该文件改动。Unity 文件不做手工三方合并 |
| 口径冲突（同一事实两个说法） | 停机，开 issue 标「待裁定」，本地拍板后写回 `Docs/STATE.md` |
| 云端声称 PASS 但无证据 | 视为「未验证」，要求补证据或降级 |

## 5. 多工作副本收敛

本地现存多个工作副本（`ShotField`、`_art`、`_sandbox`、`_ui`、`_review`、`_tooling`），各在不同分支。

- **`ShotField` 是唯一可出包的主线副本**，其余副本只做代码分支。
- 副本越多，同一文件出现多版本的概率越高，而 Unity 无法自动合并。
- 其他副本定期 `git merge origin/art/w1-hero` 保持同步；用完的分支及时关闭。
- 主线合并后，其他副本不会自动更新——这是设计如此，不是故障。

## 6. 闭环节奏

云端没有 Unity，所以不能"写完就算完"。固定按这个循环：

1. 云端给**方案**：改哪些文件、为什么、预期效果、需要本地验什么。
2. 本地**编译 + 模拟器验证**，把真实结果写回 `05_验证记录/activeContext.md`。
3. 本地跑 `Sync-State.ps1 -Push`，云端拿到实测结论。
4. 云端据此推进下一件事。

这样云端产出的每一条结论都有实测背书，避免「代码存在 = 功能可用」的假象。
