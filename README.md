# CView

本地优先的照片与媒体库,C# + Avalonia + Semi.Avalonia + Ursa,目标 Windows / Linux / macOS 三端。


## 分层

| 项目 | 职责 |
| --- | --- |
| `CView.Core` | 纯算法:网格布局、缩略图档位、感知哈希;不依赖 UI |
| `CView.Playback` | 播放内核:引擎抽象、ffmpeg 管道、字幕解析;不依赖 UI |
| `CView.Content` | 内容契约:源 → 内容 → 播放目标、搜索、任务接口 |
| `CView.Infrastructure` | 图库 SQLite、平台文件监听、Skia 缩略图渲染 |
| `CView.App` | Avalonia 界面 + MVVM + DI 宿主 |
| `CView.Checks` | 无 UI 断言自测 |

## 构建

需要 .NET 11 SDK。

```sh
dotnet build                                # 构建全部
dotnet run --project src/CView.App          # 启动界面
dotnet run --project tests/CView.Checks     # 逻辑自检
```

## 路线

- [x] M0 骨架:分层 / Semi+Ursa 主题 / DI 宿主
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
- [x] M15 AI 工具面:73 件工具对标 Luma 五模块划分(图库 36/影院 14/网络资源 10/网盘 6/电视 7),三档候选(快速 24/标准 40/深度 73,轮数预算 12/24/48),分级审批(逐项/仅高危/自动;高危=删除、凭据、外部站点 8 件),CMS 直连与体检/重扫走异步分发(10 秒超时);旧免审批开关自动迁移
- [x] M16 人脸聚类:YuNet 检测 + SFace 嵌入端侧管线(用户自备模型导入,12 输出/3 输出双解码对齐 OpenCV 语义,Umeyama 五点对齐 112×112,余弦 0.363 贪心聚类);图库「人物」页分组浏览、命名/合并/忽略,重扫按簇内多数派回填命名,对齐小图落 CloudCache/Faces 缩略即点;解码/对齐/聚类/存储闭环离线可测
- [x] M17 IPTV 深水区:多画面(同 libvlc 核心开多路 MediaPlayer,2×2 网格,HLS-only/上限 4/去重由纯规则把关,点格回全屏单路)、时移(直播 HLS 暂停缓冲、回退 30 秒、回到直播边缘,状态「● 直播/时移 −mm:ss」)、节目提醒(EPG 设提醒、到点横幅去播、过档 1 小时内补提醒、待提醒可取消)
- [x] M18 阿里云盘:OpenAPI 客户端接入 ICloudFileClient(刷新令牌换 access,轮换令牌自动回存账号库;路径按段爬位找 file_id,列目录翻页聚合,下载走临时直链);aliyundrive:// 账号自动归类,云端键 aliyun:// 与 WebDAV/SMB 共享浏览/影院扫描/云缓存播放全管线;请求构造与响应解析离线可测,真实令牌链路用户自备
