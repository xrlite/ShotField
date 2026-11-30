---
name: shotfield-competition
description: Deliver and verify the ShotField Unity entry for PICO Space Program 2026. Use for this project's competition builds, PICO emulator and headset acceptance, real screenshots or video, GitHub and Vibe Lab alignment, and evidence-based release workflow improvements.
---

# 镜场 ShotField 参赛工程验证

先读工作区 `F:\pico\AGENTS.md`、工程内 `AGENTS.md` 和 `F:\pico\05_验证记录\CHANGELOG.md` 最近相关记录。工程为 `F:\pico\04_Project\ShotField`，主场景 `Assets/Scenes/SC01_Main.unity`，包名 `com.haoyunlai.shotfield`。赛事阶段、目标包和提交状态取当次用户指令与实时证据，不能从旧日志接续结论。

## 按当前任务选择工具

| 工作 | 首选和证据 |
|---|---|
| PICO 工具与 SDK | 环境有变化时读 `pico-env-doctor`，对工程根执行 `doctor`。SDK 版本读 Unity 已解析包。官方 API 查 `knowledge-query`，实际发现会话工具、激活工程选定的知识图谱、查询并恢复。配置文件或工具名只证明相应层已发现。知识库不可用时标明来源，读 SDK 实现和 PICO 官方文档。 |
| Unity 编辑、门禁与构建 | 读 `using-unity` 后按任务选 Unity CLI、KitWright 或项目自有工具。编辑器在线时先握手并回读项目、活动场景和当前编译状态，检查未提交差异。KitWright 和 Unity 官方 `unity mcp` 是不同入口，后者需验证 Unity Pipeline。批构建采用工程已有入口，避免并发打开同一工程。场景和序列化资源走 Editor API，批准路径保存后从磁盘复读。 |
| 安装、启动、输入 | 读 `pico-emulator-usage`，核 APK SHA-256、包名和版本，绑定单一设备序列号。CLI 启动后等 ADB 可用且 `sys.boot_completed=1`，安装并回读版本、前台 Activity、进程和当次运行日志。长流程开始前用 `adb logcat -v threadtime` 持续落盘，避免设备环缓冲覆盖关键输入；动作后从落盘文件回查 `[UI-INPUT]` 命中、`[UI-POINTER]` 点击和业务回调。按 `pico-app-interaction` 用已公开的语义动作。若只暴露 `SurfaceView`，改用官方模拟器手柄输入与 Codex computer-use 的视觉落点核对，或交给用户做真实捏合。通过实际界面或数据变化判定操作完成。 |
| 实跑截图、录屏与素材 | 当前帧走 `pico-cli-screenshot`，构图与录屏走 `capture-camera`。先取原始视角证据，再为分享画面选位。以台面、微缩片场或 1:1 角色为主体，留边、控制遮挡和高光。检查图像尺寸、画面新鲜度、主体完整、无调试叠层或敏感内容。相机工具能回报帧号与位姿恢复时一并核对。Codex 图片查看或 computer-use 用于视觉 QA。ImageGen 仅用于明确请求的概念或排版参考，实跑证据使用设备原片。 |
| GitHub、Vibe Lab 与交付 | 源码与私有 Gradle 构建仓库分别验证远端 SHA，确认产生 APK 的构建提交、包版本、签名、SHA-256、密钥检查与对应性。同步草稿优先用可用的发布工具或浏览器，保留用户负责的版本说明和素材。发布、审核提交和对外传输遵循当次授权。查当前赛程或物料规范时用 Codex Web 查官方规则，并标明核验日期。 |
| 持续任务、并行与协作 | 用当前任务跟进实际构建和验证，按有意义的变化汇报。独立取证可并行，场景保存、同一设备输入/录屏和 Git 写入串行。子代理仅在用户或技能允许时用于隔离的独立工作，保留一份最终判定。 |

## 验收口径

- 串起同一 APK、设备、时间、输入事件、应用回执和业务结果。已收点击与页面跳转要分别核验。手势、头手附身录制、全身追踪器关节录制走三个验收项。
- 基础门禁按任务取用 `entropy_check`、`secret_scan`、Gate2、E2E。E2E 离线覆盖不替代真实 AI、设备导出和新题材验收。用非《桌上的信》脚本验证题材切换、两种尺度、AI 设置、存三个镜头及实际导出文件。
- 交付表使用 `模拟器已验证` / `pending-真机` / `未验证`，附可打开的证据。标明实跑原始首帧与人工构图取景。真机帧率、立体显示和配件录制由真机取证。
- 尝试后发现画面差异时，先比较同版、同状态、同机位。若白色楔形随手柄落点移动、切到 1:1 仍出现，先查射线的 Line Visual、宽度曲线、手柄材质和输入模式，再判断是否另有固定几何问题。

## 用实测改进技能

结束有效实测时，记录「症状 → 可复现证据 → 已验证的改法 → 适用范围」。有证据能改变下一次工具选择时，只增改相关条目，执行前遵守工作区的清单、确认、登记流程。先重测之前失败的场景，再重测一个正常场景。主机、版本或设备特例保留在验证记录里，待复现为稳定规律再写入技能。仅凭命令返回成功、猜测或聊天里的旧结论不得更新长期工作流。
