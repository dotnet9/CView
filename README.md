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
- [x] M4 IPTV:M3U 择线、XMLTV 节目单、频道窗与现在/接下来(回看录制待后续)
- [x] M5 影院:本地影片扫描、文件名解析、TMDB 刮削、海报详情与播放;WebDAV 客户端(网盘界面聚合待后续)
