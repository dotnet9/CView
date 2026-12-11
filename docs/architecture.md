# 工程划分与可拆性宪章

本仓是相纸 CViewer 的独立产品仓。共享基座与产品功能在同一仓库内协同演进；共享层只承载可复用的技术能力，产品身份和产品配置通过明确的接缝注入。

本文是工程边界契约：哪些层允许依赖什么、产品接缝在哪里、什么行为算越界。自动化断言位于 `tests/CView.Architecture.Tests`，越界即测试失败。

## 分层与依赖矩阵

```
产品宿主   CViewer.App                         (产品入口与组合根)
功能模块   CView.Modules.Gallery               (图库领域功能)
共享壳层   CView.Shell                          (窗口、导航、AI 面板、设置、主题)
平台服务   CView.Infrastructure                (数据库、文件监听、平台适配、基础设施)
内容能力   CView.Content                       (内容契约、来源适配与解析)
媒体内核   CView.Playback                      (播放会话与媒体引擎适配)
基础领域   CView.Core                          (纯算法、值对象与基础模型)
测试       *.Tests / CView.Checks / CView.Snaps (单测、逻辑检查与界面快照)
```

依赖只准向下，`tests/CView.Architecture.Tests/Dependencies/DependencyMatrixTests.cs` 是依赖矩阵的自动化事实源：

- Core：不引用其他项目，不依赖 UI 框架或媒体内核。
- Playback：只依赖 Core；媒体引擎适配集中在本层。
- Content：依赖 Core 与 Playback；不依赖 UI。
- Infrastructure：依赖 Core、Playback、Content；不依赖 UI。
- Shell：依赖共享基础层；不引用任何产品模块。
- Modules：依赖共享层；模块之间不直接互引。
- 宿主：依赖 Shell 与本产品模块。

共享层源码不得直接引用产品身份；产品名称、主题、模块集、端口和默认外观通过产品配置对象传入。

## 模块内部分层

模块内部按职责拆分：

- Domain：值对象、领域规则与端口。
- Application：用例编排，只依赖领域层。
- Infrastructure：持久化、文件系统和外部服务适配。
- ViewModels / Views：展示状态与交互。

依赖只朝一个方向。页面之间通过明确的应用服务或事件契约协作，对象图由模块组合根构建。

## 产品接缝

所有因产品而异的配置必须落在明确接缝，避免在共享层散落产品分支：

| 接缝 | 载体 |
|---|---|
| 产品身份 | `brand/<id>/product.json`，由 `ShellProductFileLoader` 加载 |
| 用户覆盖 | 用户数据目录中的产品配置覆盖文件 |
| 主题 | 宿主调用共享壳层配置入口传入 accent、预设与默认外观 |
| 外观偏好 | `AppSettings.Appearance`，保存用户选择 |
| 设置文件 | `settings.<id>.json` |
| MCP | 产品配置提供端口与工具模块边界 |
| AI 工具 | 模块登记工具，宿主声明本产品允许启用的模块 |
| 模块开关 | 产品配置的必选/可选模块集与用户设置 |
| 品牌资源 | `brand/<id>/`，由产品清单驱动 |

## 自动化守门

`tests/CView.Architecture.Tests` 是标准 xUnit 测试项目，纳入 `CView.slnx`：

- 依赖矩阵：阻止工程引用越界。
- 共享层纯净度：阻止共享源码直接依赖产品身份与 UI 包。
- 解决方案组织：确保 `src/` 与 `tests/` 下的工程全部纳入 `CView.slnx`。
- 仓库命名隔离：检查文本文件内容与文件路径，阻止其他产品名称重新进入本仓。

新增工程时，必须同步更新依赖矩阵和解决方案；新增产品差异时，优先扩展产品配置接缝，不在共享层增加硬编码分支。
