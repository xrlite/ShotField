# 镜场创作工具的接入与验收

2026-12-15 · SP01 · fix/sp01-p0-loop @ cd4592d · v89 · 设计评审用

承接 [架构初稿](../../../03_制作/镜场_Harness架构研究与接口预留_20261215_v01.md)。七个接口均关闭，未注册 MCP，未改 Unity。**先让导演独立完成一部短片，再允许 AI 尝试同样的操作。** 目前不建议把自然语言改片、生成后自动落位或端到端交付列为已验证卖点。

## 一次导演接管应该怎样发生

用一部新短片作未来验收。导演在任意空白片场放好演员，要求「在人物右前方放一把伞，让他走到伞旁，B 机用四秒推近」。助手读当前片场，用明确的演员和目录 ID 展示伞、路线和轨迹的叠加预览。左右以演员朝向为准，方向不明时先问。导演接受后把伞往左挪，锁住 B 机。助手重读应看到同一把伞的新位置，只改走位，保持 B 机不动。退出重开后逐项比对，再撤销最后一笔 AI 修改，保留手动挪伞和原始表演。**这是验收剧本，尚未执行。**

| 同一作品内切换 | 助手能主动做到哪一步 | 决定权 |
|---|---|---|
| 自动创作 | 拆剧本、排依赖、按授权读取、串起多步预览 | 导演批准明确的整批差异，变更内容后重新确认 |
| 协同创作 | 建议当前场景、演员或镜头的局部变化 | 逐项确认，可只接受一条路径 |
| 专业导演 | 默认不主动调用，经点选给出分析或预览 | 可关掉 AI，现有 UI、项目及历史独立可用 |

模式只影响谁发起建议和确认粒度。用户暂停、接管、撤回授权或切换项目时，停止派发并作废待提交许可。已确认锁、原始 Take、费用和上传限制跨模式生效。锁住的对象包含间接影响，例如锁住跟拍镜头后改变其目标路线也需分别检查。不给模型解锁权限。

## 接口与代码逐项对照

文件均相对 [Assets/Scripts/SP01](../Assets/Scripts/SP01/)。以下为静态核对结果，任何方法存在都不等于可直接暴露。

| 工具与拟定权限 | 当前入口与证据 | 接入之前必须解决 |
|---|---|---|
| scene.read · L0 已授权项目 | Sp01EntityRegistry.cs 53–127 的 All、Anchor、ToBase 和 Publish。Sp01ProjectDocument.cs 17–59 记录用户实体真实缩放及资产 | 用实时实体、路线和轨迹构造同版本投影。Publish 会推进版本且传入 Vector3.one，不能在查询中调用或由它猜尺寸。只读时也不调用保存。首版只返回道具和演员的位置及水平角、路径、机位摘要，不承诺完整材质或层级 |
| object.spawn · L2 | Sp01WorldTools.cs 174–195 的 SpawnFromCatalog 已查目录、分配 ID、摆位、登记撤销并自动保存。Sp01WorldItem.cs 18–30 的 Spawn 接受明确 user.* ID | 提取 UI 与工具共用的可撤销命令。由宿主按请求预留 user.prop.*，禁止模型选择 ID。先查目录、授权、占位关系、碰撞及目标落点。Place 会自动选位，需回显实际落点。自动写盘未拆开前禁止当作临时预览 |
| object.move · L2 | Sp01EntityRegistry.cs 58–107 的 Resolve 接受别名，ApplyBasePose 同步多视图 | 只接受唯一规范 ID，检查可编辑道具、锁、舞台范围和落地。水平角为绝对角，存在不可保留的俯仰或滚转时拒绝。回读所有关联视图及重开后的位姿 |
| actor.set_route · L2 | Sp01Performance.Routes.cs 30–53 的 SetRoute 写父节点局部坐标。Sp01CastPath.cs 34–55 的 SetEnd 依赖选择，还会切主演、改跟拍。73–119 按名字存取 cast_routes.json | 入口显式传演员 ID，不隐式切主演。基准点经 FromBase 再转 actor.parent 局部坐标，验证骨骼与地面。新记录用稳定 ID，旧名仅唯一匹配时迁移。同名、改名、晚加载和冷启动都要测。两端点插值不保证避障 |
| camera.set_trajectory · L2 | Sp01ShotRig.Edit.cs 17–42 的 ApplyTrajectory 对非 B 会写 A，默认重置播放头。Sp01ShotRig.MultiCam.cs 121–129 会根据 lookTarget 重算朝向。Sp01TakeDirector.cs 121–133 有撤销与 MarkDirty 样板 | 只接受真实存在的 A/B。检查单调时间、锁、主体丢失及朝向冲突，保留当前时间和机位。复用 Snapshot、RecordUndo、ApplyTrajectory、MarkDirty 和库同步，重新采样真实构图。已有滚转或不可无损表示的轨道先拒绝，绝不重写原始表演 |
| project.save · L3 单独确认 | Sp01TakeDirector.Save.cs 9–42 的 SaveBoth 禁录制、回看或导出中保存。先 SaveFromScene，再分别写有改动的机位和已有 actorTake。Sp01ProjectDocument.Capture 在原文档上重建实体并保留缺失导入引用 | 场景成功后机位仍可能失败。核对场景、路线、镜头、剪辑与分镜各自落盘版本。失败报 PARTIAL_SAVE，保留恢复点，禁止报整片成功。只有验证过的快照才能发 snapshotId。无改动不编造 B 机 Take |
| qa.verify · L1 临时检查 | Sp01ShotQa.cs 56、89 的 EnsureProbes、RunQa 和 Sp01TakeDirector.Frame.cs 70 的 FrameVerdict | 探针、上一镜头历史及活动机位可能有副作用。隔离并恢复后才开放。passed、failed、pending 分计，成功运行检查不代表画面合格。不能代替每次写入后的业务回读 |

### 其他能力的接入顺序

| 职责 | 复用入口 | 决策 |
|---|---|---|
| 制片、剧本、考据、分镜 | Core/AiScriptParser.Offline.cs 的 BuildOfflineContract，Sp01AiBridge.RequestProposal，Sp01Storyboard.FromProposal、Load | 优先本地提案，列出缺失设定与待考证来源，分镜写回需确认。无可核实来源时不自动认定历史事实 |
| 项目与场景 | Sp01Projects.Rename、Sp01ProjectStage.BuildIdeaSet、Core/StageDefinition、Core/UnifiedProjectState | Rename 轮换标题，BuildIdeaSet 按「山寺」「廊桥」等标题分支搭景。补稳定布景标识，测仅改标题后重开。禁止给助手开放归档、换目录和跨项目读写 |
| 建模、美术、生成 | Sp01WorldItem.Block.cs 的 UseBlock 与 MakeBlock，Sp01AssetCatalog，Sp01AiBridge.Library.cs 的 GenerateIntoLibrary，Sp01AiBridge.Materials.cs 的 AdoptGeneratedGlb | 现有体块级别与资产目录可供提案。任意网格编辑、付费生成和文件导入均不在七工具内。未来导入只接收受管资产句柄，先核验授权、比例、轴心、面数、材质与设备表现 |
| 动画、表演、双尺度 | Sp01Performance.ApplyAt，Sp01Root.EnterSandbox、EnterOneToOne、StartTake、StopTake | AI 只提交离散意图，现有确定性代码独占姿态、手部和逐帧运动。保留原始 Take 与派生版本，未经同意不读追踪记录 |
| 监看、回放、时间轴、剪辑 | Sp01MonitorFeed、Sp01TakeDirector.PlayBack、Sp01Session.SyncFromRig、Sp01Sequence.Load、Add、TrimLast、MoveLastUp | 先只读已保存片段及镜头版本。当前多项命令针对末段，序列独立保存 sequenceJson。需稳定片段 ID、修订号和撤销后再开放写入。道具、灯光与环境轨绑定另验 |
| 影片和参考交付 | Sp01ExportBridge.ExportAllDeliverables、ExportTimelineVideo、ExportSequence、ReviewLastVideo | 本地由导演触发，验实际文件可解码、时长、帧序、UI 隔离和回放。外发与发布单独授权。开发工具截图不作为作品交付 |

## 最小边界

[契约](../Tools/Harness/contract.v01.json) 使用 JSON Schema 2020-12。每个请求携带一个 intent，成功回执含 result 与 observedVersion，失败回执含 error。仅将选定工具的 arguments 子结构翻译给模型。模型不负责签发请求、许可、版本或结果。实现时分别验证请求和响应的方向，拒绝重名字段、非有限数和未知字段。名称字段只作显示文本。禁止命令行、任意路径、代码、密钥、外部 URL 或开发 MCP 透传。

1. **读取一致性**。宿主从已打开项目取得 projectId，首次读取前冻结同一时点的只读投影，实体按规范 ID 排序，每页至多 32 个，路线随本页演员，A/B 轨道随页。baseVersion 为宿主生成的 64 位十六进制版本标识，覆盖项目打开代次、实体、路线、锁、目录、轨道、Take 和剪辑的相关修订。分页间版本变化从头读取。现有 SceneRevision 不覆盖所有独立写入，不能单独用作此值。读缓存不反向写项目。
2. **参数与范围**。统一用 Sp01EntityRegistry 的沙盘基准米，Y 向上，秒和度。首版轨道使用零滚转、绝对水平角与俯仰角、垂直视场角 12–90°，首点 0 秒，严格递增。64 个关键点、600 秒、每轴 ±1000 是草案传输上限，实际范围服从片场、引用和镜头限制。超出表达范围报 UNSUPPORTED，禁止静默截短。
3. **提案与提交**。给用户展示前后差异、受影响的 ID、费用和撤销范围。提交在 Unity 现有业务线程串行执行，临提交重查授权、活动项目、基准版本、锁、依赖、取消状态和拍摄忙态。审批绑定主体、项目、操作摘要、版本、有效期及次数。参数变化重批。所有 L2 必须可逆，涉及覆盖、外发或费用一律升级并单独确认，当前接口不开放付费和外发。
4. **重试与恢复**。以主体、项目和 requestId 查询执行记录，先核权限再查重。同键同摘要只返已有回执，执行中返回 BUSY，异摘要报 KEY_CONFLICT。过期结果报 STALE。批次先记变更前快照，执行后按 ID 回读，再记录受影响版本和逆操作。失败逆序补偿，无法确认恢复时停写报 RECOVERY_REQUIRED。撤销同样比较当前版本，不覆盖后来人工修改。
5. **异步工作**。taskId 绑定计划版本、依赖、时限、预算和取消标记。依赖无环，父项失败只阻塞依赖项。排队 → 运行 → 待确认 → 提交 → 验证 → 完成。可分支到暂停、取消、超时、失败或待恢复。生成时允许占位和继续写剧本。返回时比较项目、占位 ID 和资产版本，已改动只入候选库。Sp01ProjectStage.cs 62–83 在等待提案前查空，等最多 25 秒后才布景保存，需在等待后重查并隔离迟到结果。提交中取消须先确定实际写入结果，不承诺外部任务退款。
6. **上下文和审计**。只发已授权的选集、版本、当前意图与必要差异。对话摘要可丢弃，项目始终重新读取。记录工具名、匿名请求标识、前后版本、审批引用、结果码、耗时和费用，不记密钥、原始剧本、空间扫描或追踪流。日志不能成为第二份项目状态。

## 运行时选择与依据

- 建议先用一个可替换的 ModelAdapter 和固定工作流，保留初稿 AgentRuntimeAdapter 的启动、暂停、继续、终止、事件和审批能力协商。没有暂停能力的适配器停止派发并隔离迟到结果。编剧、考据、美术、调度、摄影、剪辑和预算先以步骤划分。[Anthropic 工作流建议](https://www.anthropic.com/research/building-effective-agents)与 [Codex 平台说明](https://developers.openai.com/blog/codex-as-a-platform)支持由应用掌握业务工具与工作流。
- 桌面自动化候选为 [Codex SDK](https://developers.openai.com/codex/sdk/)，TypeScript 包的 [engines 声明](https://raw.githubusercontent.com/openai/codex/main/sdk/typescript/package.json) 为 Node ≥18。本机 node --version 为 v22.22.1。交互式宿主再评估 [Harness 设计](https://openai.com/index/unlocking-the-codex-harness/)和 [App Server](https://developers.openai.com/codex/app-server/) 的双向事件与审批。本机 codex --version 为 0.172.0，codex --help 标记 app-server 实验性，codex app-server --help 显示默认 stdio。未启动服务或开放端口。无 PICO OS 6 本地运行证据。
- [Agents API](https://developers.openai.com/api/docs/guides/agents-api/overview) 提供托管会话，当前数据驻留限美国且不支持零数据留存。[接入权限](https://developers.openai.com/api/docs/guides/agents-api/quickstart/)需核实 api.agents.read、api.agents.write 和 api.responses.write。默认不上传项目。费用按[实际模型及服务](https://developers.openai.com/api/docs/pricing/)另算。
- [DeepSeek 工具调用](https://api-docs.deepseek.com/zh-cn/guides/tool_calls/)的 strict 为 Beta，需对应端点和支持的模式子集。[JSON Output](https://api-docs.deepseek.com/zh-cn/guides/json_mode/)单独使用不能提供业务授权。适配器逐工具展开引用，转换不支持的约束后仍做完整本地验证。按[官方计费表](https://api-docs.deepseek.com/zh-cn/quick_start/pricing/)预估输入、输出及额外服务，预算不明不派费。未使用用户凭据，未测推理网络、账户权限和额度。
- 未来产品网关按 [MCP 工具规范](https://modelcontextprotocol.io/specification/latest/server/tools) 暴露经授权的工具清单、输入和结构化结果，业务错误映射到 isError。传输请求 ID 与业务幂等键独立。开发侧 KitWright 8765 不转发、不共享凭据。头显只接收窄业务命令，桌面或后端托管模型，无新增 SDK 依赖。

## 验收与排期

在工程根目录用 PowerShell 7.4+ 运行 `pwsh -NoProfile -File Tools/Harness/Test-Contract.ps1`。本机 7.6.9 通过 59 项离线检查及 13 个源码标识检查，启用工具数 0。测试数据只检查结构、回执关联、时间顺序和入口漂移。没有验证权限执行、持久化、幂等、撤销、模型服从性或真实画面。

1. **发布前**。依据 [v89 工作记录](../../../05_验证记录/activeContext.md)，模拟器已验证首页显示，坐标点击未能可靠导航。先通过正式用户入口在 Editor 和模拟器分别完成启动、空白建景、编辑、两人走位、1:1、录制、回放、保存重开与可播放交付。保留连续画面、轨迹与日志。真机输入、舒适度和编码 pending-真机。
2. **链路稳定后**。以单项目只读对照起步，确认查询不写盘、不推进修订号。验证改名重开、双尺度、晚到提案、机位保存和失败恢复。优先复用现有命令，先让 UI 与工具走同一处事务，再逐个启用写入。
3. **赛后最小验证**。经授权用一个真实模型执行开头剧本。保留脱敏的模型工具调用、前后版本、用户改动与二次读回、保存冷启动、撤销结果。追加重复提交、过期版本、锁、同名演员、取消和部分保存失败试验。仅此通过后再评估外部 MCP、并行生成和自动制作。
