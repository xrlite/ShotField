# 云端 AI 开工须知（CLOUD_BRIEF）

> 在 `xrlite/ShotField` 上工作的云端 AI / 协作者，开工前按顺序读完：
> 1. 本文件（边界与红线）
> 2. `Docs/COLLAB.md`（本地 ↔ 云端协同协议：所有权、谁先推、冲突怎么解）
> 3. `Docs/STATE.md`（当前版本、验收状态、下一步、已知债务）
> 4. `README.md`（对外口径）

## 你能做

- 写 `Assets/**/*.cs`、文档、静态审计报告
- 从自己的分支提 PR 到 `art/w1-hero`，等 CI `guard` 变绿再合

## 你不能做（这些留本机）

- 改 `Packages/manifest.json`、`ProjectSettings/**`、`*.unity` 场景、`*.mat` 材质
- 跑 Unity、编译、出包、装模拟器、真机取证
- 改写 Release 文案、删除既有 tag
- 提交任何密钥或凭据（仓库已开 push protection，触发即拒）

## 硬规则

- 体量按职责拆，**没有硬性行数红线**。200 行只是参考线：超了请在 PR 说明为什么拆不动；为凑行数把文件碎拆同样算熵增，一样要避免
- 许可证口径统一 **AGPL-3.0**
- 禁用词（未获真机实测前不得出现）：`90fps`、`交互已修好`、`多人协作已验证`、`Seedance 原生读护照`、`VR 拍摄全流程已通`、`已自动锁定三视图`
- 所有结论必须三栏：`模拟器已验证` / `pending-真机` / `未验证`
- 无实测数据一律写「未验证」，禁止编造数据
- 提交信息：`type(scope): 说明`，type ∈ `feat` / `fix` / `chore` / `docs` / `refactor` / `test`

## 冲突处理

口径冲突以 `Docs/STATE.md` 为准。若与本地权威文档（`05_验证记录/activeContext.md`）冲突，**停机**，在 PR 里标注「待裁定」，不要自行取舍。
