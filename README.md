# 镜场 ShotField

**让创作者走进自己想拍的故事。** 面向 AI 影视创作者与导演团队的 PICO 空间预演与虚拟制片工作台：支持 1:20 微缩沙盘与 1:1 片场双尺度切换、身体即摄影机运镜录制、不可篡改镜头护照与空间连续性约束、AI 剧本拆解与创作权四环保护、局域网多人同场协同，以及观众试看注意力实验室。

> **公开源码基线（v98）**：历史工作分支 `fix/sp01-p0-loop`｜唯一启用构建场景 `Assets/Scenes/SP01_Studio.unity`｜引擎与栈：`Unity 6000.6.5f1` + `PICO SpatialAdapter 6.3.0` + `OpenXR 1.18.0`（Android ARM64 + IL2CPP）｜开源协议：**AGPL-3.0**。  
> **协作文档**：开发前请先阅读 [Docs/CLOUD_BRIEF.md](Docs/CLOUD_BRIEF.md)、[Docs/COLLAB.md](Docs/COLLAB.md) 与 [Docs/STATE.md](Docs/STATE.md)。  
> **工程透明承诺**：严格区分 **Editor 已验证** / **模拟器已验证** / **pending-真机** / **未验证**。代码在库不等于设备可用，所有结论须以 `VERIFICATION.md` 与 `05_验证记录/` 实测记录为准。

[开发进展与版本沿革](#开发进展与版本沿革) · [快速开始](#快速开始) · [核心能力与模块](#核心能力与模块) · [架构与二次开发](#架构与二次开发) · [Android 构建](#android-构建) · [验证边界与三栏口径](#验证边界与三栏口径) · [许可证与来源](#许可证与来源)

![License](https://img.shields.io/badge/license-AGPL--3.0-blue) ![Unity](https://img.shields.io/badge/Unity-6000.6.5f1-blue) ![SpatialAdapter](https://img.shields.io/badge/PICO%20SpatialAdapter-6.3.0-orange) ![Target](https://img.shields.io/badge/target-Android%20ARM64%20IL2CPP-orange) ![OpenSource](https://img.shields.io/badge/PICO%20Space%20Program-2026%20Open%20Source-brightgreen)

---

## 开发进展与版本沿革

> 更新于 2026-12-26 晚。公开源码、线上发布版和内部稳定候选分开管理。V6 源码已同步至独立开发分支，但尚未合入 main，也未发布新线上版本。

| 版本 / 里程碑 | 主要更新 | 当前状态 |
| :--- | :--- | :--- |
| **v94–v98 · 参赛基线** | 完成单人空间导演主链、设备端剪辑台与深色影院玻璃风 UI；分批修复图标、布局及预览。 | `main` 保留 v98 源码基线；[v98 历史构建标签](https://github.com/xrlite/ShotField/tree/submission-sp01-v98) 不变。 |
| **0.2.1 · V5 产品基础** | 主体与资产管理、空间画布、参数化模型工具、AI 工作流与粗剪基础，完善全沉浸切换和演员走位。 | 本地发布记录显示 2026-12-20 已上线 0.2.1（v115）；[V5 独立开发分支](https://github.com/xrlite/ShotField/tree/feat/v5-021-foundation) 至 v111。 |
| **0.2.2 · V6 创作闭环** | 连接真实 Take 拍摄、回看、粗剪和交付，精简高频操作界面。 | [e0b3122](https://github.com/xrlite/ShotField/commit/e0b3122)，V6 分支已推送。 |
| **0.2.3 · V6 AI 共创** | 异步且可取消的 Harness、离线规则与模拟模型路径、监视器按需刷新、弹性剧组和角色待机。 | [95ae1b7](https://github.com/xrlite/ShotField/commit/95ae1b7)，内部包 v116；真实在线模型和多头显待实测。 |
| **0.2.4 · v117/v118/v119** | 同一镜头重拍保留历史版本，回看、选 Take、粗剪、导出及恢复遵守真实素材版本；定位并优化监视器资源生命周期与回看刷新。 | 历史内部测试包；均保留对应验证记录。 |
| **0.2.4 · v120/v121** | 回看与构图体验实验，调整预览、文字锚点及空间控件。 | 分别出现文字错位或构图棋盘格回归；非交付候选，修复纳入 v122。 |
| **0.2.4 · v122** | 修复首页/构图 UI 错位、回看棋盘格与停播重复刷新；完善回看及构图回归、真实素材保存。 | **当前内部稳定候选**：[冻结源码快照](https://github.com/xrlite/ShotField/tree/archive/v6-0.2.4-v122)，commit [1c4a3d7](https://github.com/xrlite/ShotField/commit/1c4a3d7c8dc12d0954bddddfb5b8fdb6780793de)。非正式发布。 |
| **v123/v124/v125** | 分别验证材质挂载顺序、碰撞组件生命周期、降低预览分辨率。 | 未取得预期收益，源码回退至 v122；保留实验包和负向证据。 |
| **v126** | SDK 首次同步诊断：设置页首次打开也出现资源错误；记录两次相同现象，不据此认定构图问题唯一根因。 | 本地诊断包，不采用为稳定版。 |
| **v127** | 使用 v122 同一源码递增构建号，供保留现有素材的升级兼容验收。 | PICO 模拟器已核验升级保留素材、旧 Take 选择、单段真实 MP4 导出及重启恢复，56 份历史及新增归档文件哈希一致；旧 Take 时长显示、短按暂停响应、长时回看性能待处理。未验证完整双机位粗剪或真机；非正式发布。 |

**v122 归档信息**

- 产品版本：0.2.4-sp01.122；构建号 122；APK 115,143,733 B；SHA-256 `efa65f78565fba774ee7403a60d5bcf58f32b15e1fca5cee0425054f1fd0a991`。
- [V6 独立开发分支](https://github.com/xrlite/ShotField/tree/v6/0.2.2-ux-loop) 已同步。冻结快照不随之后开发变动，已发布版本和赛事标签不变。

**近期可验证成果与下一阶段**

- Editor：核心 V6 必检 41/41、真实素材流程与 10 轮交付压测通过；12 月 26 日晚同一源码专项 PlayMode 21/21。此前全量 PlayMode 49/59，EditMode 1855/1878 通过，仍有历史或环境失败项，不能宣称全量通过。
- v122 模拟器：双演员实拍及重拍，两份历史 revision 保留；构图画面无棋盘格、回看运行段无连续资源错误，回看预览 8.67–9.18 Hz（并非头显 FPS）。构图首次仍有 69 条资源错误，启动期问题和 12.5 Hz 预览目标待处理。
- 下一阶段：在同一版本上完成双演员、双机位、多 Take、选旧版、粗剪、交付与重启恢复的完整设备端链路；完成真实在线 AI 和真机交互、眼动、多人及性能验收。当前不宣称真机完成。

**版本留存与协作约定**

- 每个阶段记录产品版本、递增构建号、源码 commit、APK SHA-256、更新内容、已验证环境与已知问题。历史构建、提交和验收记录不覆盖；内部测试包与发布包分开留存。
- 新版本经负责人确认后推送独立开发分支并创建 Draft PR；公开主线、比赛提交标签、VibeLab 线上版本保持隔离。未经确认不自动合并、强推或发布。
- 每个发布候选同步维护 README 版本表与变更说明；源代码按 commit 追溯，APK 与完整实测记录独立归档，不将包体、私密配置及凭据提交至仓库。

---

## 核心能力与模块

> 以下模块实现与工程统计对应本分支公开 v98 基线；V5/V6 新功能请参见上方版本沿革。

当前出包唯一启用场景为 **`Assets/Scenes/SP01_Studio.unity`**（`SP01/` 模块直接调用 `Core/`、`Constraints/`、`Import/`、`Export/`、`RuntimeUI/` 底层能力；旧原型场景 `SC01_Main.unity` 仅作历史与离线验证器参照，未进构建）：

| 模块 | 当前工程实现（`SP01` + 底层复用） | 验证边界 |
| :--- | :--- | :--- |
| **1. 单人空间导演主链** | `Sp01GuideCard` 引导首页（创意开始 / 空白 / 便利店示例 / 教程 / 继续创作 / 设置与声音）→ `Sp01World` / `Sp01AssetPanel` 搭景与置入 → `Sp01ToolRail` 拍摄与切换（A/B 机位 + 扩展机位）→ `Sp01TakeDirector` 轨迹录制与回放 → `Sp01EditDesk` 四卡（素材 / 实时预览 / 时间轴 / 检查器）→ `Sp01ReviewBar` / `Sp01DeliverBar` → `Sp01OnSite` 1:1 沉浸片场。 | 主链流程与 SP01 PlayMode 15/15：**Editor 已验证**；v94–v97 主链路（需 2–3 分钟输入预热）、v96–v98 设备端剪辑台（卡面 + 实拍预览 + 播放）与 v98 深色影院玻璃 UI / 双端文字防溢出：**模拟器已验证**；历史 v04–v89 部分路径亦见验证记录 |
| **2. 多人同场局域网协同** | `Sp01NetworkBridge`（跨场景常驻单例）复用 `Core/NetworkSession`（TCP 7777）与 `LanRoomDiscovery`（UDP 7778 自动扫房），并通过 `Sp01EntityRegistry.ToBase/FromBase` 保持 1:20 沙盘与 1:1 片场跨尺度坐标对齐；实现角色权限守卫（`Director` 唯一机位/护照写权、`Actor` 广播位姿，`Observer`/`Producer` 只读与场记批注，含 Host 端 `Observer` 写入拦截）；配套 `Sp01RailGfx` 世界空间面板 `Sp01NetworkPanel`。 | 底层回环与仲裁（`NetworkSessionVerifier` 13/13+6/6、`NetworkRuntimeBindingVerifier` 5/5）及 SP01 联机 PlayMode 测试：**Editor 已验证**；双头显实机 `pending-真机` |
| **3. 观众实验室与实验开关** | `Sp01AudienceLab` 复用 `RuntimeUI/AudienceLab` 算法口径，支持进入试看、10Hz 穿玻璃视线采样（无真机眼动时明确标注头向射线近似）、无碰撞体 Layer 5 空间注意力热区标牌、结构化《观众试看报告》与 JSON 落盘；配套 `Sp01LabPanel` 空间面板与 `LabFeatureFlags` `PlayerPrefs` 持久化开关。 | 面板交互、10Hz 穿玻璃采样、热区与报告 PlayMode 测试：**Editor 已验证**；真机眼动追踪：`pending-真机` |
| **4. 镜头护照与约束质检** | `ShotPassportStore` 不可变递增 revision 链、`SceneSnapshot.Clone()` 深拷贝隔离、`Sp01ShotQa` 运行时聚合 `VisibilityConstraint` / `AxisConstraint` / `FramingConstraint` 与 `ShotSubjectInFrame` 四路质检。 | 核心约束与连续性：**Editor 已验证**；设备端闭环操作：`pending-真机` |
| **5. AI 拆解、资产与导出** | `DeepSeekClient` 四格式剧本拆解（`txt` / `md` / `docx` / 文本层 `pdf`）+ **AI 创作权四环保护**（对象/机位锁定、暂停 AI、撤销 AI、需确认采纳模式）+ 外部 MCP 文件 IPC；`RuntimeGltfImporter` 运行时 GLB 导入与 `Sp01ExportBridge` 参考包 ZIP / MP4 导出（非 Editor 平台不绑 `RenderTexture`）。 | Editor 链路与 `secret_scan` 凭据隔离：**Editor 已验证**；真实大模型 MCP 自主联调与 Android 硬件编码：`未验证` / `pending-真机` |
| **6. V4.1/V4.2 云晶玻璃空间 UI** | 基于 `SpatialUiKit` 令牌、`SpatialGlass.shader` 与 `Sp01RailGfx`（Editor 云晶玻璃 / 设备端 `ModelBlock` + `Sp01NativeLabel`），统一分层透明度、`3100–3120` 渲染队列防 3D 阴影穿帮与同心圆角（`R_outer = R_inner + Padding`）；v98 新增深色影院玻璃风首页、Editor 自动缩字/Ellipsis 与设备端字号自适应（长文案防溢出）、剪辑台检查器与底栏 6 键扩容。 | Editor Play Mode 7 组前后对比（`05_验证记录/2026-12/ui_polish_before_after/`）与 v98 UI 6 图（`20261216_v98_ui_polish/`）：**Editor 已验证**；v94 主链路、v95–v97 桌面图标与设备端剪辑台、v98 深色影院 UI 与零溢出：**模拟器已验证**；v98 16:9 详情页截图包见 `06_素材/VibeLab发布素材/v98_详情页_16x9/` |

---

## 架构与二次开发

本项目采用清晰的程序集边界与扩展接口，支持社区开发者 Fork 与二次开发：

1. **程序集与单向依赖**（当前 `Assets/Scripts/` 共 **724 个脚本 / 89,721 行**，另含 `Assets/Tests/` 23 个测试脚本）：
   - `ShotField.Core`（零外部业务依赖：数据结构、护照、网络协议、AI 适配器、社区仓库接口）
   - → `ShotField.Constraints` / `ShotField.Import` / `ShotField.Export` / `ShotField.Studio` / `ShotField.Spatial`
   - → `ShotField.RuntimeUI`（通用空间工作台、网络控制器、时间轴、实验开关）
   - → `ShotField.Editor`（`includePlatforms: ["Editor"]`，门禁验证器与构建脚本）
   - `Assets/Scripts/SP01/`（137 个脚本，位于 `Assembly-CSharp`，可单向调用 `Core`/`RuntimeUI` 等程序集；严禁让 `Core` 或 `RuntimeUI` 反向引用 `SP01`）。
   - **体量口径**：单文件 **200 行是熵增参考线，不是阻断红线**——按职责内聚拆分，不为凑行数碎拆文件。
2. **核心数据保护边界**：
   - 严禁破坏 `ShotPassportStore` 不可篡改链与 `SceneSnapshot.Clone()` 深拷贝契约；`EventSystem` 与 `Packages/manifest.json` 受控维护。
3. **扩展接口**：
   - **创作资产库**：实现 [ICommunityAssetRepository.cs](Assets/Scripts/Core/Community/ICommunityAssetRepository.cs)，可在本地包体仓库与远端云库间切换。
   - **AI 与 3D 生成适配器**：位于 `Assets/Scripts/Core/Adapters/` 与 `DeepSeekClient.cs`；所有 API Key 仅在运行时从 `Application.persistentDataPath/ai_credentials.json` 或本地环境变量读取，严禁写入代码、`Assets/Resources/`、`Assets/StreamingAssets/` 或 APK。
4. **门禁与巡检脚本**：
   - 参见 [Tools/gates/README.md](Tools/gates/README.md) 与 [VERIFICATION.md](VERIFICATION.md)。

---

## 快速开始

```bash
git clone https://github.com/xrlite/ShotField.git
cd ShotField
git checkout fix/sp01-p0-loop
```

1. **环境要求**：Unity `6000.6.5f1`（需安装 Android Build Support、SDK 34+、NDK、OpenJDK 17），工程路径必须为**纯 ASCII 路径**；音频构建依赖 Python 3 + `numpy` + `scipy` + `imageio-ffmpeg`。
2. **生成内置音频母带（干净克隆构建前必做）**：构建预处理 `Sp01SoundBuild.cs` 会注入 7 首原创 `.ogg` 音频（`Atrium`、`Workprint`、`LastLight`、`Canopy`、`Open`、`Set`、`Cut`），缺失将触发 `BuildFailedException`。克隆后先在仓库根执行：
   ```powershell
   py -m pip install numpy scipy imageio-ffmpeg
   # 默认写入仓库内 Tools/GeneratedAudio/Studio_v01/（加 --ogg-only 仅输出构建所需 .ogg；
   # 若需兼容旧版 StudioSoundCatalog 路径，可加 --legacy-dir 或 --sync-legacy）
   py Tools/ComposeStudio.py --ogg-only
   ```
3. **主场景**：打开 **`Assets/Scenes/SP01_Studio.unity`** 即可进入完整 SP01 工作流。`.gitignore` 排除的本地资产（`Assets/Models/LocalGenerated/`、`TianGong*`、`Packages/com.kitwright.unity.mcp/`、`Assets/Art/SpatialMVP/*.png`、`Assets/Resources/ai_config.local.json`）均已验证无阻塞性代码或主场景硬引用，仅首次导入时会清理失去二进制目标的遗留 `.meta`（非阻塞）。
4. **运行测试与门禁**：
   - 在 Unity Test Runner（PlayMode）运行 `Sp01P0OnboardingPlayTests`、`Sp01HarnessPlayTests` 等用例（全量 PlayMode 测试后请确认重新打开 `Assets/Scenes/SP01_Studio.unity` 并恢复 `Assets/Editor/SpatialAdapterResourceData.asset*`）。
   - 凭据与工程熵巡检（仓库根含镜像目录 `Tools/gates/`；工作区权威脚本在 `04_Project/巡检/`）：
     ```powershell
     powershell -NoProfile -ExecutionPolicy Bypass -File "Tools/gates/secret_scan.ps1" -Targets resources,tracked -Strict
     powershell -NoProfile -ExecutionPolicy Bypass -File "04_Project/巡检/entropy_check.ps1" -ProjectPath "<RepoPath>"
     ```

---

## Android 构建

1. **构建前必检**：
   - 确认已生成音频 `.ogg`（见上一步 `Tools/ComposeStudio.py`）；
   - 确认 `Assets/Resources/PICOProjectSetting.asset` 中 `isEyeTracking: 1` 与 `isEyeTrackingCalibration: 1`；
   - 先执行 `secret_scan.ps1`。
2. **SP01 构建入口**（关闭占用同一工程的 GUI Unity 后执行，**不要加 `-batchmode`**，详见 [SpatialMvpBuild.cs](Assets/Scripts/Editor/SpatialMvpBuild.cs)；或于 open Editor 内调用 `BuildAndroid.BuildToPath`）：

```powershell
& "<UnityEditorPath>\Unity.exe" `
  -projectPath "<RepoPath>" `
  -executeMethod SpatialMvpBuild.BuildMvp `
  -logFile "<RepoPath>\Logs\sp01_build.log" -quit
```

- **后端与版本号**：强制 **Android ARM64 + IL2CPP + ASTC**；候选版本号从 `v95+` 严格递增（可通过 `SHOTFIELD_VERSION` / `SHOTFIELD_VERSION_CODE` 环境变量配合 `BuildAndroid.BuildToPath` 指定），禁止覆盖既有候选 APK。**历史参赛候选 `v98`**：`ShotField_SP01_b0_v98.apk`（`0.0.1-sp01.98` / 98，114,169,854 B，SHA-256 `D263B983D1CDAD2E82AEAFB103102BD4840B14CB79B862D5A36895B4DC8BD33A`，2026-12-16 21:50:25 构建，commit `5b40135` / tag `submission-sp01-v98`，label `镜场 ShotField`，包名 `com.haoyunlai.shotfield`，桌面图标 `@mipmap/ic_spatial_launcher` 无叠加，深色影院玻璃 UI + 双端文字防溢出）。历史：`v97`（114,162,114 B / `33b9b153…`，设备端剪辑台排版/预览修复，commit `52ef829` / tag `submission-sp01-v97`）、`v96`（114,159,330 B / `12c6c8fd…`，修复设备端剪辑台可点）、`v95`（114,159,642 B / `3f3c6e5a…`，仅修桌面图标）、`v94`（114,169,658 B / `48917F88…`，终验基线，commit `91eceb5` / tag `submission-sp01-v94`）。APK 属二进制产物不入库：通过 VibeLab 上传发布（`https://developer-cn.picoxr.com/vibelab/myapp`），仓库不托管 APK。
- **签名与 Keystore**：`ProjectSettings/ProjectSettings.asset` 当前使用本地 Debug Keystore（`androidUseCustomKeystore: 0`）。不同构建机的 `debug.keystore` 指纹不同；跨机覆盖安装前请先 `adb uninstall com.haoyunlai.shotfield` 或在 Player Settings 配置统一 Custom Keystore（`*.keystore`/`*.jks` 已由 `.gitignore` 排除）。构建后可用 `apksigner verify --print-certs <apk>` 核对签名指纹。
- **安全边界**：安装包内严禁打包任何 API Key 或凭据文件。

---

## 验证边界与三栏口径

- **Editor 已验证**：单人导演主链、AI 四环保护、V4.1 云晶玻璃 UI 与纯净审片模式、SP01 联机与观众实验室全部 **15/15** SP01 PlayMode 回归（`Sp01M2P0RegressionPlayTests` 7/7、`Sp01MultiplayerAndLabPlayTests` 4/4、`Sp01HarnessPlayTests` 2/2、`Sp01CoreFlowEndToEndPlayTests` 1/1、`Sp01P0OnboardingPlayTests` 1/1）、0 产品编译错误与 0 产品编译警告（`v98` 已产出：commit `5b40135` / tag `submission-sp01-v98`，SP01 PlayMode 15/15 已回归，`secret_scan` 0 命中）。
- **模拟器已验证**（PICO Emulator 6.3.0 / Swan x86_64 / PICO OS 6 / Android 16，证据 `05_验证记录/2026-12/20261216_acceptance/emu_v94|emu_v95|emu_v96|emu_v97/` 与 `20261216_v98_emu/`）：
  - v94 终验主链（首页→设置→返回→新手教程→从想法开始→雨夜末班车→开拍→停拍保存→回看暂停/恢复/退出→1:1→回沙盘→重启恢复作品；`20261216_v94_emu/`）。
  - v95–v97：桌面图标修复为拱门合成图（`@mipmap/ic_spatial_launcher`，不再叠加 SDK 默认立方体占位）并复验无重叠。
  - v96：工作台（剪辑台）设备端卡面/热区恢复显示与射线命中，开拍→停止保存（`rev001.json`，6528 帧 / 6529 轨迹点）→回看/暂停/退出→1:1→回沙盘全链路回执。
  - v97：首页→从想法开始→雨夜末班车→工作台打开（卡面排版修复、监视圈实拍预览 `[SP01STILL] push tex=640x360 id=13530 ok=True`）、点播放 `hit=Hit_Btn1 → 剪辑台：播放`；全量 logcat 123,060 行，FATAL=0，`_BaseMap` 报错 0。
  - **v98**：深色影院玻璃风首页、主展示沙盘、空间剪辑台、《雨夜末班车》与 1:1 片场模拟器复验：`Hit_idea → Hit_ideabus → 剪辑台：已打开` 全部命中，监视圈实拍预览 `push tex=640x360 id=13531 ok=True`，`v98_logcat.log` 65,091 行 FATAL=0、`_BaseMap` 报错 0，首页/沙盘九键/剪辑台检查器与底栏 6 键文字零溢出；配套 6 张 1920×1080（16:9）Vibe Lab 详情页截图包 `06_素材/VibeLab发布素材/v98_详情页_16x9/`。
  - 冷启动需约 2–3 分钟输入预热；真机手感/帧率/眼动/手势/空间音频仍为 `pending-真机`。
- **pending-真机**：双头显实机同场协同、真机眼动热图采集与校准、真实手势抓取释放、全沉浸立体首帧与高帧率实测、运行时切 Full Space、Android 硬件 MediaCodec 成片编码。
- **未验证**：真实大模型经外部 MCP 自主规划调用、真实物理断网下的在线服务行为。

---

## 许可证与来源

ShotField 团队原创**源代码**遵循 [GNU AGPL-3.0](LICENSE) 许可协议，版权归 © 2026 ShotField Team 所有（任何修改或网络服务部署均需按 AGPL-3.0 开源回馈）。  
**品牌与创作资产不随代码许可开放**：「镜场 ShotField」名称、商标、图标、宣传物料与内置场景/动作模板包保留所有权利（All Rights Reserved）。第三方依赖（PICO SpatialAdapter / XR SDK、Unity Starter Assets、Siccity GLTFUtility、Poly Haven CC0 资源）均按各自协议合法使用。
