# 相纸 CViewer(晰览 CView)

中文名「相纸」:照片,像印在纸上一样留着;slogan——**「照片,像印在纸上一样留着」**。中文名走「日常物件」路线(相纸/包场/卡带,像小米一样用过日子的词,零解码好记),「晰览」仍是家族名:清晰之「晰」,一览之「览」,「晰」音近字母 C,与 CView 同源。品牌标识见根目录 `logo.svg / logo.png / logo.ico` 与 `brand/cviewer/`(白「C」取景弧家族,中心为取景框,晨青 #17A88F,由 `tools/make-product-icons` 生成)。

本地优先的照片库:文件夹图库(扫描/缩略图/虚拟化网格/查看器/相簿/智能相簿/时间轴/人物/场景)、体检(查重/相似/模糊/超大视频/损坏 + 保留建议一键清理)、照片编辑器(基调/曲线/HSL 八通道/.cube LUT/裁剪/旋转镜像)、端侧智能(SigLIP2 零样本标签/YuNet+SFace 人脸聚类/PP-OCR 文字识别/YOLO 物体检测/ZXing 二维码)、幻灯片与保险库、AI 助手与 MCP 服务。C# + Avalonia + TKCode.Arc(视觉复刻拾光 CView 2.0),目标桌面(Windows / Linux / macOS)与移动端(Android / iOS)。

> 本仓原为「晰览 CView」三产品仓库(相纸 CViewer / 包场 CVideo / 卡带 CMusic)中的相纸与共享层,2026-12 拆分独立:共享层(Core / Playback / Content / Infrastructure / Shell)随本仓分发,三个仓库互不引用、各自演进(包场见 CVideo 仓,卡带见 CMusic 仓)。名字/标题/slogan/配色/模块/端口/推荐模型的唯一权威源是 `brand/cviewer/product.json`(运行时 `ShellProductFileLoader` 加载,用户目录 `product.cviewer.json` 可覆盖);Android/iOS 桌面名由 `tools/sync-product-manifests.ps1` 从 product.json 盖章,勿手改。数据目录 `%LOCALAPPDATA%\CView`(设置文件 `settings.cviewer.json`),MCP 端口 17900,AI 工具面 = 图库 36 件。

## 分层

| 项目 | 职责 |
| --- | --- |
| `CView.Core` | 纯算法:网格布局、缩略图档位、感知哈希、EXIF/GPS 提纯;不依赖 UI |
| `CView.Playback` | 播放内核:引擎抽象(libvlc / Arc 系统内核)、ffmpeg 管道、字幕解析;不依赖 UI(图库内嵌视频素材播放共用) |
| `CView.Content` | 内容契约:源 → 内容 → 播放目标、搜索、任务接口 |
| `CView.Infrastructure` | 图库 SQLite、AI 工具目录、MCP 调度、平台文件监听(含全部产品的领域服务,运行时按产品过滤) |
| `CView.Shell` | 共享壳层:数据驱动侧栏、播放窗、AI 面板、设置核心、主题 |
| `CView.Modules.Gallery` | 功能层:图库模块视图 + 产品外壳 VM |
| `CViewer.App` | 产品薄壳宿主(桌面 WinExe;Android/iOS 按开关多目标) |
| `CView.Checks / CView.Snaps` | 逻辑断言自测 / 无头界面快照 |

> 工程边界契约(依赖矩阵/产品接缝)见 [docs/architecture.md](docs/architecture.md);`tests/CView.Architecture.Tests`(标准 xunit,`dotnet test` 的一部分)每次都验证矩阵、共享层纯净度与解决方案组织,越界引用直接红。

## 构建

需要 .NET 11 SDK;端侧智能模型(SigLIP2 ONNX 等)按设置页导入,缺省自动降级。

```sh
dotnet build CView.slnx                          # 构建全部(桌面)
dotnet test CView.slnx                           # 标准单元测试(xunit.v3;可按工程 / 类 / 用例筛)
dotnet run --project src/CViewer.App             # 启动相纸
dotnet run --project tests/CView.Checks          # 逻辑自检
dotnet run --project tests/CView.Snaps           # 界面快照
pwsh build.ps1                                   # 打包(-FetchFfmpeg 先补 ffmpeg)
```

全仓库视图是 `CView.slnx`(含跨工程守门工具 Checks / Snaps);单独开发相纸打开 `CViewer.slnx`,只装这一个产品用得到的工程。解决方案的工程清单由 `tests/CView.Architecture.Tests` 按引用闭包守着:新增工程漏归直接红。

### 移动端

单工程多目标:桌面批(`net11.0`)与移动批(`net11.0-android` / `net11.0-ios`)按构建开关切换,窗口展示统一走 `AppDialogs`,移动端单视图生命周期挂 `ProductShellView`。

```sh
dotnet workload install android                  # 首次:Android 工作负载
dotnet build src/CViewer.App -p:CVIEW_MOBILE=true -f net11.0-android   # Windows 可构建
dotnet workload install ios                      # iOS 工作负载(Windows 仅编译,打包须 macOS)
```

移动端现状:壳层与图库模块 UI 可起,MCP 服务端在移动端为同签名 stub(桌面提供完整 MCP);播放内核(libvlc 原生包、Arc.Video)、ffmpeg 管线、端侧 ONNX 原生资产尚未进移动批——相关入口运行时降级提示。

## 路线

共享基座(原三产品共同沉淀,随本仓保留):

- [x] M0 骨架:分层 / Arc 主题(视觉复刻拾光 CView 2.0)
- [x] M2 播放内核:libvlc 引擎、ffmpeg 探针与直连判定、外挂字幕(srt/vtt/ass/ssa)
- [x] M3 端侧智能:SigLIP2 ONNX 视觉编码 + Gemma 分词器 + 208 中文零样本标签 + dHash 相似
- [x] M8 壳层:欢迎页 + 建库向导(模块可插拔)、设置页、播放器进度条/倍速/音轨/画面比例
- [x] M14/M15/M30 AI 助手与工具面(按模块划分/分级审批/Markdown 效果界面)
- [x] M26 Arc 直读内核(双后端决策链):系统内核(Windows=Media Foundation / macOS=AVFoundation / Linux=GStreamer)+ libvlc,PlaybackRouter 选路
- [x] M28 播放器深水区:音量滑杆+静音、外挂字幕多轨选择、画中画、进度条悬停缩略图
- [x] M29 跨端与清单互导:ShellView 桌面/移动共用,单工程多目标
- [x] M37/M37.5 AI 工作台(能力边界/ask_user/角色提示词)与本地模型按硬件推荐(相纸推荐 Qwen3-VL 4B)
- [x] M39c 单元测试工程体系:xunit.v3 每工程一个 *.Tests,slnx 归组,架构守门测试

相纸专属:

- [x] M1 文件夹图库:扫描、缩略图、虚拟化网格、查看器、选择与回收站
- [x] M6 端侧智能接线:SigLIP2 模型目录导入、未分析照片批量识别、标签并入关键词进搜索
- [x] M9 图库正确性与体检:EXIF 拍摄时间、文件监听自动重扫、体检页五项结论分组浏览
- [x] M13 OCR 文字识别:PP-OCR det/rec 双 ONNX 端侧识别,截图文字可搜索
- [x] M16 人脸聚类:YuNet 检测 + SFace 嵌入,「人物」页分组浏览、命名/合并/忽略
- [x] M20 幻灯片与保险库:一键幻灯、保险库 SHA-256 清单增量备份与校验
- [x] M21 场景与时段:「场景」页端侧标签聚组 + 拍摄时段
- [x] M22 二维码/条码:ZXing.Net 全离线识别入库可搜索
- [x] M23/M25 照片编辑器:基调四滑杆 + 曲线 LUT;HSL 八通道/几何/.cube LUT
- [x] M24 YOLO 物体检测:COCO 80 类,检出类并入关键词
- [x] M27 图库整理:资产评分/旗标/色标 + 智能相簿规则扩展 + 密度循环
- [x] M36 编辑器 HSL 八色分通道混合器 + 框选裁剪 + 交互自动化
- [x] M39a–f 查看器信息面板(EXIF 提纯)/胶片条/查重保留建议/隐藏资产/时间轴总览
- [x] M40 统一搜索(自然语言日期);M41 GPS 提纯与「位置」行
- [x] M48 解析器加固(GPS-only 库容忍 + 列补全回归锁)
- [x] M49/M51 时间轴年卡 2×2 拼贴 + 自适应拼图布局(CollageLayout 纯逻辑)
- [x] M53 人脸聚类合并建议(近阈值簇对提示疑似同人)
- [x] M54 用户反馈视觉与交互收口:标题栏 logo/窗口产品名/品牌 accent 参数化/单击直进查看器/AI 悬浮钮归位
- [x] M55 设计原型对齐:侧栏「收藏 / 相簿 / 保险库」入口 + 相簿总览封面卡 + 体检汇总卡页 + 保险库覆盖层(备份/校验)+ 场景组封面 + 回收站永久删除(确认后删盘上原件)+ 主区页头(标题/描述随状态 + 扫描图库/添加文件夹导入)+ 查看器「AI 分析」(关窗后 AI 面板预填提问)+「全部照片」数量徽标 + 本地优先隐私卡 + 工具条筛选芯片(全部/照片/视频/收藏/旗标)
