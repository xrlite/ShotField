# 镜场 ShotField 0.2.1 · AI Native Harness 技术蓝图

基线为 `feat/v5-021-foundation` 的 `ad6887e`。四个新文件位于 `Assets/Scripts/SP01/V5/Architecture/`，命名空间为 `ShotField.SP01.V5.Architecture`。Skydive 和 Seed3D 3.0 在此描述协作与资产设计思路，不表示已接入同名产品或服务。

## 1. 一套项目状态，十一项职责

例如导演指着站台说“把顶棚降低一点，保留刚拍的跟镜”。系统应先定位顶棚和受保护的镜头，给出可撤回的改动，再让导演进场检查构图。下图是目标流程，现有执行路径见第 2 节。

```text
人声、指向、手动调整 → Context → Planner ↔ ModelAdapter（可离线）
                               ↓
                        ToolRegistry → Scheduler ← Takeover
                                          ↓           ↓ 暂停或接管
                                     Permission ← 重新授权
                                          ↓
        Context ← Memory ← Critic ← Observer ← Executor
                             └── 反馈给 Planner
```

`HarnessSubsystemId` 是职责索引。调度先向 Permission 查询，再由 Executor 临提交复核。实时协作从 Takeover 停止排队，分级资产替换走 Executor，混合剪辑从 Memory 取镜头引用交 Scheduler 编排。现有 `V5HarnessKernel.Shared` 复用 `Sp01HarnessExecutor` 和 `HarnessState`，继续使用项目 ID、基准版本、意图摘要、审批、回执与撤销栈。新目录不启动后台服务，不修改场景。

## 2. 现有脚本与工具地图

调用 `V5NativeHarnessRegistryBridge.GetCapabilitySummary()` 可读取 18 行。每个 `ToolRegistryDescriptor` 包含名称、风险、模块、实现或契约名、状态和是否属于 Harness。注册表只读，调用方仍需走现有校验和审批。

|范围|名称与风险|含义|
|---|---|---|
|7 项基础工具|L0 `scene.read`，L1 `qa.verify`，L2 `object.spawn`、`object.move`、`actor.set_route`、`camera.set_trajectory`，L3 `project.save`|由 HarnessToolNames.RiskOf 提供，写盘单独确认|
|4 项 V5 工具|L2 `canvas.plan`、`subject.register`、`mesh.parametric`、`timeline.autocut`|同一 RiskOf，进入 V5HarnessKernel|
|3 项已有入口|L2 `voice.command`，L3 `export.anim`、`lab.mocap_collab`|Implemented 仅指业务入口。建议风险取决于转写后的动作、文件写入和联机外发，遇更高风险按实际动作升级|
|4 项契约|L2 `skydive.interrupt`、`asset.upgrade_tier`，L1 `critic.spatial_audit`、`render.hybrid_plan`|OutlineOnly。空间审查仅有目录项，混合计划只读。外发、付费须另行确认|

后 7 项的风险是规划值，未加入 `HarnessToolNames.IsKnown`。Planned 留给长期研究。下表按脚本主职责归类，省略 .cs。**已验证**只指历史记录中的指定 Editor 路径。**待复验**指已有实现、设备效果未确认，也不推断单文件测试覆盖。依据为工作区 activeContext §2.1、§4 和施工令 v02 执行回执，未重跑测试。

|目录 / 脚本|主模块|工具、调用点或输出|状态|
|---|---|---|---|
|Harness / HarnessTypes|ToolRegistry|11 个名称、RiskOf、请求与回执|待复验|
|Harness / HarnessValidator|Permission|规范 ID、参数范围与意图摘要|待复验|
|Harness / HarnessState|Memory|实体与机位锁、版本、审批、日志、单步撤销|待复验|
|Harness / HarnessModelAdapter|ModelAdapter|IHarnessModelAdapter.ProposeAsync 与工作流|待复验|
|Harness / Sp01HarnessExecutor|Executor|基础请求分发、锁与审批门禁|待复验|
|Harness / Sp01HarnessExecutor.Helpers|Context|scene.read 路线与轨迹摘要、目录解析|待复验|
|Harness / Sp01HarnessExecutor.Tools|Executor|7 个 Run 方法，含 project.save 和 qa.verify|待复验|
|Harness / Sp01HarnessDevBridge|Permission|ApproveLatest，限 UNITY_EDITOR|已实现，仅开发机|
|Harness / Sp01HarnessTakeoverSuite|Takeover|合同检查、导演接管演练|已实现，本轮未运行|
|V5 / V5HarnessKernel|Scheduler|RunOneSentenceAsync、四工具分发、共享撤销|待复验|
|V5 / V5OfflinePlanner|Planner|BuildSteps 生成本地四工具提案|待复验|
|V5 / V5CanvasGraph|Context|canvas.plan 节点、锚点与依赖关系|待复验|
|V5 / V5SubjectVault|Memory|subject.register、共享库、引用与锁|待复验|
|V5 / V5ParametricMeshCore|Executor|mesh.parametric 几何构造、吸附|待复验|
|V5 / V5ParametricEntity|Executor|网格宿主、PlaceAtBase、Rebuild|待复验|
|V5 / V5AutoCutEngine|Planner|timeline.autocut 生成 RoughCutTimelineDto|待复验|
|V5 / V5TimelineAutoCutPanel|Takeover|粗剪后人工修剪、锁片与交接|待复验|
|V5 / V5TargetedRetakeFlow|Critic|影响清单、重拍预览、确认或取消|待复验|
|V5 / V5ProductExperience|Takeover|双布局、清场与恢复|已验证，Editor 清场恢复|
|V5 / V5StudioShellBridge|Scheduler|Route、浮层互斥、RunAiOneSentence|待复验|
|V5 / V5SpatialKit|Observer|共用按钮、标签、材质图元|待复验|
|V5 / V5SpatialCanvasArc|Observer|画布卡片与沙盘锚点展示|待复验|
|V5 / V5SpatialLine|Observer|实体块或面片呈现节点连线|待复验|
|V5 / V5ObjectInspectorCard|Takeover|绑定实体，手调参数与色板|待复验|
|V5 / V5WristMenuAndViewpoint|Context|腕部入口、机位选择与视场角|待复验|
|V5 / V5ModelSlots|ModelAdapter|三轨配置、BuildAdapter、视点参考|待复验|
|V5 / V5ModelConfigPanel|ModelAdapter|模型选择和配置界面|待复验|
|V5 / V5VoiceDirector|Takeover|voice.command 的 ExecuteTranscript|已验证，Editor 文本与撤销|
|V5 / V5LabEntrances|Observer|lab.mocap_collab 的 Probe 与实验入口|已验证，仅 Editor 探针|

表外的 `Sp01AnimClipExporter` 已有 Editor 曲线回读与采样记录。历史 v100 模拟器首页和 v101 模板进入日志不能证明本轮运行效果。v101 模板进入后曾停帧，画布、配色与连续点击仍待复验。四个 Architecture 文件均为**骨架**，沉浸式出片属**长期研究**。

## 3. 创作模式与开放接口

`V5NativeHarnessContracts.cs` 中的 `V5CreationMapping` 只做映射。切换时保留项目、镜头、锁、历史和手动操作，不自动改写用户偏好。

|CreationAutonomyMode|V5UxMode / HarnessMode|导演的选择|
|---|---|---|
|AutoCreate|Beginner / Auto|无 Key 也可从一句话生成画布、主体、参数模型和粗剪草案，再手摆片场|
|AiCoCreate|沿用当前布局 / Assist|逐步看提案、指向纠正、保留已满意的镜头|
|ProDirector|Pro / Director|自己扛机、演戏和剪辑，按需咨询。现有 Director 拦截代理 L2、L3 写入|

`IOpenProvider<TRequest,TResult>` 接受可取消请求并返回提案。Text、Model3D、Image 映射到 `V5ModelSlots` 的 llm、3d、image。Speech 和 Video 返回空映射，禁止误落到默认文本轨。三轨可配置不等于每个服务都能生成。缺凭据或离线时保留 V5OfflinePlanner、参数建模、文字指令和手动流程。密钥不进计划、日志、护照或仓库。未经同意不上传素材。

## 4. 围桌协作、语音和空间指向

`V5SkydiveSessionOutline.cs` 定义 `ISkydiveDirectorSession` 与 `SkydiveLiveState`。Director 对应现有主机导演，ActorPerformer 对应 Actor，Reviewer 默认对应 Observer。CameraOperator 暂无独立网络角色，须先获机位委派。保留现有 Producer 批注身份。角色映射本身不授予控制权。

1. 在 Idle → ListeningOrIntent 时，按同一时钟绑定 CreatorIntent 和 GazePointerTargetContext。优先使用 Sp01PointerInput 命中，参考 Sp01AudienceLab 采样。头向代理须标识为 HeadRayProxy。只有有效眼动样本可标 EyeSample。目标有歧义、过期或版本变化就暂停询问。
2. Planning → ExecutingStep → CriticChecking 每步重读回执。语音沿用 V5VoiceDirector，保留文字降级。模型只提议，Unity 负责坐标、碰撞、骨骼和渲染。指向“这里”时冻结发言当刻的目标，避免转头后误改。
3. 由 Sp01NetworkBridge 关联真实身份与批注。CreatorOwnershipScope 以项目、资源类型、稳定 ID 标识锁，校验持有人和版本。人和 AI 使用独立身份并共用主机裁决。先查实体、跟拍、机位、节点和主体锁，镜头与表演的跨端归属仍待实现。锁冲突时连导演也须先协商释放。
4. InterruptAndAmend 在步骤边界进入 WaitingHumanOrPaused，废弃旧提案与审批。LockCurrentOutcome 保护成果，TakeOver 转 TakenOver。后台只继续规划。现有 RunOneSentenceAsync 允许省略审批回调，接入共创时须显式提供回调，不能把默认放行当做人类确认。
5. RollbackLastAiBatch 只处理同批 AI 写入，逐项核对摘要后逆序撤回，全部成功才记 Undone。若插入人工修改则停下列出冲突。已有 UndoLastStep 不保证批次原子性。

PICO 运行时须按权限、设备和实际采样区分麦克风、XR 手部与眼动可用性。已有探针，尚未接通本会话的连续样本。CLI、Unity MCP 和开发桥仅供开发机使用。真机拾音、眼动、手指驱动和双头显同步均为 pending-真机。

## 5. 渐进资产与混合生产

`V5ProgressiveAssetAndHybridExport.cs` 的 ProgressiveAssetDescriptor 让 Whitebox、LowPoly、HighRes 共享实体 ID。先查 V5SubjectVault，再做参数化建模，缺失时按需生成，只给焦点镜头精修。IProgressiveAssetSlot.UpgradeTierPreservePose 只替换表现层。提交前后比对世界位置、旋转、缩放、动画绑定、机位引用和创作历史。锁定、版本过期或绑定不兼容时保留原资产。

|HybridRenderPath|输入与输出|当前边界|
|---|---|---|
|Deterministic3D|Sp01ExportBridge 交接参考图、ShotPassport、说明和可用的白模视频，Sp01AnimClipExporter 输出 .anim|已有本地导出。ExportTimelineVideo 依赖录制器，设备硬件编码未验证|
|AiVideoGen|按 shotId 与 takeId 关联白模运镜、参考图和交接文本，回填 generatedVideoRef|仅外部视频槽位，未提交任务，不假定服务能直接解析护照|
|MixedTimeline|按起点、时长排列两类镜头，对齐原粗剪，保留三维替代片段|IHybridProductionPipeline.TryPlan 仅约定校验，不执行合成|
|Immersive180Or360|未来研究投影、立体一致性与舒适度|保留枚举，当前计划应拒绝|

HybridClipPlanDto 只传引用。混合是时间线层的选择，每个片段仍指定单一来源。缺失素材时提示重选或回到三维原镜头，不能把计划生成当成成片完成。

## 6. 六个月最小实验路线

以 0.2.1 为开发线，保留已上线 0.2.0 和提交标签。下列都是后续验收条件，本轮不运行。

|阶段|最小实验|通过条件|
|---|---|---|
|第 1 月|对照注册表与原协议，复查模板停帧|11 个工具名和风险一致，目录项不能越权执行。应用日志和连续画面分别证明命中与显影|
|第 2 月|离线指向顶棚，执行中插话改高度|旧提案失效，错误目标零写入，能保留人工跟镜|
|第 3 月|导演锁镜、演员改表演、审片者批注、摄影师申请机位|主机拒绝冲突和过期版本，断线重连能重获锁快照。双头显单独取证|
|第 4 月|同一白模升低模再精修，模拟绑定失败|定位与关联保持一致，失败后原镜头仍可回放|
|第 5 月|三维镜头与本地占位视频混剪|时间码、镜头 ID 和回退素材一致，不产生外发费用|
|第 6 月|验证空间审查、批次撤销与人工接管|审查可解释，人工改动不丢失。分别记录 Editor、模拟器、真机证据，再决定是否接入外部视频|
