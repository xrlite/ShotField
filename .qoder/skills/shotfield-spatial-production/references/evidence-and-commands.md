# ShotField 命令、证据 schema 与走查表

本文件按需加载。命令基于本机 `pico-cli 0.7.0` help 核对；执行前仍运行对应 `--help`。所有 `<...>` 都是模板占位符，必须替换为当次实际值，不得带着占位符执行。

## 1. 来源优先级与已知冲突

1. 当次用户授权与 `F:/pico/AGENTS.md` 决定能否写入、启动、删除或提交。
2. 当前 CLI help、实际 Editor/设备回读和当次原始证据决定「现在能否执行」。
3. `02_技术资料` 官方快照、主工程既有构建入口与门禁映射决定接口和断言。
4. `工具链接通与模拟器操作手册_20261127.md` 提供本机操作证据；`PQ顾问_PICO官方工具链指导手册_20261127.md` 提供取证纪律。

明确采用后者 2026-11-27 的实测：`pico-cli 0.7.0` 已全局安装并在 PATH。不要沿用旧手册的「CLI 缺失」结论，也不要再执行全局安装。

旧 PQ 手册描述的是 Spatial 眼手/捏合路线；本工程 Unity OpenXR 路线不适用。当前实证是 Unity OpenXR 模拟器不支持手势追踪，应用启动后进入右手柄追踪模式。不得用 Building Blocks、Play-to-PICO 或 PDC 尝试绕过。

## 2. 只读预检

```bash
pico-cli --version
pico-cli device --help
pico-cli app --help
pico-cli capture screenshot --help
pico-cli log --help
pico-cli perf trace --help
```

只检查已连接目标，不启动模拟器：

```bash
pico-cli device list --format json
```

选择唯一目标并固定：

```bash
DEVICE_ID='<device-list-returned-id>'
PKG='com.haoyunlai.shotfield'
```

后续每条设备命令显式带 `--device "$DEVICE_ID"`。若用户启动模拟器：

```bash
pico-cli emulator list --managed-only --format json
pico-cli emulator start --avd '<list-returned-avd>' --format json
pico-cli shell getprop sys.boot_completed --device "$DEVICE_ID"
```

`sys.boot_completed` 必须为 `1`。本机历史 AVD 为 `Pico_ShotField_G0`，但每次以 list 返回值为准。不要清锁、删 AVD 或反复启动；失败保留原文。

## 3. Editor 内构建与退出

### 3.1 静态门禁

```bash
node 'F:/pico/04_Project/ShotField_tooling/.qoder/skills/shotfield-spatial-production/scripts/validate.cjs' --project 'F:/pico/04_Project/ShotField' --cli --json
```

### 3.2 构建

主工程权威入口是 `Assets/Scripts/Editor/BuildAndroid.cs` 的 `BuildAndroid.BuildIl2Cpp`。它设置 IL2CPP、ARM64、包名、主场景，并支持 `SHOTFIELD_OUT_APK` 与 `SHOTFIELD_VERSION`。

在用户已授权且正确 Editor 已打开时：

1. 退出 Play Mode，完成编译，读取未提交差异。
2. 通过可用 Editor 自动化入口调用 `BuildAndroid.BuildIl2Cpp`，保持请求存活直到构建返回。不要同时启动第二个 Unity 进程。
3. 等待并读取 `BUILD_RESULT[IL2CPP-ARM64]=Succeeded ERRORS=0` 与 APK 路径。请求超时或连接中断时结果记 `unknown`，先查进程和日志，不重复构建。
4. 不要使用会在 executeMethod 前抢先退出的 `-quit`。该入口成功分支不主动退出 Editor，因此构建后仍须执行正常退出流程。

Unity MCP 的通用 `build` 不是该入口的替代品；除非用户明确改用通用构建，否则不绕过项目自己的场景与包身份设置。

### 3.3 正常退出

1. 退出 Play Mode，保存当次有意修改的场景/资产。
2. `execute_menu_item` → `File/Exit`。如有对话框，先 `get_editor_dialog`，只处理已确认范围。
3. 等对应工程 Unity 进程实际消失。禁止 taskkill、强杀、删 lockfile 或清 Library。
4. 复核 `Assets/`、`Packages/`、`ProjectSettings/` 的差异，区分人工修改与 Unity 自动改写。

## 4. 安装与运行身份

先由构建日志和文件取得 APK 路径、SHA-256，再安装：

```bash
pico-cli app install '<absolute-apk-path>' --device "$DEVICE_ID" --replace
pico-cli app launch com.haoyunlai.shotfield --device "$DEVICE_ID"
pico-cli app info com.haoyunlai.shotfield --device "$DEVICE_ID" --format json
```

`--replace` 会覆盖同包名安装，须在授权范围内。`app launch` 只表示启动命令完成；继续核前台 Activity、进程、画面与业务就绪。版本不一致时停止，不默默安装旧包。

## 5. 空间输入路线

先尝试已发布的语义能力：

```bash
pico-cli interact query --package "$PKG" --device "$DEVICE_ID" --compact --format json
```

- 只有 `Game view / SurfaceView`、没有动作：当前应用没有可操作的语义契约，停止 `interact act/route`。
- 有明确已发布动作：按 `pico-app-interaction` 的最小操作执行，保存 `actionReceipt`、`operationId`、错误与退出码，再观察业务结果。
- `performed=true` 只是受理，不是业务完成；不猜坐标、不复用过期 node、不发明动作。
- 模拟器鼠标 = 右手柄仅在窗口前台、未最小化、映射已核验时使用。优先用主工程 `Tools/emu_press.py` 的安全校验；它仍不是空间 UI 的通用自动化方案。
- 禁止 `pico-cli shell input tap x y` / `adb tap` 驱动 WorldSpace UI、射线或手势。普通 2D Android 表面也不得在未确认缓冲层时盲点。

## 6. 三件套：capture / log / perf

为每次运行建独立 ASCII `run_id` 与证据目录。目录可位于 `F:/pico/05_验证记录/2026-11/<run_id>/`。使用唯一文件名，`--replace` 仅在明确允许覆盖时使用。

### 6.1 capture

```bash
pico-cli capture screenshot --device "$DEVICE_ID" --spatial --size 1920x1080 --out '<absolute-png-path>' --format json
```

核验顺序：路径存在 → PNG 签名/CRC/IDAT 可读 → 尺寸 → 实际打开看图 → 记录设备类型、设备 ID、mode、尺寸、时间。纯灰、旧帧、系统桌面、Scene View 或 Play Mode 图都不能冒充本次设备空间截图。

连续证据：

```bash
pico-cli capture record --device "$DEVICE_ID" --out '<absolute-mp4-path>' --time 30 --format json
```

需要指定视角时先读官方 `capture-camera`，不要临时编相机 JSON。模拟器才支持录制中移动相机；真机先停自己持有的普通录制。

### 6.2 log

```bash
pico-cli app logcat --package "$PKG" --device "$DEVICE_ID" --lines 300 --out-format threadtime
pico-cli log --device "$DEVICE_ID" --buffer crash --lines 200 --out-format threadtime
```

需要持续日志时，仅在用户明确要求后使用 `--follow --out '<absolute-log-path>'`。不运行 `--clear`，不把日志片段改写成「摘要原文」。保存命令、退出码、设备、包名、PID 与时间范围；凭据脱敏，不伪造缺失行。

### 6.3 perf

先检查本机实际能力，不自动安装依赖：

```bash
pico-cli perf doctor check
pico-cli perf trace record --device "$DEVICE_ID" --package "$PKG" --duration 60 --output '<absolute-trace-path>'
pico-cli perf trace load '<absolute-trace-path>'
```

保存 load 返回的 `SESSION_ID`：

```bash
pico-cli perf trace analysis frame.appOverview --session "$SESSION_ID" --package "$PKG" --fps 90 --table-format
pico-cli perf trace analysis frame.appjanks --session "$SESSION_ID" --package "$PKG" --fps 90 --table-format
```

先运行子命令 `--help` 核对参数。分析必须来自同一 trace；模拟器 FPS 不等于真机 90fps，Perfetto trace 存在也不等于性能达标。没有 perf 依赖时记 `未验证`，不自动 `install --all`。

## 7. evidence.json schema

脚本只读校验，不生成清单。用 Write 新建；路径相对清单目录解析，且必须位于 `workspace_root` 内。所有文件先实际产生，再登记。`sha256` 可省略由脚本计算；一旦填写必须完全一致。

| 字段 | 要求 |
|---|---|
| `schema` | 数字 `1` |
| `run_id` | ASCII 字母、数字、`.`、`_`、`-`，3–81 字符 |
| `workspace_root` | 当次工作区根，通常 `F:/pico` |
| `project_root` | 主工程绝对路径或相对清单目录路径 |
| `source_commit` | 实际构建源码的 7–40 位 commit |
| `package_id` | `com.haoyunlai.shotfield` |
| `device` | `{ "type": "emulator" 或 "real-device", "id": "实际ID" }` |
| `apk` | `{ "path": "...", "sha256": "..." }` |
| `screenshots` | `{ "path", "sha256", "mode": "spatial"/"flat"/"window"/"play-mode"/"scene-view", "width", "height" }[]` |
| `logs` | `{ "path", "sha256", "kind": "build"/"runtime"/"crash" }[]` |
| `performance` | `{ "path", "sha256", "source": "pico-cli-perf"/"unity-profiler"/"other" }[]` |
| `controller_walkthrough` | 见下表对象数组 |
| `acceptance` | 三栏验收数组，见下 |

走查项：

```json
{
  "id": "controller-capture",
  "action": "实际按下的手柄动作",
  "expected": "预期业务结果",
  "observed": "实际观测，不写想象",
  "status": "pass",
  "acceptance_ids": ["v-capture"],
  "evidence": ["screenshot.png", "runtime.log"]
}
```

`status` 只能为 `pass` / `fail` / `blocked`。`pass` 必须有证据文件；失败和阻塞保留观测，不删除。`acceptance_ids` 把真实走查绑定到对应验收项。

验收项：

```json
{
  "id": "v-capture",
  "item": "右手柄扳机捕获当前机位",
  "bucket": "simulator-verified",
  "evidence": ["screenshot.png", "runtime.log"],
  "reason": "仅 pending-real-device 或 unverified 时说明原因"
}
```

脚本强制：

- 三件套必须有 spatial PNG、runtime/crash log、`.perfetto-trace` 格式的 `pico-cli-perf` 文件，另必须有 build log。
- `simulator-verified` 必须来自 emulator，有绑定到该验收项的 `pass` 走查；Editor 图不替代设备 capture。
- 90fps、立体、眼动、手势、捏合、近场、VST/MR、联机、硬件编码等不得进入模拟器已验证栏。
- `pending-real-device` 必须写原因；`unverified` 不因命令返回成功而升级。
- 所有引用必须指向已登记的实际文件；路径逃逸、符号链接逃逸、敏感文件名、占位符一律失败。

脚本能核 ZIP/ELF ABI、PNG 结构、尺寸、文件大小、SHA-256、声明一致性和三栏规则；不能核 APK 签名、二进制 AndroidManifest 包名、视觉内容、运行结果或性能是否达标。这些必须由设备/工具回读和人工检查补齐。

## 8. 真实手柄走查表

真机缺席时整表 `pending-真机`。真机执行时逐行填写，不合并眼手与手柄。

| ID | 实际操作 | 通过现象 | 证据 |
|---|---|---|---|
| H01 | 戴正头显，站立读取欢迎页 | 文本可读、无持续遮挡、无立即眩晕 | spatial PNG + 操作者记录 |
| H02 | 双手分别按扳机、握持、松开 | 无漂移、无错手、无卡键/连发 | log + 走查记录 |
| H03 | 移动右手射线并悬停目标 | 射线方向与落点一致，UI 有明确反馈 | 悬停前后 PNG + log |
| H04 | 射线点击一个空间按钮 | 按钮状态变化与页面/业务跳转均出现 | PNG + 业务数据 |
| H05 | 抓取、移动、放置一个道具 | 只移动目标，松手稳定，无穿透 | 操作前/后 PNG |
| H06 | 撤销上一步放置 | 道具回到移动前位姿，其他对象不变 | PNG + 状态回读 |
| H07 | 沙盘与 1:1 各往返一次 | 尺度、头部高度、UI、射线均正确，无黑帧 | 两尺度 PNG + log |
| H08 | 扳机捕获当前机位 | 镜头列表新增一项，预览与头显当前视角一致 | PNG + 镜头 ID |
| H09 | 保存护照并退出重进 | revision 保留，机位/演员/道具/约束一致 | JSON + 重进截图 |
| H10 | 导出镜头参考包 | 实际生成非空 ZIP，内容与当前镜头一致 | ZIP 路径 + SHA-256 |
| H11 | 连续运行 30 分钟并重复核心流程 | 无崩溃、卡死、丢数据；错误逐条记录 | 起止 log + perf |
| H12 | 支持时单列眼动/捏合 | 注视点、捏合、点击分别可观测 | 独立截图 + log |

H02–H10 属于真实手柄基本闭环；H11 的 30 分钟稳定运行不能由短时截图推断。任何一步失败都保留 `fail/blocked`，修后先复测失败场景，再复测一个正常场景。

## 9. Android 与 VibeLab 边界

本地 APK 必须核：

- 构建日志含 `BUILD_RESULT[IL2CPP-ARM64]=Succeeded ERRORS=0`。
- `scriptingBackend.Android=1`、`AndroidTargetArchitectures=2`。
- APK 内只有 `lib/arm64-v8a/`；每个 so 为 ELF64 AArch64；Unity 三库存在。
- APK SHA-256 与安装包一致，设备 `app info` 的包名/版本与清单一致。

VibeLab 是独立 Gradle 仓库路线，不是 APK 路线的别名。只有用户要求云打包时读 `03_VibeLab导出与IL2CPP预编译规范快照.md` 和主工程 `BuildAndroid.Gradle.cs`。不得引入 `skipIl2CppBuild`，不得在第五步验证前删除中间产物，不得手补 `gradlew`；本 Skill 默认不提交、不交换、不清理。

## 10. 来源索引

本地权威文件：

- `F:/pico/AGENTS.md`
- `F:/pico/02_技术资料/00_资料索引.md`
- `F:/pico/02_技术资料/01_官方赛事规则与赛程快照.md`
- `F:/pico/02_技术资料/02_PICO_CLI_Unity快速开始快照.md`
- `F:/pico/02_技术资料/03_VibeLab导出与IL2CPP预编译规范快照.md`
- `F:/pico/04_Project/工具链接通与模拟器操作手册_20261127.md`
- `F:/pico/04_Project/PQ顾问_PICO官方工具链指导手册_20261127.md`
- `F:/pico/04_Project/ShotField/.agents/skills/shotfield-competition/SKILL.md`
- `F:/pico/04_Project/ShotField/.codex/skills/unity-mcp-workflow/SKILL.md`
- `F:/pico/04_Project/ShotField/Tools/gates/verifiers.map.json`

官方链接：

- PICO CLI Unity quickstart: https://developer-cn.picoxr.com/document/pico-cli/quickstart-unity/
- PICO CLI installation: https://lf3-static.bytednsdoc.com/obj/eden-cn/bvonuhmlkbps/other/pico-cli-installation-guide.md
- 赛事规则: https://spaceprogram-cn.picoxr.com/
- PICO Unity 文档: https://developer.picoxr.com/document/?platform=unity

快照日期较早，赛程、支持矩阵和参数变化必须查当前官方页面；查不到时标 `待核`，不以旧快照冒充实时事实。
