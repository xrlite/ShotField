---
name: shotfield-spatial-production
description: ShotField/PICO/Unity 空间制作与取证路由。用于镜场工程的 Unity MCP 只读核查、单步改动、Play Mode 截图与门禁、正常关闭 Editor、PICO CLI 模拟器 capture/log/perf、真实手柄走查，以及 Android IL2CPP/ARM64 打包和三件套证据；不用于 Spatial 模式迁移、全局工具安装或仅写方案。
---

# ShotField 空间制作与取证

先读 `F:/pico/AGENTS.md`、工程 `AGENTS.md` 与 `F:/pico/05_验证记录/CHANGELOG.md` 的最近记录。默认工程是 `F:/pico/04_Project/ShotField`，主场景 `Assets/Scenes/SC01_Main.unity`，包名 `com.haoyunlai.shotfield`。本 Skill 所在工具工作树不是运行工程；不得把工具工作树当成主工程修改或构建。

## 0. 先定边界

1. 确认用户要的是「只读核查 / 单步改动 / Editor 验证 / 模拟器取证 / 真机走查 / 打包」中的哪一段，以及目标工程、设备、输出目录。
2. 涉及主工程写入、启动 Unity、启动或操作模拟器、真机输入、打包时，要求当次明确授权。只读请求不顺手触发这些动作。
3. 遵守清单、确认、登记流程。禁止删除、提交、推送；禁止手改 `.codex/config.toml`、官方 setup 管辖的 Skill/MCP/plugin 文件、`Packages/manifest.json` 与序列化资产 YAML。
4. 路径保持 ASCII。证据落 `F:/pico/05_验证记录`，二进制不进 Git；日志保留原文，凭据不进入证据。
5. 先跑静态校验，不启动任何进程：
   ```bash
   node "F:/pico/04_Project/ShotField_tooling/.qoder/skills/shotfield-spatial-production/scripts/validate.cjs" --project "F:/pico/04_Project/ShotField" --cli --json
   ```
   `FAIL` 先修复或报告；`WARN` 逐项说明。脚本不能证明 Unity 已打开、编译已通过或设备可用。

## 1. 固定路由

| 当前目标 | 走这里 | 离开条件 |
|---|---|---|
| 核查 Editor / 场景 / 配置 | §2，仅 Unity MCP 只读工具 | 项目、场景、编译、目标对象路径已回读 |
| 修改代码或场景 | §3，一次逻辑改动 | 回读一致、编译完成、相关门禁有结论 |
| 看 Play Mode 效果 | §4 | 截图可读、Console 与门禁结论已留档 |
| 部署到模拟器并取证 | §5–§6 | capture、log、perf 三件套齐备 |
| 验真实手柄体验 | §7 | 每项有实际操作与业务结果；失败不重试刷绿 |
| 出 Android 包 | §8 | IL2CPP/ARM64、包身份、APK 哈希与安装回读一致 |
| VibeLab 云打包仓库 | 按需读 §8.3 | 与本地 APK 路线分开，不混用交付物 |

### 工具链事实与禁用法

- 本机已有 `pico-cli 0.7.0`；不要写全局安装命令，不要运行 `setup`、`update`、`doctor --fix` 来「补环境」。
- 命令名和 flag 以当前 `pico-cli <family> --help` 为准；本 Skill 的命令摘要已在 0.7.0 核对，仍须执行前复查。
- Unity MCP 只证明已发现工具，不证明连到正确 Editor。先握手并回读真实项目根；KitWright 与官方 `unity-mcp` 是不同入口，不串用端点或凭据。
- 当前 Unity OpenXR 路线**不能**用 Building Blocks、Play-to-PICO 或 PDC 做实时预览。Editor 用 Play Mode；设备用 APK。
- `pico-cli interact` 只在应用发布可用语义节点/动作时使用。没有节点就停止该自动化路线，改交真实手柄或用户操作。
- `pico-cli shell input tap` / `adb tap` 只适用于明确的普通 2D Android 表面，不能驱动空间 UI、射线或手势。鼠标 = 右手柄仅限已核验的模拟器前台映射；必须先验前台与坐标归属，不能盲点。
- 模拟器手势在 Unity OpenXR 模式不可用；不要沿用旧 Spatial 手势文档开启它。真机眼动、捏合、近场交互、立体显示、90fps、VST/MR、联机和编码均保留 `pending-真机`，直到真机证据出现。

## 2. Unity MCP 只读核查

只在用户已打开正确 Editor 后执行；否则只做磁盘静态检查并报告「Editor 未验证」。

1. 发现并读取最小工具集；缺失即停止，不执行半个调用链。优先 `get_editor_state`、`get_selection`、`get_prefab_stage`、`get_build_settings`、`get_hierarchy`、`get_console_logs`、`list_packages`。
2. 把独立读取合并为一次 `batch_execute`。确认项目根、活动场景 `SC01_Main`、Play/暂停/编译/导入状态与未提交差异。
3. 对用户给出的对象名，先解析真实层级或资产路径，再记录 `instanceId`。后续用 ID 读取，不反复按名字猜。
4. 读取当前 Android 后端、架构、包名、版本、启用场景；与 §8 的构建断言对照。
5. 输出「已观测 / 未观测 / 阻塞」三部分。静态磁盘检查不写成 MCP 回读，MCP 回读不写成运行时验收。

## 3. 单步改动

1. 先写最小改动清单：目标文件、改动目的、预期前后值、验证器、回滚边界。一次只处理一个逻辑改动。
2. `.cs` 用仓库文件工具修改；`.unity`、`.prefab`、`.asset` 只用 Unity MCP / Editor API。包操作走 `pico_xr_package`，不手改清单。
3. 写前保留对象/字段原值；写后立即回读确切值。只保存当次有意修改的场景或资产。
4. 退出 Play Mode 后调用 `request_recompile`；只有它报告开始导入或编译时才调用 `wait_for_compilation(force_refresh=false)`。不要单独等待旧编译状态，也不要随后重复读 `get_compilation_errors`。
5. 域重载导致请求中断时，结果先记 `unknown`；用 `get_reload_recovery_status`、编译结果和 MCP 回读恢复，不把中断当成功。
6. 按 `Tools/gates/verifiers.map.json` 选择与改动相关的验证器；至少覆盖目标行为、`scene_single_entry`（涉及构建场景时）、`console_clean` 和受影响模块。禁止先清 Console 再声称零错误。

## 4. Play Mode 截图与门禁

1. 确认编译完成、无未解决错误，再 `enter_play_mode`。等待场景与 UI 初始化；不要用固定睡眠代替状态检查。
2. 用 `capture_editor_window` 捕获 `Game` 窗口并保存到本次证据目录；必要时补 Scene View，但两者分开标注。WorldSpace UI 未出现在 Game View 时，不伪称已截到。
3. 打开 PNG 做视觉检查：主体、尺度、遮挡、文字、射线、调试叠层与画面新鲜度。记录活动场景、Play 状态、帧/时间和截图来源。
4. 运行相关门禁并保存原始日志。判据必须是映射中的 `...=PASS`；`NO-ERROR` 只表示未观察到错误，不冒充行为通过。`NO-VERDICT` 或任何运行期 error 均失败。
5. 截图、Play Mode 和门禁只属于 Editor 证据。退出 Play Mode，回读改动并保存必要资产。

## 5. 正常关闭 Unity，再交给 CLI

1. 先退出 Play Mode，处理所有有意保存的资产；确认无遗失的当次改动。
2. 用 `execute_menu_item` 执行 `File/Exit`；出现对话框时用 `get_editor_dialog` 读取后按已确认范围处理。若菜单路径不可用，可用 Editor API `EditorApplication.Exit(0)`，随后按连接中断处理。
3. 等待对应工程 Unity 进程实际退出。禁止 `taskkill`、强杀、删除 `Temp/UnityLockfile` 或清 `Library`。
4. 复核 Unity 可能自动改写的文件并列入证据。只有进程退出后，才开始模拟器部署、启动与设备取证。

## 6. PICO CLI 模拟器 capture / log / perf

执行前读本机官方 `pico-emulator-usage`、`pico-cli-screenshot`、`capture-camera`（需要运镜时）与 `pico-app-interaction`。先 `pico-cli --version`、相关 `--help`，再检查设备。

1. 用 `pico-cli device list --format json` 绑定唯一 `DEVICE_ID`，后续每条设备命令显式传 `--device "$DEVICE_ID"`。模拟器启动权在用户；启动后等 ADB 在线且 `sys.boot_completed=1`。
2. 安装前核 APK SHA-256、包名、版本；用 `app install` 与 `app launch`，再读 `app info`、前台 Activity、进程与当次日志。`app launch` 返回不等于业务就绪。
3. 用真实手柄或已发布语义动作走流程。`interact query` 只有 `SurfaceView`、没有动作时，停止自动点击；`performed=true` 只证明受理。
4. 采集三件套：
   - **capture**：空间内容用 `capture screenshot --spatial --size 1920x1080`，核 PNG 结构并实际看图。
   - **log**：保存 `app logcat` / `log` 的原始输出；崩溃另取 crash buffer。长跑 follow 仅在用户要求时使用。
   - **perf**：保存 `perf trace` 原始 trace 与分析输出；模拟器读数不得当真机 90fps。
5. 同一次运行绑定同一 `run_id`、APK 哈希、设备、包名、输入事件、截图、日志与性能文件。命令失败保留退出码和原文，不重试成「看起来成功」。
6. 需要连续画面时用 `capture record`；需要构图时用 `camera` / `capture-camera`。不要中断他人录制。

## 7. 真实手柄走查

真机未连接时整段记 `pending-真机`，不要用模拟器或键盘代替。连接后先核型号、系统、设备 ID、APK 哈希与权限，再由操作者实际佩戴和扳动。

逐项执行 `references/evidence-and-commands.md` 的走查表：戴正与舒适、双手扳机、射线指向、 UI 点击、抓取/放置、撤销、沙盘↔1:1、机位捕获、护照保存/重进、导出、30 分钟稳定运行。每项记录动作、预期、观测、是否完成、证据与异常；「按钮收了事件」与「业务完成」分开。

同时取真机 spatial capture、log、perf。眼手/捏合若设备与模式支持则单列，不与手柄结果合并。真机相机运镜受限；移动相机前停掉自己持有的普通录制。

## 8. Android IL2CPP / ARM64 打包

### 8.1 硬断言

- 使用工程记录的 Unity 版本与 Unity 自带 Android 工具链；当前静态版本是 `6000.6.5f1`，SDK 实测线为 PICO XR 6.2.0，执行时重新读取解析包。
- Android Scripting Backend = IL2CPP（`1`）；Target Architectures = ARM64 only（`2`）；包名 = `com.haoyunlai.shotfield`；启用场景仅 `Assets/Scenes/SC01_Main.unity`。
- 禁止 Mono、ARMv7、x86/x86-64，禁止为绕过校验关闭 PICO 检查。
- 使用主工程既有 `BuildAndroid.BuildIl2Cpp` 入口；通过已授权 Editor 执行并等待 `BUILD_RESULT[IL2CPP-ARM64]=Succeeded ERRORS=0`。不得加会在构建前抢先退出的 `-quit`。
- 构建成功后正常退出 Editor，再核 APK 存在、SHA-256、包身份、版本、`lib/arm64-v8a/` 与原生库 ELF AArch64。至少存在 `libil2cpp.so`、`libunity.so`、`libmain.so`。

### 8.2 本地 APK 证据包

1. 保存构建日志、APK 路径/大小/SHA-256、源码 commit、包名、版本与设备回读。
2. 运行证据审计：
   ```bash
   node "F:/pico/04_Project/ShotField_tooling/.qoder/skills/shotfield-spatial-production/scripts/audit-evidence.cjs" --manifest "F:/pico/05_验证记录/<当次目录>/evidence.json"
   ```
   执行前替换占位路径。脚本只读，不生成证据、不安装 APK、不启动设备。
3. 安装同一个 APK，完成 §6 三件套与 §7 走查，再填验收表。Editor PASS、APK 构建成功、单张截图均不能替代设备验收。

### 8.3 VibeLab 分支

仅当用户要云打包仓库时启用。读 `F:/pico/02_技术资料/03_VibeLab导出与IL2CPP预编译规范快照.md` 全文，使用主工程 `BuildAndroid.ExportGradleProject` 与空 ASCII 导出目录。不要套用本地 APK 的「构建成功」结论，也不得手补 `gradlew`、使用 `skipIl2CppBuild` 或在验证前删中间产物。提交、交换、清理和推送均需单独授权；本 Skill 默认不执行。

## 9. 证据与结论

按 `references/evidence-and-commands.md` 的 schema 写 `evidence.json`，每行验收只能属于：

- `simulator-verified`：同版 APK 在明确模拟器上，有可读 spatial PNG、原始 log、实际输入与业务结果。
- `pending-real-device`：依赖真机传感器、光学、SoC/散热、硬件编码、多机或真实体感。
- `unverified`：无证据、命令失败、权限拒绝、超时或无法观测。

`脚本审计通过`只说明文件与声明自洽，不自动提升任何验收栏。报告始终分「模拟器已验证 / pending-真机 / 未验证」，附可打开路径与原始命令。

## 10. 资源

- `scripts/validate.cjs`：`--self-test`、`--project <path>`、`--cli`、`--json`；只读，不启动 Unity/模拟器。
- `scripts/audit-evidence.cjs`：`--self-test`、`--manifest <path>`、`--json`；只读，不写报告或产物。
- `references/evidence-and-commands.md`：0.7.0 命令配方、清单 schema、走查表、禁区与来源索引。
