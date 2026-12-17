# SP01 副导演共驾 v1：本地接入与验收

本轮只交付逻辑、状态契约和测试，不修改界面、场景、安装包或参赛发布。无需改动 PR #8 的 `Sp01EditDesk.cs` 或 `Sp01EditDesk.Build.cs`。

## 最小 UI 接入

在 **Unity 主线程**、当前作品加载完成后创建一个 `ShotField.SP01.Harness.Sp01DirectorCoPilotFacade(Sp01HarnessExecutor executor = null)`；默认使用 `Sp01HarnessExecutor.Shared`。让 UI 在导演拍完一条并明确发起时才读取当前场次。切换作品/重载场景后销毁旧面板控制器、新建门面；退出时取消正在生成的提案并调用 `TakeOver()`。不要在每次按按钮时重建门面，否则会丢掉本会话历史。

| 方法（精确签名） | 调用与回执 |
|---|---|
| `Task<HarnessProposalReview> ProposeAsync(string instruction, IHarnessModelAdapter online = null, CancellationToken cancellation = default)` | 默认完全离线；online 非 null 时，UI 先让用户明确允许将当前场次摘要发到配置的端点。失败不写场景。生成失败且尚无提案时，可以用同一门面改选离线重试。已生成提案后若要重做，另外创建门面并记录旧会话，保留旧会话撤销入口；不要在切作品后复用。 |
| `HarnessProposalReview Review()` | 画阶段、来源 `adapterId` 和 `steps`；`reviewVersion` 是展示依据，`baseVersion` 是下次动作的期待版本。阶段包括 Idle、ReadingScene、Proposing、ReadyForReview、PartiallyApplied、Applied、TakenOverByDirector、RolledBack、Failed。 |
| `IReadOnlyList<HarnessReceipt> Decide(ProposalChoice choice, int stepIndex = -1)` | 仅人类按钮调用。AcceptOne/SkipOne 使用零基序号，AcceptUnlocked 不使用下标。逐项展示回执，不能只看最后一项；被锁的项不写，但给 LOCKED 回执。 |
| `void TakeOver(params string[] manuallyTouchedTargetKeys)` | 打走位、调机位、摆物、重录或退出等人工动作触发。传已知触及目标的稳定实体 ID、`route:<actorId>` 或 `cam:B`；无 ID 时仍封住后续自动写入，撤销另外比对目标当前指纹。 |
| `IReadOnlyList<HarnessReceipt> Undo(bool all = false)` | 默认撤销本会话最后一笔。all 按逆序做，每笔独立回执，遇冲突/失败即停，不跨越其他会话记录。不是整个场景回档。 |

`HarnessProposalReview` 提供 phase、adapterId、projectId、reviewVersion、baseVersion、error 和 steps。每个 `ProposalStepPreview` 提供 stepIndex、tool、targetId、targetName、action、rationale、risk、before/after（`ProposalValues`，含位置、朝向、路径端点、全量可表达关键点与中文 summary）、status、`IsLocked`、lockReason 与 unavailableReason。目标尚未创建时，targetId 是目录资产 ID，实际实体 ID 从采纳回执 `EntitySummaryDto.entityId` 获取。若有跟拍目标，预览明确注明朝向仍受跟拍约束。只在可评审且未锁且没有 unavailableReason 时启用采纳按钮。专业导演模式可看提案，沿用既有禁止 AI 写入的模式规则。

`HarnessReceipt` 包含 ok、requestId、baseVersion、observedVersion、resultData（道具、路线或轨迹 DTO）和 error（code、message、retryable）。STALE 时要求重新读取/评审；LOCKED 提示锁的归属；BUSY 等停止拍摄、回看和导出后再由导演点；RECOVERY_REQUIRED 立即停写并人工核对，不自动重放。撤销回执 resultData 为中文文字。离线规则不是自然语言大模型，场景缺少适用目标时会减少提案数量。回执保留实际落位或路线、机位的回读，不能把候选值当作已落地。

## 保护边界与取舍

- 拍摄、回看、导出期间不写。逐项采纳只为当前观察版本及该项意图签一次许可，离开操作即清理；模型不签许可、不调用采纳。草案不自动写盘、不改场景、不能要求保存/质检，已有开发 MCP 不改。
- UI 采纳的路线留在场景内存，AI 机位改动走不入人工撤销栈的写法，不改原始 Take。正式保存由导演显式触发：包含路线时，本地 UI 先调用现有 `Sp01CastPath.Ensure().SaveRoutes()`，再走已有 `Sp01TakeDirector.SaveVerified()`，分别报告保存失败/部分成功；本轮不宣称这两种存档原子提交。
- 每笔撤销须属于本会话/本项目，且是全局 AI 栈顶；还需比较目标写入后的指纹以及当前锁和人工触及标记。其他目标的人工改动不自动阻断；同一目标改变或动作有依赖冲突则拒绝，不强制恢复。跨重启不持久化 AI 撤销历史。批量撤销可能部分完成，遇第一个失败即停。
- 作者可换模型，但需要调用方确认场次摘要的发送；费用、模型发布、账号配置均不在本轮。离线只使用场内摘要与规则；不会用不完整/含滚转的镜头摘要重建轨迹。道具拟落点可能受场地夹限/落地影响；路线 Diff 由同一地面投影函数计算。建议是独立选项，若前一步改变了后一步的改前值，后一步要重新确认。
- 2.0/Vibe Lab 的发布引用不由本分支工程推定。只追溯到 GitHub 上的代码基线。

## 本地验收

1. 在隔离工作树中拉取 PR 的提交，在 Unity 6000.6.5f1 的 Test Runner 中运行 PlayMode 的 `Sp01HarnessPlayTests`：
   - `Harness_ContractValidationAndSeamChecks_Pass`
   - `Harness_DirectorTakeover_FullCycle_VerifiesLocksReloadAndUndo`
   - `Harness_ProposalProtocol_DecodesOpenAIAndRejectsMalformedInputs`
   - `Harness_ProposalLogic_OfflineDiffApprovalAndUndoGuards`
   - `Harness_BusProposalReview_SingleChoice_TakeoverAndScopedUndo`
2. 最后一项在真实 SP01 主场景里搭建隔离的公交站剧本夹具，不启动首页自动建景联网流程。它用离线提案、锁、回看 BUSY、单选、跳过、同请求重放、接管后 STALE、撤销与人工同目标冲突进行检查。**实际 UI 手测**另做：打开首页“雨夜末班车”，手工录完一条到回看，退出回看后打开本地团队接入的副导演面板；分别测只采纳一路线和锁 B 机、切换回离线、拖动另一道具后撤销、同目标手改后拒绝撤销。记录实际 Diff、控制台和存档状态。在模拟器重复，不把 Editor 通称为设备验证。
3. 云端 C# 校验使用 .NET 8 的临时项目与 Unity 表面桩，对真实 Harness 源码做编译和无 Unity 的逻辑检查；不运行 Unity Test Runner、PICO 模拟器、真机或在线服务。GitHub guard 只做静态检查。
