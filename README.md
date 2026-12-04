# 晰览 CView

中文名「晰览」:清晰之「晰」,一览之「览」——把照片与影片看得清楚、览得尽兴;「晰」音近字母 C,与 CView 同源。品牌标识见根目录 `logo.svg / logo.png / logo.ico`(白「C」取景弧 + 中心焦点圆点,CView 品牌渐变底)。

本地优先的照片与媒体库,C# + Avalonia + TKCode.Arc(视觉复刻拾光 CView 2.0),目标桌面(Windows / Linux / macOS)与移动端(Android / iOS / 平板)。

**三个产品,一个仓库**(M35 起):同一共享层 + 各自薄壳 exe——

| 产品 | 定位 | 模块 | MCP 端口 | 主色 |
| --- | --- | --- | --- | --- |
| **相纸 CViewer** | 相册(持续加强) | 图库(照片/视频/相簿/人脸/场景/端侧智能) | 17900 | 晨青 #17A88F |
| **包场 CVideo** | 影视 | 影院 / 网络影院 / 网络资源 / 网络电视 | 17910 | 绛紫 #6A48E8 |
| **卡带 CMusic** | 音乐 | 本地曲库(TagLib 标签)/ 电台 M3U 源容器 | 17920 | 珊瑚绯 #E85570 |

中文名走「日常物件」路线(相纸/包场/卡带,像小米一样用过日子的词,零解码好记;已搜索查重无同名应用),家族感由英文 C 前缀与三色/取景弧承担,slogan——相纸「照片,像印在纸上一样留着」/ 包场「整座影院,只放给你」/ 卡带「自己的歌,自己收着」。名字/标题/slogan/配色/模块/端口/推荐模型的**唯一权威源是 `brand/{id}/product.json`**(运行时 `ShellProductFileLoader` 加载,用户目录 `product.{id}.json` 可覆盖);Android/iOS 桌面名由 `tools/sync-product-manifests.ps1` 从 product.json 盖章,勿手改。品牌标识在 `brand/{cviewer,cvideo,cmusic}/`(白「C」取景弧家族,中心为取景框/播放键/声波,由 `tools/make-product-icons` 生成)。每个产品都带 AI 助手与 MCP 服务(工具面按产品模块划分:CViewer=图库 36 件、CVideo=影院/资源/电视 31 件、CMusic=音乐 10 件);数据目录共享(`%LOCALAPPDATA%\CView`),设置按产品分文件,零迁移。


## 分层

| 项目 | 职责 |
| --- | --- |
| `CView.Core` | 纯算法:网格布局、缩略图档位、感知哈希;不依赖 UI |
| `CView.Playback` | 播放内核:引擎抽象、ffmpeg 管道、字幕解析;不依赖 UI |
| `CView.Content` | 内容契约:源 → 内容 → 播放目标、搜索、任务接口 |
| `CView.Infrastructure` | 图库/影视/音乐 SQLite、AI 工具目录、MCP 调度、平台文件监听 |
| `CView.Shell` | 共享壳层:数据驱动侧栏、播放窗、AI 面板、设置核心、主题(所有产品共用) |
| `CView.Modules.Gallery / .Video / .Music` | 功能层:各产品模块视图 + 产品外壳 VM |
| `CViewer.App / CVideo.App / CMusic.App` | 产品薄壳宿主(桌面 WinExe;Android/iOS 按开关多目标) |
| `CView.Checks / CView.Snaps` | 逻辑断言自测 / 三产品无头界面快照 |

> 工程边界契约(依赖矩阵/产品接缝/拆分手册)见 [docs/architecture.md](docs/architecture.md);`tests/CView.Architecture.Tests`(标准 xunit,`dotnet test` 的一部分)每次都验证矩阵、共享层纯净度与解决方案组织,越界引用直接红。

## 构建

需要 .NET 11 SDK。

```sh
dotnet build                                    # 构建全部(桌面)
dotnet test                                   # 标准单元测试(xunit.v3,每工程一个 *.Tests;可按工程 / 类 / 用例筛)
dotnet run --project src/CViewer.App            # 启动相册
dotnet run --project src/CVideo.App             # 启动影视
dotnet run --project src/CMusic.App             # 启动音乐
dotnet run --project tests/CView.Checks         # 逻辑自检
dotnet run --project tests/CView.Snaps          # 三产品界面快照
pwsh build.ps1                                  # 三产品打包(可 -Products CViewer,CVideo)
```

### 按产品看

全仓库视图是 `CView.slnx`(三产品 + 跨产品的 `CView.Checks` / `CView.Snaps`)。单独做一个产品时打开以产品英文名命名的解决方案——`CViewer.slnx` / `CVideo.slnx` / `CMusic.slnx`:只装这一个产品用得到的工程(自家薄壳与模块、共享层、相关测试与测试支撑件),看着干净,跑测试也只跑相关的:

```sh
dotnet build CMusic.slnx                        # 另两个:CVideo.slnx / CViewer.slnx
dotnet test CMusic.slnx
```

三个产品解决方案的工程清单由 `tests/CView.Architecture.Tests`(标准 xunit)按各 csproj 的引用闭包守着:新增工程漏归、或把别家产品带进单产品解决方案,用例直接红。

### 移动端

三个产品壳都是单工程多目标:桌面批(`net11.0`)与移动批(`net11.0-android` / `net11.0-ios`)按构建开关切换,窗口展示统一走 `AppDialogs`(桌面模态、移动端降级),移动端单视图生命周期挂各产品 `ProductShellView`。

```sh
dotnet workload install android                 # 首次:Android 工作负载
dotnet build src/CViewer.App -p:CVIEW_MOBILE=true -f net11.0-android    # Android(Windows 可构建;SDK/JDK 路径按机器传 -p:AndroidSdkDirectory/-p:JavaSdkDirectory)
dotnet build src/CVideo.App -p:CVIEW_MOBILE=true -f net11.0-android
dotnet build src/CMusic.App -p:CVIEW_MOBILE=true -f net11.0-android
dotnet workload install ios                     # iOS 工作负载(Windows 仅编译)
dotnet build src/CViewer.App -p:CVIEW_IOS=true -f net11.0-ios           # 打包须在 macOS
```

移动端现状(M35):三产品壳层与各模块 UI 可起,MCP 服务端在移动端为同签名 stub(桌面提供完整 MCP);播放内核(libvlc 原生包、Arc.Video)、ffmpeg 管线、端侧 ONNX 原生资产尚未进移动批——相关入口运行时降级提示。

## 路线

- [x] M0 骨架:分层 / Arc 主题(DI 宿主;M30 起视觉复刻拾光 CView 2.0)
- [x] M1 文件夹图库:扫描、缩略图、虚拟化网格、查看器、选择与回收站
- [x] M2 播放内核:libvlc 引擎、ffmpeg 探针与直连判定、外挂字幕(srt/vtt/ass/ssa)
- [x] M3 端侧智能:SigLIP2 ONNX 视觉编码 + Gemma 分词器 + 208 中文零样本标签 + dHash 相似(OCR 待后续)
- [x] M4 IPTV:M3U 择线、XMLTV 节目单、分组频道墙、收藏/最近、数字键切台、回看与 30 秒片段录制
- [x] M5 影院:本地影片扫描、文件名解析、剧集归组、TMDB 刮削(含演员/背景图)、海报墙四视图、继续观看与筛选排序搜索;网络存储:WebDAV 账号与目录浏览(视频缓存播放)
- [x] M6 端侧智能接线:SigLIP2 模型目录导入、未分析照片批量识别、标签并入关键词进搜索
- [x] M7 网络资源:苹果 CMS 站点聚合、海报墙、站内搜索、详情分集播放、稍后看
- [x] M8 壳层:欢迎页 + 建库向导(模块可插拔)、设置页、播放器进度条/倍速/音轨/画面比例
- [x] M9 图库正确性与体检:EXIF 拍摄时间(扫描入库与重扫回填)、文件监听自动重扫(去抖,CloudCache 排除)、体检页(模糊/超大视频/相似/重复/损坏五项,结论分组浏览);排序加类型档
- [x] M10 影院多刮削:Kodi 系 NFO 导入(新片带元数据、未匹配行回填、分集按 showtitle 归组、本地 poster/fanart 海报)、NFO 导出(tvshow + 每集)、NFO 带 TMDB id 直接按 id 补详情、详情页手动重配(搜索候选列表写回)
- [x] M11 网盘影院:WebDAV 影片递归扫描入库(云端键 = webdav://账号/路径)、TMDB 补全 + 海报落盘离线可用、影院模块「网盘」分类海报墙(剧集归组/继续观看/重配全复用)、云缓存播放(进度记云端键,断点续播跨会话);修复影院播放双窗口
- [x] M12 SMB 接入:SMBLibrary(SMB2/3 纯托管)客户端、账号地址按 smb:// 或 UNC 自动归类、目录浏览/影院扫描/云缓存播放全管线与 WebDAV 共用(ICloudFileClient 抽象)
- [x] M13 OCR 文字识别:PP-OCR det/rec 双 ONNX 端侧识别(用户自备模型导入,CTC 解码与 DBNet 取框纯逻辑离线可测)、识别文本入派生缓存并入关键词 → 截图文字可搜索;模型源全部不可达,下载由用户自备
- [x] M14 AI 助手:OpenAI 兼容协议(DeepSeek/Kimi/GLM/Ollama 预设)、10 个库内工具(照片/影片/频道检索、统计、收藏、关键词、删除、播放、加相簿)、写操作默认对话内批准、执行轨迹全量可见(结果即事实,防假完成);接口地址/Key/模型存旁挂设置
- [x] M15 AI 工具面:73 件工具按上游五模块划分(图库 36/影院 14/网络资源 10/网盘 6/电视 7),三档候选(快速 24/标准 40/深度 73,轮数预算 12/24/48),分级审批(逐项/仅高危/自动;高危=删除、凭据、外部站点 8 件),CMS 直连与体检/重扫走异步分发(10 秒超时);旧免审批开关自动迁移
- [x] M16 人脸聚类:YuNet 检测 + SFace 嵌入端侧管线(用户自备模型导入,12 输出/3 输出双解码对齐 OpenCV 语义,Umeyama 五点对齐 112×112,余弦 0.363 贪心聚类);图库「人物」页分组浏览、命名/合并/忽略,重扫按簇内多数派回填命名,对齐小图落 CloudCache/Faces 缩略即点;解码/对齐/聚类/存储闭环离线可测
- [x] M17 IPTV 深水区:多画面(同 libvlc 核心开多路 MediaPlayer,2×2 网格,HLS-only/上限 4/去重由纯规则把关,点格回全屏单路)、时移(直播 HLS 暂停缓冲、回退 30 秒、回到直播边缘,状态「● 直播/时移 −mm:ss」)、节目提醒(EPG 设提醒、到点横幅去播、过档 1 小时内补提醒、待提醒可取消)
- [x] M18 阿里云盘:OpenAPI 客户端接入 ICloudFileClient(刷新令牌换 access,轮换令牌自动回存账号库;路径按段爬位找 file_id,列目录翻页聚合,下载走临时直链);aliyundrive:// 账号自动归类,云端键 aliyun:// 与 WebDAV/SMB 共享浏览/影院扫描/云缓存播放全管线;请求构造与响应解析离线可测,真实令牌链路用户自备
- [x] M19 追剧与多源故障转移:影院分类加「追剧」(在看的剧集)、状态筛选加「本周入库」(近 7 天新片/新集);网络资源站点请求全部走多源故障转移(首选源失败自动换下一源,换源后按名重搜挑同名取详情,状态行提示切换)
- [x] M20 幻灯片与保险库:查看器一键幻灯(5/10/3 秒循环翻页,标签随档切换);保险库备份(照片原件 SHA-256 清单增量拷贝,旁挂数据与库文件排除,重跑零拷贝,校验按清单核对存在与体积,坏清单安全回退);设置页备份/校验入口
- [x] M21 场景与时段:图库「场景」页——端侧最高分标签聚场景组(点按按关键词进墙)、拍摄日期连续段聚出行时段(间隔超 2 天切段,≥6 张成段);分组纯逻辑离线可测,全表一次拉分析行不逐图查询
- [x] M22 二维码/条码:ZXing.Net 全离线识别(灰度亮度矩阵 + MultiFormatReader,黑白翻转双试,不依赖图形渲染绑定);设置页一键批量识别未读图片,内容入库并并入关键词可搜索;QR 往返/整图/空图/坏图离线可测
- [x] M23 照片编辑器:查看器「✎ 编辑」进窗口——基调四滑杆(亮度/对比度/饱和度/色温 → 4×5 颜色矩阵)+ 曲线档位(控制点 → 256 级单调 LUT,端点锁定/越界钳制);预览缩小图 150ms 去抖即时重渲,另存副本走全分辨率 PNG(不写回原图,监听器自动收进库);矩阵/LUT/管线/PNG 出口离线可测
- [x] M24 YOLO 物体检测:YOLOv8/11n 端侧检测(用户自备单 ONNX 导入,letterbox 640 + RGB /255 预处理,[1,C,N]/[1,N,C] 双布局解码,COCO 80 类);检出类以「物体-人/车/猫…」并入关键词可搜索,每批 200 张、重跑只补新类;解码/letterbox/NMS/模型库离线可测
- [x] M25 编辑器几何与 LUT:旋转 90° 步进 + 水平镜像(奇数次换宽高);.cube 3D LUT 导入(解析 LUT_3D_SIZE 网格,域外钳制,三线性插值,坏文件逐例拒绝),进管线逐像素采样后与基调/曲线复合;恒等/角点/插值/坏文件/旋转镜像离线可测
- [x] M26 Arc 直读内核(双后端决策链):TKCode.Arc.Video.Native 系统内核接入(Windows=Media Foundation / macOS=AVFoundation / Linux=GStreamer,tkcode_video 随包 runtimes 分发,失败回落 simulated);IPlaybackSession 门面统一 VLC/Arc 两会话,PlaybackRouter 选路——本地文件 ffprobe 直连画像全绿且本机 CanPlay 才走 Arc,直播/m3u8/mkv/探针失败一律 libvlc;Arc 会话字幕走 SubtitleParser 解析 + SubtitleCueChanged 界面 overlay,数字画面比例按 NaturalSize 变形撑满(与 libvlc AspectRatio 同语义),起播 2 秒内失败自动换 libvlc 重开(保留续播点);音轨枚举 Arc 无 API 由 UI 按单轨处理;MIME 映射/选路矩阵/cue 取词离线可测
- [x] M27 图库整理:资产评分(0-5)/旗标/色标——库表升列、批量设置+可撤销、卡片角标(★n/红标/色点)、筛选菜单评分下限/旗标/色标、右键菜单批量直达、键盘 0-5 打分与 F 旗标;智能相簿规则同步扩展三条件;密度循环(标准/紧凑/宽松,列数 ±2);卡片文字浮层开关
- [x] M28 播放器深水区:音量滑杆+静音(跨会话保留);外挂字幕多轨选择(Arc 会话全部 sidecar 解析为候选轨,循环 关闭→逐轨;vlc 仍 slave 内渲染);画中画(置顶 416×254 迷你窗,隐藏双栏,退出还原);进度条悬停缩略图(ArcFrameGrabber 独立暂停态 player,同源只装载一次,Seek→FrameAvailable→TryAcquireFrame 小尺寸 CPU 帧拷贝,220ms 防抖,PNG 转码上浮层;vlc 会话无逐帧 API 不显示预览)
- [x] M29 跨端与清单互导:壳层抽为 ShellView(桌面窗口/移动单视图共用),窗口展示统一 AppDialogs;单工程多目标(桌面 net11.0 / `-p:CVIEW_MOBILE=true` 出 Android APK / `-p:CVIEW_IOS=true` iOS 编译),平台薄类按 Avalonia 12 官方模板(非泛型 MainActivity / AvaloniaAndroidApplication MainViewFactory / UIApplication.Main);
  外部清单互导:解析/生成上游导出 JSON(线格式标签兼容),电视条目(M3U+EPG)拉取入库,CMS 接口源进资源模块,网页适配器源明确跳过回报,双向互通
- [x] M30 AI 助手效果界面:回复正文 Arc Markdown 富文本渲染(TKCode.Arc.Markdown,UseArcMarkdown);执行轨迹折叠卡(每轮工具调用摘要收进卡片,默认收起)+ 耗时步数元信息行;跟进建议 chips(搜更新/播放第一条/加入稍后看,点按即发送);重新生成(回滚到最后一条用户消息重跑)与复制原文
- [x] M31 影院深水区一:想看(♡/♥,整系列同改,分类墙)与个人星级(★1-5+清除)入库(want/my_rating 列+批量读+撤销);分类加「想看」「足迹」(有观看记录的影片按最后观看时间倒序);详情侧栏演员头像点进「演员作品页」覆盖层(按 Cast 匹配全库);修复 TV 提醒横幅空串常驻
- [x] M32 网络影院独立模块:NetworkCinema.db——CMS 影视源聚合(逐启用源拉电影/电视剧类目前 2 页),条目按「归一化标题+年份」跨源归并(「N 源」角标);海报墙 全部/电影/电视剧/关注/继续观看;详情选源芯片→分集网格(播放缓存优先,失败逐源重拉),TMDB 补全(剧/影分支,海报直写),关注,更新日历(近 14 天按天归组);播放进度键 nc:slug:group:ep 换源不丢;侧栏入口+设置开关;18 项 NC DB 离线断言
- [x] M33 网络资源演员页/关注:详情的 vod_actor 拆芯片(☆/♥ 单独关注),点演员跨启用源 wd 搜索合并结果进「演员作品页」覆盖层;左栏「♥ 关注」入口列出已关注演员直达作品页;follows 表(去重 upsert/取关)
- [x] M34 网络电视深水区:EPG 时间轴(GetTimeline 前后 6/12h 节目条,宽度=时长比例,正在播强调;点击过去的回看/未来的设提醒);分组维度切换「按分组/按地区」(RegionClassifier 关键词映射,group-title+频道名兜底,未命中落其他);录完整节目(按 EPG 估剩余时长,上限 4h)
- [x] M35 单仓拆三产品:CViewer(相册)/CVideo(影视)/CMusic(音乐)各自薄壳 exe,共享 Core/Playback/Content/Infrastructure/Shell 功能分层;网盘模块(WebDAV/SMB/阿里云盘)整体移除(CloudCache 目录名保留给人脸裁剪);AI 助手与 MCP 服务按产品划分工具面(AiToolModule 登记 77 件:CViewer 图库 36/CVideo 影视+资源+电视 31/CMusic 音乐 10,fast 27/standard 45/deep 77,高危 7);数据目录共享零迁移,设置按产品分文件(settings.cviewer|cvideo|cmusic.json 旧 settings.json 回落),MCP 端口 17900/17910/17920 审计文件随产品拆分;CMusic 首版(TagLibSharp 标签扫描/专辑歌手归组/播放队列/电台 M3U 源容器,iptv-org 音乐台内置源 curl 实测后内置);MCP 移动端解耦(AspNetCore Kestrel 宿主桌面专属,移动端同签名 stub,三产品 Android 批编译全过);NuGet 同步升级(TKCode.Arc preview.8/SkiaSharp 4.158.0/TagLibSharp 2.3.0);Checks 新增 RunMusicChecks;Snaps 三产品 56 快照;build.ps1 三包
- [x] M36 相册深水区:编辑器 HSL 八色分通道混合器(红/橙/黄/绿/青/蓝/紫/品红独立色相 ∓30°/饱和/明度,色环邻居插权平滑过渡;管线矩阵/LUT→cube→HSL→几何;8 通道芯片+三滑杆)+框选裁剪(预览拖拽画归一化矩形,几何后所见即所得坐标系,另存生效)+编辑器交互自动化进 Snaps(HSL 芯片真实点击/滑杆/裁剪拖拽三断言,57 快照全绿)
- [x] M37 AI 工作台一期(对标上游 2.2/2.3):模块开关成为 AI 能力边界(运行时开关收窄候选集+系统提示词只列已开启模块+被关模块工具调用拒绝并给开启路径);ask_user 追问工具(带 2-4 选项问卡,点选/自由输入续跑,恒在候选豁免模块过滤);角色提示词(设置页 ≤800 字,请求组装在前);输入历史 ↑↓ 翻查(草稿暂存)与停止生成(保留半截回答,原提问放回输入框);工具目录 78 件(fast 28/standard 46/deep 78);Snaps 新增 8 项能力边界/ask_user 断言共 22 项交互检查
- [x] M37.5 本地模型按产品智能推荐:硬件实时探测(nvidia-smi/显卡注册表读显存与型号,GC 读内存;探测失败退 CPU 估算)+LocalLlmAdvisor 纯逻辑适配判定(GPU 加速/CPU 可跑偏慢/资源不足,经验系数含 KV 缓存随上下文修正)+设置页硬件行与档位徽标(★ 推荐);按产品预选推荐档(相纸 Qwen3-VL 4B/包场 Qwen2.5-VL 3B/卡带 Qwen2.5 1.5B,首次使用自动选)+Checks 新增 RunLocalLlmAdvisorChecks(家用 4070/核显笔记本/低配三档硬断言+真机探测冒烟)
- [x] M39a 相纸·查看器信息面板:EXIF 提纯独立单元落地(ExifReader.ReadSummary 手解 IFD0+ExifIFD——相机 Make+Model 合并去重/镜头/光圈/快门/ISO/焦距;assets 表 6 列升列,重扫 COALESCE 回填不改已编辑行);查看器 ℹ 信息面板(拍摄时间/尺寸+MP/大小/相机/镜头/曝光三要素一行/关键词,空行自动隐藏;评分 0-5★/旗标/收藏就地写库即改即存)+i18n 双语 15 键;Checks 新增 RunExifSummaryChecks(合成 TIFF 双端序断言;陷阱:ASCII 缺 NUL 的 4 字节串落 entry 内联路径);Snaps 查看器 4 断言(ℹ 开关/尺寸大小填充/评分★3 写库回读/收藏写库回读),三宿主 0 错 0 警
- [x] M39b 相纸·查看器胶片条:底部 Tiny 缩略图横向条(建项即渲染一次,图库卡片同款管线;窗口关闭 Unload 释放),当前项金框高亮随翻页同步(仅变化项发通知),点击跳转换页,当前项自动滚到视口中央(Offset 直赋;单项占宽 60);操作条悬于胶片条上方,信息面板底距随之调整;Snaps 新增 2 断言(构建对账 84 项/点击跳转 index=7+高亮同步),EXIT=0
- [x] M39c 单元测试工程体系:xunit.v3(Vex 同款)每工程一个 *.Tests 与源码同目录,slnx /Tests/ 归组,11 工程 75 用例(dotnet test CView.slnx 全绿);Core=感知哈希/ExifSummary(合成 TIFF)/分组/AssetKind,Infrastructure=MetadataStore 往返迁移/体检扫描器,Shell=产品配置加载往返/用户目录覆盖,Playback=选路矩阵(Content.Tests=地区归组/MacCMS 解析,模块=i18n 双语键平价,宿主×3=product.json 契约+平台盖章文件一致性);**单测首跑抓出两个真 bug**——ShellProductFile JsonOptions 缺 PropertyNameCaseInsensitive(camelCase 权威源反序列化全空,已修)与网络直链 mkv 落 Arc(M26 规格 mkv 一律 libvlc,路由补 Matroska 排除)
- [x] M39d 相纸·查重保留建议与相似护栏:DuplicateAdvisor 纯逻辑(收藏 +1e9 &gt; 评分 1e8/星 &gt; 像素+文件×0.001 &gt; 先入库;模糊副本让位,全模糊回退;组内建议张首位);HealthScanner 相似聚类三重护栏(字节级重复归重复组不再混入+拍摄时间桶 ±600s+宽高比 ≤1.25/像素 ≤4 倍),重复组间按可释放体积降序、相似组按张数降序;体检浏览新增「保留推荐,其余进回收站」一键(与普通删除同管线可撤销),i18n 双语 3 键;Checks 体检断言 +6(排除混入/时间桶护栏/收藏改判建议张跟随),Snaps 新增查重端到端 4 断言(重复组带建议/一键删冗余 85→84/撤销找回);单测 85+Checks+Snaps+三宿主全绿
- [x] M39e 相纸·隐藏资产:assets 表 hidden 列(重扫 COALESCE 不抹状态),默认浏览/可见计数/体检全库全部排除;AssetQuery.Hidden 下推进「已隐藏」筛选(顶栏菜单新入口),工具条「隐藏所选/取消隐藏」按钮(常规/隐藏视图分别出现),进图库级撤销栈可反悔;单测 +2(隐藏排除与找回/重扫保状态),Snaps 端到端 3 断言(隐藏所选 85→84/已隐藏筛选可见/取消隐藏恢复);全三件套+三宿主全绿
- [x] M39f 相纸·时间轴总览:TimelineGrouping 纯逻辑(月计数按年归组倒序+样张等距抽取首尾必含);存储层 GetYearCounts/GetDayCounts/GetTimelineSampleAssets(strftime 分桶,全排除回收站与隐藏,月计数补 hidden 排除);AssetQuery.Day 下推;查看芯片「时间轴」进三层覆盖层(年卡→月卡→日卡,每卡至多 4 张 Tiny 样张懒渲染),点日卡退出时间轴并以 Day 筛选进入当天浏览(月份/隐藏/新筛选互斥清场);单测 +3(年归组/等距抽帧/边界),Snaps 端到端 4 断言(年层 2 卡/2024 月层 3 卡/日卡/点日 2024-09-30 库存 14 张对账);单测 90+Checks+Snaps+三宿主全绿
- [x] M40 相纸·统一搜索(自然语言日期):SearchDateParser 纯逻辑(今年/去年/本月/上个月/yyyy、yyyy年M月、yyyy-M、yyyy/M、完整日期单日、今年M月/去年M月/M月;整串全匹配才命中,「海边2024」仍走关键词);AssetQuery.CapturedFrom/To 时间戳下推(SQLite 左闭右开);搜索栏路由命中日期→时间筛选(标签「时间:2024」,清月份/日与关键词),未命中→原关键词链路;时区跟注入 now 的偏移(首跑差 8h 已修);单测 +14(跨年月边界/变体/非法回落),Snaps 端到端 2 断言(「2024」→42 张库存对账/清空回 85);单测 102+Checks+Snaps+三宿主全绿
- [x] M41 相纸·GPS 提纯:ExifReader 解 GPS IFD(IFD0 0x8825 指针→度分秒 RATIONAL×3+半球引用,南纬/西经记负;ReadLong/ReadRationals 通用化),ExifSummary+AssetRecord+assets 表 geo_lat/geo_lon(重扫 COALESCE 回填);查看器信息面板「位置」行(23.7569°N · 111.2533°E,无坐标行隐藏);单测 +2(半球正负/无 GPS 空值;夹具陷阱:度分秒每值各占一个 RATIONAL 分组,写错分组解析出 42.18);106 用例+Checks+Snaps+三宿主全绿;地图浏览视图留待瓦片方案选型
- [x] M42 包场·片头片尾探测与跳过:IntroSkipper(ffmpeg silencedetect=noise=-50dB:d=2 一次调用,解析离线可测——片头=开头 10s 内起结束 ∈[15s,900s] 的第一段静音,片尾=起点落在 [时长-900s,时长) 的最后一段);播放器本地文件起播后后台探测(网络源/直播/短视频不触发,窗口关闭即取消),自动跳过(设置 IntroAutoSkip 默认开,OpenLocalAsync 单点接线)+「⏭ 跳过片头」按钮(片头内可见);单测 +6(双探测/超限拒/仅片尾/无静音/无时长),117 用例+Checks+Snaps+三宿主全绿;下一集预热连播留待连播里程碑
- [x] M43 包场·字幕中文偏好自动选轨:SubtitlePreference 纯逻辑(简&gt;繁&gt;泛中文,default 加分 forced 降权;找不到中文轨返回 null 保持关闭——外语音频用户按需手开);播放器轨名就绪后自动选中一次,之后手动循环不受扰;单测 +9(变体胜出/default 破平/forced 降权/无中文轨回 null),130 用例+Checks+Snaps+三宿主全绿
- [x] M44 包场·网络影院自动连播:播放器 AttachNext(标题+打开回调)+「⏭ 下一集」按钮(最后一分钟可见)+播完自动连播(设置 AutoNextEpisode 默认开,提前 800ms 触发一次);网络影院分集点击即算相邻集挂给播放器(回调=关当前窗→PlayEpisode 下一集);顺手修 OnWebCardTapped 双执行实缺陷,NetworkCinemaViewModel 暴露 Settings;预热管线(提前 5 分钟后台装载)留待连播里程碑;单测 133+Checks+Snaps+三宿主全绿
- [x] M45 包场·电视同名频道跨源备用线路与失败换线:TVLinePicker 纯逻辑(台名归一去空白/符号/大小写,同源线路排前,上限 3);TVDatabase.GetAllChannels;频道起播即聚合备用线路传入 Shell.PlayLiveTv;播放失败(IPlaybackSession.Failed)→UI 线程关当前窗→用剩余线路递归重开(只换一次防循环);单测 +4(跨源聚合/归一/截断/无备用空),135 用例+Checks+Snaps+三宿主全绿
- [x] M46 卡带·歌词(LRC 旁挂/内嵌):LrcParser 纯逻辑([mm:ss.xx] 多时间戳一行展开+offset 全局偏移+乱序排序+元数据行跳过);LyricsLookup 同目录同名 .lrc 优先→TagLib 内嵌(USLT/LYRICS/©lyr)→带时间戳按同步解析否则整段纯文本;播放器右侧歌词面板逐行高亮(高亮行随节拍翻动,当前行自动滚到面板中部),电台流/无歌词不显示;单测 +7(多时间戳/offset/乱序/旁挂优先/坏音频回 null/fallback 文本),138 用例+Checks+Snaps+三宿主全绿
- [x] M47 卡带·播放统计与歌单导出:tracks 表 play_count/last_played 升列(BumpPlay 播放即计,扫描 Upsert 不冲统计),「最常听」分类芯片(次数降序再按最近);「⬇ 导出歌单」M3U(SaveFilePicker,当前列表 #EXTM3U/#EXTINF 秒数/路径反斜杠归一,M3UWriter 纯逻辑);单测 +2(EXTINF 格式/路径归一/空表头行),145 用例+Checks+Snaps+三宿主全绿
- [x] M48 解析器加固:ExifReader 容忍 GPS-only 库(缺 ExifIFD 不再整体丢弃,LocateExifIfd 保留 tiffStart,各 IFD 读取器负偏移守卫);GetVisibleAssets SELECT 补全 23 列(geo 等新列随库流通,老清单漏列被地图路径抓出);单测 +1 回归锁(GPS-only TIFF 解坐标/相机与时间为空),150 用例;地图浏览视图经评估否决不做(瓦片方案无意义,GPS 提纯与坐标行保留)

- [x] M49 相纸·时间轴年卡拼图形态——2×2 满幅拼贴(UniformGrid 样张 UniformToFill)+标题浮层压角,卡片横向流式排布(WrapPanel;Avalonia WrapPanel 无 Spacing 属性,间距由卡片 Margin 承担)
- [x] M50 包场·海报手动挑选锁定——movies 表 poster_override/artwork_locked 升列;详情页「🖼 换海报/↩ 恢复默认」(FilePicker 本地图片复制进数据目录 posters/,锁定后 TMDB 匹配不再覆写海报/背景,解锁即回落);CinemaMovie.EffectivePoster 统一展示出口(override>TMDB);单测 +5,155 用例+Checks+Snaps+三宿主全绿
- [x] M51 相纸·时间轴拼图自适应布局——CollageLayout 纯逻辑(1 满幅/2 对分/3 一大二小/4 均分,上游「按数量加权拼行」等价);CollageCellViewModel 四槽位(位置跨度可变+样张通知转发,Apply 复用);XAML 显式四格 Grid 绑定(UniformGrid 不支持 RowSpan/ColSpan);单测 +6(四档布局/越界兜底),161 用例全绿
- [x] M52 卡带·均衡器——LibVLCSharp Equalizer 预置循环(关闭→预置 0..N-1→关闭,`Equalizer(preset)`+`MediaPlayer.SetEqualizer/Unset`);播放器「音效」按钮仅 libvlc 会话显示(Arc/MF 内核无 EQ 能力,ShowEq 识别)
- [x] M53 相纸·人脸聚类合并建议——FaceDecode.MergeSuggestions 纯逻辑(簇均值向量相似度落 [阈值-margin, 阈值) 的簇对提示疑似同人,按相似度降序);重扫完成 StatusLine 提示 N 组疑似同人可到人物页合并;单测 +5(近阈值对/无关不扰/多对排序/空与不匹配安全),166 用例+Checks+Snaps+三宿主全绿

- [x] M54 相纸·用户反馈视觉与交互收口——①标题栏左侧接 logo 图标(TitleBar.Icon) ②窗口标题改产品中文名 ③品牌 accent 参数化:CViewThemePreset.Create(accentHex) 让三产品各显品牌色(晨青/绛紫/珊瑚),问 AI/选中/管理按钮走 Accent token 替换黑底 ④单击图片直进查看器(Ctrl/Shift 单击保选中,框选不受扰) ⑤AI 悬浮钮归位窗体右下角(补 Grid.Column=1) ⑥宿主默认浅色主题(ThemeSwitcher 仍可切换);三件套全绿

- [x] M49 相纸·时间轴年卡拼图形态——2×2 满幅拼贴(UniformGrid 样张 UniformToFill)+标题浮层压角,卡片横向流式排布(WrapPanel;注意 Avalonia WrapPanel 无 Spacing 属性,间距由卡片 Margin 承担)
- [x] M50 包场·海报手动挑选锁定——movies 表 poster_override/artwork_locked 升列;详情页「🖼 换海报/↩ 恢复默认」(FilePicker 本地图片复制进数据目录 posters/,锁定后 TMDB 匹配不再覆写海报/背景,解锁即回落);CinemaMovie.EffectivePoster 统一展示出口(override>TMDB);单测 +5(锁定守卫/往返/解锁回落/兜底),155 用例+Checks+Snaps+三宿主全绿

- [x] M90–M98(2026-12-03 连轴)——原型定稿(design/:珊瑚品牌色/标题栏唯一搜索/AI 两入口/单键三态/浅色稿+三态+完整设置页,jsdom 47 断言)+产品缺陷修复包(标题栏搜索清筛选/收藏键防误触/重拉源入口/向导按产品收敛/浅色 accent 随品牌/硬编码中文 i18n/键生成链修复)+音乐馆首页(统计卡/整库随机播放/快速进入/精选/最近在听)+一级目的地导航+电台源芯片(移动端选源闭环)+播放条/播放页收藏键+播放页「问问 AI」(草稿预填)+AI 音乐工具 10→17 件(歌单三件套/在线连播/play_music 整列连播/队列三工具,工具面 78→85)+键盘控制(空格/媒体键)+曲库目录监听自动重扫+播放页音效(EQ)入口+Snaps tv-click 种子时序根修;单测 269 用例 11 工程全绿,Checks 全过,Snaps 全绿
