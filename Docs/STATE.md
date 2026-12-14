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
| 单文件 ≤200 行 | **16 个文件超限**，最大 `Assets/Scripts/SP01/Sp01AssetPanel.Build.cs` 293 行。CI 采用棘轮：只许减不许增 |
| README 自述数据 | 徽章仍写「354 scripts / 0 oversize」，实际 **725 脚本 / 85,378 行 / 16 超限** |
| 门禁条目数 | 对外口径 36/36，云端审计报 34 vs 36 漂移，待冻结口径 |
| `art/w2-sandbox` | 本地有分支、远端不存在 |
| 4 个工作副本 | `Armature_*_Normal.tif` 显示被删除，疑 LFS / 稀疏检出异常 |

## 6. 下一步优先级

1. 首屏 UI 可见性（透明队列 / 空间 UI 通道）
2. 1:1 成片过曝发白
3. 真机走主验收路径
