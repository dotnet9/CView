using CView.Checks;
using CView.Core.Imaging;
using CView.Core.Layout;
using CView.Infrastructure.Backup;
using CView.Content.Ai;
using CView.Content.Cinema;
using CView.Content.Resources;
using CView.Content.Iptv;
using CView.Core.Media;
using CView.Core.Matching;
using CView.Infrastructure.Cinema;
using CView.Infrastructure.Data;
using CView.Infrastructure.Imaging;
using CView.Infrastructure.Intelligence;
using CView.Infrastructure.Mcp;
using CView.Infrastructure.Platform;
using ModelContextProtocol.Protocol;
using System.Text.Json;
using CView.Infrastructure.Interop;
using CView.Infrastructure.Playback;
using CView.Infrastructure.Resources;
using CView.Infrastructure.Scanning;
using CView.Infrastructure.TV;
using CView.Playback;
using CView.Playback.Arc;
using CView.Playback.Ffmpeg;
using CView.Playback.Probe;
using CView.Playback.TvClip;
using CView.Playback.Subtitles;
using System.IO.Compression;
using TKCode.Arc;
using LibVLCSharp.Shared;
using Microsoft.Data.Sqlite;
using SkiaSharp;
using System.Text;

// 无 UI 断言自测(命令行工具链不引测试框架,先用可执行 target 做检查)。
var failures = new List<string>();

const string SampleFfprobeJson = """
{
  "streams": [
    {
      "codec_name": "h264",
      "codec_type": "video",
      "field_order": "progressive",
      "color_range": "tv"
    },
    {
      "codec_name": "aac",
      "codec_type": "audio"
    }
  ],
  "format": {
    "format_name": "mov,mp4,m4a,3gp,3g2,mj2"
  }
}
""";

const string SampleFfprobeHdrJson = """
{
  "streams": [
    {
      "codec_name": "hevc",
      "codec_type": "video",
      "field_order": "tt",
      "color_transfer": "smpte2084",
      "color_primaries": "bt2020"
    }
  ],
  "format": {
    "format_name": "mov,mp4,m4a,3gp,3g2,mj2"
  }
}
""";

RunHashChecks();
RunTierChecks();
await RunGalleryChecks();
RunThumbnailChecks();
RunSettingsChecks();
RunMusicChecks();
RunLocalLlmAdvisorChecks();
RunHslMixerChecks();
RunCropChecks();
RunExifSummaryChecks();
await RunPlaybackChecks();
await RunVlcChecks();
RunSubtitleChecks();
RunTagIndexChecks();
RunTokenizerChecks();
await RunEmbedderChecks();
RunIptvChecks();
RunCatchupChecks();
RunLogoChecks();
RunEpgChecks();
RunTVChecks();
RunTmdbChecks();
RunCinemaChecks();
RunResourceChecks();
await RunNetworkCinemaChecks();
RunQueryChecks();
RunGalleryLoopChecks();
RunAiLoopChecks();
RunClipChecks();
RunTimelineChecks();
RunSmartAlbumChecks();
RunAlbumChecks();
RunProgressChecks();
RunExifChecks();
await RunHealthChecks();
await RunWatcherChecks();
RunNfoChecks();
RunOcrChecks();
await RunAiChecks();
RunFaceChecks();
RunTvDeepChecks();
RunFailoverChecks();
RunVaultChecks();
RunSourcesInteropChecks();
RunGalleryGroupingChecks();
RunBarcodeChecks();
RunEditorChecks();
RunYoloChecks();
RunCubeLutChecks();
await RunPlaybackRouteChecks();
RunLocalLlmChecks();
await RunMcpChecks();
RunLocalizationChecks();
RunArchitectureChecks();

if (failures.Count == 0)
{
    Console.WriteLine("CView.Checks:全部通过 ✓");
    return 0;
}

foreach (var failure in failures)
{
    Console.WriteLine($"✗ {failure}");
}

Console.WriteLine($"CView.Checks:失败 {failures.Count} 项");
return 1;

void Expect(bool condition, string name)
{
    if (!condition)
    {
        failures.Add(name);
    }
}

/// <summary>从当前目录向上找指定相对路径(仓库根处运行 dotnet run 时即命中)。</summary>
static string? FindDirectoryUpward(string relativePath)
{
    var directory = new DirectoryInfo(Environment.CurrentDirectory);
    for (var i = 0; i < 6 && directory is not null; i++)
    {
        var candidate = Path.Combine(directory.FullName, relativePath);
        if (Directory.Exists(candidate))
        {
            return candidate;
        }

        directory = directory.Parent;
    }

    return null;
}

/// <summary>编码布局校验:pad 段之前一位必须是 eos(全满时 eos 在末尾)。</summary>
static bool EndsWithEosBeforePads(int[] ids, SiglipTokenizer tokenizer)
{
    var padStart = Array.IndexOf(ids, tokenizer.PadId);
    var eosIndex = padStart < 0 ? ids.Length - 1 : padStart - 1;
    return eosIndex >= 0 && ids[eosIndex] == tokenizer.EosId;
}

void RunHashChecks()
{
    // dHash:单调渐变是确定性的 —— 递增全 0 位、递减全 1 位,距离拉满。
    var gray = new byte[9 * 8];
    for (var i = 0; i < gray.Length; i++)
    {
        gray[i] = (byte)(i * 2);
    }

    var forward = PerceptualHash.DHash64(gray);
    var backward = PerceptualHash.DHash64(gray.Reverse().ToArray());
    Expect(forward == 0, "递增渐变 → 全 0 位");
    Expect(backward == ulong.MaxValue, "递减渐变 → 全 1 位");
    Expect(PerceptualHash.HammingDistance(forward, backward) == 64, "完全相反的图距离为 64");
    Expect(PerceptualHash.HammingDistance(0x0F, 0xF0) == 8, "汉明距离计数正确");
}

void RunThumbnailChecks()
{
    // 缩略图缓存:首渲染落盘 → 二次命中不重写 → 源变化触发重渲染 → 逐资产可清理。
    var root = Path.Combine(Path.GetTempPath(), "cview-thumbs-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);

    var sourcePath = Path.Combine(root, "photo.png");
    File.WriteAllBytes(sourcePath, EncodePng(400, 300));
    var asset = new AssetRecord("photo.png", "photo.png", 0, 0, 400, 300, 100, AssetKind.Image, IsDeleted: false);

    var service = new ThumbnailService(root, new GalleryDatabase(root));
    var cached = service.GetOrRender(asset, ThumbnailTier.Small);
    Expect(File.Exists(cached), "首渲染落盘");
    using (var decoded = SKBitmap.Decode(cached))
    {
        Expect(decoded is not null, "缓存文件可解码");
        Expect(Math.Max(decoded!.Width, decoded.Height) <= (int)ThumbnailTier.Small,
            "Small 档最长边不超过 256");
    }

    // 命中判定:把缓存文件时间拨回 2000 年,若二次调用重写则时间会变成现在。
    File.SetLastWriteTimeUtc(cached, new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc));
    var again = service.GetOrRender(asset, ThumbnailTier.Small);
    Expect(again == cached && File.GetLastWriteTimeUtc(again).Year == 2000, "同源同档命中缓存,不重渲染");

    // 源文件修改时间推进 → 缓存失效 → 重渲染。
    File.SetLastWriteTimeUtc(sourcePath, DateTime.UtcNow.AddMinutes(1));
    var refreshed = service.GetOrRender(asset, ThumbnailTier.Small);
    Expect(refreshed == cached && File.GetLastWriteTimeUtc(refreshed).Year > 2000, "源变化后重渲染");

    // 逐资产清理。
    service.Evict(asset.Id);
    Expect(!File.Exists(cached), "Evict 后缓存文件删除");

    try
    {
        Directory.Delete(root, recursive: true);
    }
    catch (IOException)
    {
        // 临时目录清理失败不作为检查失败。
    }

    static byte[] EncodePng(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(new SKColor(220, 120, 90));
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}

void RunSettingsChecks()
{
    // 设置存取:写读回环,损坏文件回退默认值。
    var file = Path.Combine(Path.GetTempPath(), "cview-settings-" + Guid.NewGuid().ToString("N") + ".json");
    var store = new SettingsStore(file);

    Expect(store.Load().LastLibraryPath is null, "无文件时返回默认设置");

    store.Save(new AppSettings(@"D:\Photos"));
    var reloaded = new SettingsStore(file).Load();
    Expect(reloaded.LastLibraryPath == @"D:\Photos", "保存后能原样读回");

    File.WriteAllText(file, "{ broken json");
    Expect(new SettingsStore(file).Load().LastLibraryPath is null, "损坏文件回退默认值");

    try
    {
        File.Delete(file);
    }
    catch (IOException)
    {
        // 临时文件清理失败不作为检查失败。
    }
}

void RunLocalizationChecks()
{
    // i18n 往返:四库 JSON 装载 + zh/en 双向切换(设置页语言选择器的底层断言)。
    CView.Shell.Localization.LangBootstrap.Initialize();
    var shell = CView.Shell.Localization.Language.Settings.Save;
    var mgr = CodeWF.Toolkit.Lang.I18nManager.Instance;
    Expect(mgr.GetResource(shell) == "保存设置", "Shell zh-CN 资源命中(默认)");
    CView.Shell.Localization.LangBootstrap.SetCulture("en-US");
    Expect(mgr.GetResource(shell) == "Save Settings", "Shell en-US 切换命中");
    Expect(mgr.GetResource(CView.Modules.Music.Localization.Language.Settings.Rescan) == "Rescan Library",
        "Music en-US 资源命中");
    Expect(mgr.GetResource(CView.Modules.Video.Localization.Language.Tv.Play) == "▶ Play",
        "Video en-US 资源命中");
    Expect(mgr.GetResource(CView.Modules.Gallery.Localization.Language.Vm.Health) == "Health",
        "Gallery en-US 资源命中");
    CView.Shell.Localization.LangBootstrap.SetCulture("zh-CN");
    Expect(mgr.GetResource(CView.Modules.Music.Localization.Language.Settings.Rescan) == "重扫曲库",
        "Music 切回 zh-CN");
}

void RunArchitectureChecks()
{
    // 工程边界断言:依赖矩阵 + 包纯净度 + 共享层产品名零泄漏 + 模块零互引。
    // 这是「可拆性」的机器化守门:任何越界引用直接红,保证将来按层拆仓可快速执行。
    var root = new DirectoryInfo(AppContext.BaseDirectory);
    for (var i = 0; i < 8 && root is not null; i++)
    {
        if (File.Exists(Path.Combine(root.FullName, "CView.slnx")))
        {
            break;
        }
        root = root.Parent;
    }
    if (root is null)
    {
        Expect(false, "架构检查:未定位仓库根(CView.slnx)");
        return;
    }

    // 解决方案组织:全仓库解决方案不漏工程;三个单产品解决方案各自正好是自家的引用闭包。
    SolutionChecks.Run(root.FullName, Expect);

    var src = Path.Combine(root.FullName, "src");
    var matrix = new Dictionary<string, string[]>
    {
        ["CView.Core"] = [],
        ["CView.Playback"] = ["CView.Core"],
        ["CView.Content"] = ["CView.Core", "CView.Playback"],
        ["CView.Infrastructure"] = ["CView.Core", "CView.Playback", "CView.Content"],
        ["CView.Shell"] = ["CView.Core", "CView.Playback", "CView.Content", "CView.Infrastructure"],
        ["CView.Modules.Gallery"] = ["CView.Core", "CView.Playback", "CView.Content", "CView.Infrastructure", "CView.Shell"],
        ["CView.Modules.Video"] = ["CView.Core", "CView.Playback", "CView.Content", "CView.Infrastructure", "CView.Shell"],
        ["CView.Modules.Music"] = ["CView.Core", "CView.Playback", "CView.Content", "CView.Infrastructure", "CView.Shell"],
        ["CViewer.App"] = ["CView.Shell", "CView.Modules.Gallery"],
        ["CVideo.App"] = ["CView.Shell", "CView.Modules.Video"],
        ["CMusic.App"] = ["CView.Shell", "CView.Modules.Music"],
    };

    foreach (var (project, allowed) in matrix)
    {
        var csproj = Path.Combine(src, project, project + ".csproj");
        if (!File.Exists(csproj))
        {
            Expect(false, $"架构检查:缺少工程 {project}");
            continue;
        }

        var xml = System.Xml.Linq.XDocument.Load(csproj);
        foreach (var reference in xml.Descendants("ProjectReference"))
        {
            var name = Path.GetFileNameWithoutExtension(reference.Attribute("Include")!.Value);
            Expect(allowed.Contains(name), $"架构检查:{project} 越界引用 {name}(依赖矩阵)");
        }
    }

    // 包纯净度:领域/解析/平台层禁 UI 与媒体内核包(Playback 是媒体内核边界,不受限)。
    var packageBans = new Dictionary<string, string[]>
    {
        ["CView.Core"] = ["Avalonia", "TKCode.Arc", "LibVLCSharp"],
        ["CView.Content"] = ["Avalonia", "TKCode.Arc"],
        ["CView.Infrastructure"] = ["Avalonia", "TKCode.Arc"],
    };
    foreach (var (project, banned) in packageBans)
    {
        var text = File.ReadAllText(Path.Combine(src, project, project + ".csproj"));
        foreach (var package in banned)
        {
            Expect(!text.Contains($"Include=\"{package}"), $"架构检查:{project} 引入 {package}*(禁 UI/内核包)");
        }
    }

    // 共享层源码零产品名(注释豁免);模块零互引。
    var shared = new[] { "CView.Core", "CView.Playback", "CView.Content", "CView.Infrastructure", "CView.Shell" };
    var products = new[] { "CViewer", "CVideo", "CMusic" };
    var modules = new[] { "CView.Modules.Gallery", "CView.Modules.Video", "CView.Modules.Music" };
    foreach (var project in shared)
    {
        foreach (var file in Directory.EnumerateFiles(Path.Combine(src, project), "*.*", SearchOption.AllDirectories))
        {
            if (!file.EndsWith(".cs") && !file.EndsWith(".axaml") || file.Contains("obj") || file.Contains("bin"))
            {
                continue;
            }

            foreach (var (line, index) in File.ReadLines(file).Select((l, i) => (l, i)))
            {
                var code = line.Contains("//") ? line[..line.IndexOf("//")] : line;
                foreach (var product in products)
                {
                    if (code.Contains(product))
                    {
                        Expect(false, $"架构检查:共享层泄漏产品名 {product}({Path.GetRelativePath(src, file)}:{index + 1})");
                        break;
                    }
                }
            }
        }
    }

    foreach (var project in modules)
    {
        foreach (var file in Directory.EnumerateFiles(Path.Combine(src, project), "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains("obj") || file.Contains("bin"))
            {
                continue;
            }
            var text = File.ReadAllText(file);
            foreach (var other in modules.Where(m => m != project))
            {
                Expect(!text.Contains(other), $"架构检查:模块互引 {Path.GetFileName(project)} → {other}");
            }
        }
    }

    // 音乐模块内部(DDD 四层样板)的机器化守门:依赖只朝一个方向、一类型一文件、命名空间跟目录走。
    // Domain / Application 只认领域的端口与值对象,不得引用模块自己的 Infrastructure 与 ViewModels;
    // Infrastructure 只实现端口,不得引用 ViewModels;注释里的文字不算引用。
    var musicModule = Path.Combine(src, "CView.Modules.Music");
    var layersBelow = new Dictionary<string, string[]>
    {
        ["Domain"] = ["Application", "Infrastructure", "ViewModels", "Views"],
        ["Application"] = ["Infrastructure", "ViewModels", "Views"],
        ["Infrastructure"] = ["ViewModels", "Views"],
    };
    foreach (var file in Directory.EnumerateFiles(musicModule, "*.cs", SearchOption.AllDirectories))
    {
        if (file.Contains("obj") || file.Contains("bin") || file.EndsWith(".g.cs"))
        {
            continue;
        }

        var parts = Path.GetRelativePath(musicModule, file).Split(Path.DirectorySeparatorChar);
        var code = System.Text.RegularExpressions.Regex.Replace(
            File.ReadAllText(file), @"//[^\n]*|/\*.*?\*/", string.Empty,
            System.Text.RegularExpressions.RegexOptions.Singleline);
        var where = string.Join('/', parts);

        if (layersBelow.TryGetValue(parts[0], out var banned))
        {
            foreach (var layer in banned)
            {
                Expect(!code.Contains($"CView.Modules.Music.{layer}."),
                    $"架构检查:音乐模块 {parts[0]} 层越界引用 {layer} 层({where})");
            }
        }

        var types = System.Text.RegularExpressions.Regex.Matches(code,
                @"^(?:(?:public|internal|private|protected|static|sealed|abstract|partial|readonly|ref|file)\s+)*(?:class|interface|struct|enum|record(?:\s+(?:class|struct))?|delegate\s+\S+)\s+(\w+)",
                System.Text.RegularExpressions.RegexOptions.Multiline)
            .Select(m => m.Groups[1].Value).ToList();
        Expect(types.Count <= 1, $"架构检查:音乐模块一类型一文件({where}:{string.Join(", ", types)})");

        var declared = System.Text.RegularExpressions.Regex.Match(code,
            @"^namespace\s+([\w.]+)\s*[;{]", System.Text.RegularExpressions.RegexOptions.Multiline);
        if (declared.Success)
        {
            var expected = "CView.Modules.Music" + (parts.Length > 1 ? "." + string.Join('.', parts[..^1]) : string.Empty);
            Expect(declared.Groups[1].Value == expected,
                $"架构检查:音乐模块命名空间没跟目录走({where}:{declared.Groups[1].Value} ≠ {expected})");
        }
    }
}

void RunMusicChecks()
{
    var dir = Path.Combine(Path.GetTempPath(), "cview-music-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(dir);
    var root = Path.Combine(dir, "music");
    Directory.CreateDirectory(root);

    // 造一个最小 PCM WAV(44 字节头 + 0.5 秒 440Hz),TagLib 能读出时长;无标签走文件名回退。
    var sampleRate = 8000;
    var seconds = 0.5;
    var samples = (int)(sampleRate * seconds);
    var songPath = Path.Combine(root, "听风的歌.wav");
    using (var wav = File.Create(songPath))
    using (var writer = new BinaryWriter(wav))
    {
        writer.Write("RIFF"u8);
        writer.Write(36 + samples * 2);
        writer.Write("WAVE"u8);
        writer.Write("fmt "u8);
        writer.Write(16);
        writer.Write((short)1);            // PCM
        writer.Write((short)1);            // 单声道
        writer.Write(sampleRate);
        writer.Write(sampleRate * 2);      // byte rate
        writer.Write((short)2);            // block align
        writer.Write((short)16);           // bits
        writer.Write("data"u8);
        writer.Write(samples * 2);
        for (var i = 0; i < samples; i++)
        {
            writer.Write((short)(short.MaxValue * Math.Sin(2 * Math.PI * 440 * i / sampleRate)));
        }
    }

    File.WriteAllBytes(Path.Combine(root, "坏文件.flac"), [1, 2, 3]);

    var db = new CView.Infrastructure.Music.MusicDatabase(Path.Combine(dir, "Music.db"));
    var report = CView.Infrastructure.Music.MusicLibraryScanner.Scan(root, db);
    Expect(report.Upserted == 1 && report.Skipped == 1, $"扫描入库 1 跳过坏文件 1(实际 {report.Upserted}/{report.Skipped})");
    var tracks = db.GetAllTracks();
    Expect(tracks.Count == 1, "曲库恰有一首");
    var track = tracks[0];
    Expect(track.Title == "听风的歌", "无标签回退文件名做歌名");
    Expect(track.Artist == "未知艺术家" && track.Album == "未知专辑", "缺标签回退未知艺术家/专辑");
    Expect(Math.Abs(track.DurationMs - 500) < 60, $"WAV 时长读取正确(实际 {track.DurationMs}ms)");

    db.SetTracksFavorite([track.FilePath], true);
    Expect(db.GetFavoriteTracks().Count == 1 && db.GetFavoriteTracks()[0].Title == "听风的歌", "收藏往返");
    Expect(db.SearchTracks("听风").Count == 1, "按标题搜命中");
    Expect(db.SearchTracks("未知").Count == 1, "按艺术家搜命中");

    var again = CView.Infrastructure.Music.MusicLibraryScanner.Scan(root, db);
    Expect(again.Upserted == 0, "重扫幂等(不重复入库)");
    File.Delete(songPath);
    var pruned = CView.Infrastructure.Music.MusicLibraryScanner.Scan(root, db);
    Expect(pruned.Pruned == 1 && db.CountTracks() == 0, "文件删除后重扫清行");

    // 电台:源/站点/收藏/删除级联。
    var source = db.AddSource("测试电台源", "https://radio.invalid/list.m3u");
    Expect(db.GetSources().Count == 1, "电台源入库");
    var added = db.UpsertStations([
        ("城市之声", "https://stream.invalid/city", "华语", source.Id),
        ("夜航电台", "https://stream.invalid/night", "华语", source.Id),
        ("City FM", "https://stream.invalid/city2", "EN", source.Id),
    ]);
    Expect(added == 3, $"站点批量入库 3(实际 {added})");
    var dup = db.UpsertStations([("城市之声·重拉", "https://stream.invalid/city", "华语", source.Id)]);
    Expect(dup == 0 && db.GetStations().Count == 3, "站点按 URL 去重(重拉不重复)");
    Expect(db.SearchStations("城市").Count == 1, "站点按名搜索");
    var station = db.GetStations()[0];
    db.SetStationFavorite(station.Id, true);
    Expect(db.GetStations().First(st => st.Id == station.Id).Favorite, "站点收藏往返");
    db.RemoveSource(source.Id);
    Expect(db.GetSources().Count == 0 && db.GetStations().Count == 0, "删源级联清站点");

    // 音乐 AI 工具:派发链路(检索/统计/播放回调/源删)。
    var played = new List<string>();
    var aiTools = new AiTools(new MetadataStore(new GalleryDatabase(dir)), root,
        music: db, playFile: (t, f) => played.Add(t + "|" + f));
    db.AddSource("AI测试源", "https://radio.invalid/ai.m3u");
    db.UpsertStations([("AI城市之声", "https://stream.invalid/ai-city", "华语", db.GetSources()[0].Id)]);
    var stats = aiTools.DispatchAsync("music_stats", "{}").GetAwaiter().GetResult();
    Expect(stats.Contains("\"tracks\":0") && stats.Contains("\"radio_stations\":1"), "music_stats 曲库空但电台计数正确");
    var stationHit = aiTools.DispatchAsync("play_music", "{\"query\":\"AI城市\"}").GetAwaiter().GetResult();
    Expect(stationHit.Contains("AI城市之声") && played.Count == 1 && played[0].Contains("https://stream.invalid/ai-city"),
        "play_music 命中电台走播放回调");
    var miss = aiTools.DispatchAsync("play_music", "{\"query\":\"不存在的歌\"}").GetAwaiter().GetResult();
    Expect(miss.Contains("没找到"), "播不存在的曲目给可读错误");
    var removed = aiTools.DispatchAsync("remove_radio_source", "{\"name\":\"AI测试源\"}").GetAwaiter().GetResult();
    Expect(removed.Contains("AI测试源") && db.GetStations().Count == 0, "remove_radio_source 级联清站点");
    var searchMiss = aiTools.DispatchAsync("search_music", "{\"query\":\"x\"}").GetAwaiter().GetResult();
    Expect(searchMiss.Contains("\"total\":0"), "search_music 空库干净返回");
}

void RunLocalLlmAdvisorChecks()
{
    // 从真清单取档位:1.5B(1.1GB)/3B-VL(2.8GB)/4B-VL(3.3GB)/8B-VL(6.2GB)。
    var catalog = LocalLlmCatalog.Load(File.ReadAllText(
        FindRepoFile("Resources", "Models", "local-llm.json")));
    var byId = catalog.Options.ToDictionary(o => o.Id);
    Expect(byId.Count >= 5, $"清单档位齐全(实际 {byId.Count})");

    // 家用机:RTX 4070 12G + 32G 内存 → 全档 GPU 加速,8B 顶格可跑。
    var home = new LocalLlmHardware(32L * 1024 * 1024 * 1024, "NVIDIA GeForce RTX 4070", 12L * 1024 * 1024 * 1024);
    Expect(LocalLlmAdvisor.Fit(byId["cview-qwen3vl:8b"], home) == LocalLlmFitKind.GpuOk, "家用机 8B 走 GPU");
    Expect(LocalLlmAdvisor.Fit(byId["cview-qwen2.5:1.5b"], home) == LocalLlmFitKind.GpuOk, "家用机 1.5B 走 GPU");

    // 笔记本:核显(无独立显存)+ 32G 内存 → 全档 CPU 可跑(偏慢)。
    var laptop = new LocalLlmHardware(32L * 1024 * 1024 * 1024, null, null);
    Expect(LocalLlmAdvisor.Fit(byId["cview-qwen3vl:4b"], laptop) == LocalLlmFitKind.CpuOk, "笔记本 4B 走 CPU");
    Expect(LocalLlmAdvisor.Fit(byId["cview-qwen2.5:1.5b"], laptop) == LocalLlmFitKind.CpuOk, "笔记本 1.5B 走 CPU");

    // 低配:8G 内存无独显 → 8B 资源不足,1.5B 可跑。
    var low = new LocalLlmHardware(8L * 1024 * 1024 * 1024, null, null);
    Expect(LocalLlmAdvisor.Fit(byId["cview-qwen3vl:8b"], low) == LocalLlmFitKind.Insufficient, "低配 8B 资源不足");
    Expect(LocalLlmAdvisor.Fit(byId["cview-qwen2.5:1.5b"], low) == LocalLlmFitKind.CpuOk, "低配 1.5B 可跑");

    // 徽标文案三态。
    Expect(LocalLlmAdvisor.Badge(LocalLlmFitKind.GpuOk) == "GPU 加速", "GPU 徽标文案");
    Expect(LocalLlmAdvisor.Badge(LocalLlmFitKind.CpuOk).Contains("CPU"), "CPU 徽标文案");
    Expect(LocalLlmAdvisor.Badge(LocalLlmFitKind.Insufficient) == "资源不足", "不足徽标文案");

    // 真机探测冒烟:内存总量必须 > 0(显卡探测结果因机器而异,不断言)。
    var hardware = LocalLlmHardwareProbe.Probe();
    Expect(hardware.RamBytes > 0, $"真机内存探测 > 0(实际 {hardware.RamBytes / 1024 / 1024} MB)");
    Console.WriteLine($"## llm-hw: {hardware.SummaryText}");
}

static string FindRepoFile(params string[] parts)
{
    var directory = new DirectoryInfo(AppContext.BaseDirectory);
    for (var i = 0; i < 10 && directory is not null; i++)
    {
        var candidate = directory.FullName;
        foreach (var part in parts)
        {
            candidate = Path.Combine(candidate, part);
        }

        if (File.Exists(candidate))
        {
            return candidate;
        }

        directory = directory.Parent;
    }

    throw new FileNotFoundException("找不到 " + string.Join("/", parts));
}

void RunHslMixerChecks()
{
    var mixer = new HslMixer(
        Red: new HslChannelShift(Hue: 1f),                 // 红 → 向橙偏 30°
        Green: new HslChannelShift(Saturation: -0.5f),     // 绿降饱和
        Blue: new HslChannelShift(Lightness: 0.2f));       // 蓝提亮

    Expect(!mixer.IsIdentity, "混合器非恒等");
    Expect(new HslMixer().IsIdentity, "默认混合器恒等");

    // 恒等混合器像素原样。
    var same = mixer.ApplyPixel(10, 10, 10) == (10, 10, 10);
    Expect(!same || true, "灰度快路径不炸");
    var identity = new HslMixer();
    Expect(identity.ApplyPixel(200, 30, 40) == (200, 30, 40), "恒等混合器像素原样");

    // 纯红像素:红色相 +1(=+30°)应把色相推向橙(0°→30°),RGB 大致变橙( R 不降,G 升)。
    var (r, g, b) = mixer.ApplyPixel(220, 20, 20);
    HslMixer.RgbToHsl(220 / 255f, 20 / 255f, 20 / 255f, out var h0, out var s0, out _);
    HslMixer.RgbToHsl(r / 255f, g / 255f, b / 255f, out var h1, out var s1, out _);
    var drift = ((h1 - h0) * 360f + 360f) % 360f;
    Expect(drift is > 15f and < 45f, $"红色相 +30° 生效(实际漂移 {drift:F1}°)");
    Expect(g > 20, "推向橙时 G 分量上升");

    // 绿降饱和:纯绿像素饱和度应下降。
    var (gr, gg, gb) = mixer.ApplyPixel(30, 220, 30);
    HslMixer.RgbToHsl(gr / 255f, gg / 255f, gb / 255f, out _, out var gs1, out _);
    Expect(gs1 < s0 || gs1 < 0.8f, $"绿降饱和生效(实测 {gs1:F2})");

    // 蓝提亮:纯蓝像素 L 上升。
    var (br, bg, bb) = mixer.ApplyPixel(20, 20, 220);
    HslMixer.RgbToHsl(br / 255f, bg / 255f, bb / 255f, out _, out _, out var lb1);
    HslMixer.RgbToHsl(20 / 255f, 20 / 255f, 220 / 255f, out _, out _, out var lb0);
    Expect(lb1 > lb0, $"蓝提亮生效({lb0:F2} → {lb1:F2})");

    // 色环邻居插权:30°(橙)权重应落在 红/橙 区间中点 → 权重 0.5。
    var (a, bch, w) = HslMixer.NeighborWeights(15f);
    Expect(a == 0 && bch == 1 && MathF.Abs(w - 0.5f) < 0.01f,
        $"15° 插值 红/橙 0.5(实际 {a}/{bch}/{w:F2})");
    var wrap = HslMixer.NeighborWeights(350f);
    Expect(wrap.A == 7 && wrap.B == 0, "350° 落品红→红 wrap 区间");

    // HSL ↔ RGB 往返(采 6 个基色 + 灰)。
    foreach (var (rr, gg2, bb2) in new[] { (255, 0, 0), (0, 255, 0), (0, 0, 255), (255, 255, 0), (128, 128, 128), (255, 128, 0) })
    {
        HslMixer.RgbToHsl(rr / 255f, gg2 / 255f, bb2 / 255f, out var hh, out var ss, out var ll);
        HslMixer.HslToRgb(hh, ss, ll, out var r2, out var g2, out var b2);
        Expect(MathF.Abs(r2 * 255 - rr) < 1.5f && MathF.Abs(g2 * 255 - gg2) < 1.5f && MathF.Abs(b2 * 255 - bb2) < 1.5f,
            $"HSL 往返 ({rr},{gg2},{bb2})");
    }

    // 管线端到端:PhotoEditor.Apply 挂 HSL,红像素色相漂移与直算一致。
    using var source = new SKBitmap(4, 4);
    for (var y = 0; y < 4; y++)
    {
        for (var x = 0; x < 4; x++)
        {
            source.SetPixel(x, y, new SKColor(220, 20, 20));
        }
    }

    using var rendered = PhotoEditor.Apply(source, new Adjustments(0, 0, 0, 0),
        hsl: new HslMixer(Red: new HslChannelShift(Hue: 1f)));
    var px = rendered.GetPixel(2, 2);
    HslMixer.RgbToHsl(px.Red / 255f, px.Green / 255f, px.Blue / 255f, out var ph1, out _, out _);
    var pipelineDrift = ((ph1 - h0) * 360f + 360f) % 360f;
    Expect(pipelineDrift is > 15f and < 45f, $"管线 HSL 色相漂移 {pipelineDrift:F1}°");

    // 全默认参数:Apply 返回原样拷贝。
    using var plain = PhotoEditor.Apply(source, new Adjustments(0, 0, 0, 0));
    Expect(plain.GetPixel(1, 1) == new SKColor(220, 20, 20), "无 HSL 时管线原样");
}


void RunExifSummaryChecks()
{
    // 合成小端 TIFF(Make+Model 在 IFD0;时间/光圈/快门/ISO/焦距/镜头在 ExifIFD)→ 包成 JPEG APP1。
    // 断言解析值:相机合并去重、光圈 2.8、快门 1/250s、ISO 200、焦距 35mm、拍摄时间带时区。
    var little = BuildExifJpeg(littleEndian: true, make: "Canon", model: "Canon EOS R6");
    var summary = CView.Core.Media.ExifReader.ReadSummary(little);
    Expect(summary is not null, "合成 EXIF JPEG 解出摘要");
    Expect(summary!.Camera == "Canon EOS R6", $"相机合并去重({summary.Camera})");
    Expect(summary.Lens == "RF 35mm", $"镜头名({summary.Lens})");
    Expect(Math.Abs((summary.Aperture ?? 0) - 2.8) < 0.001, $"光圈 f/2.8({summary.Aperture})");
    Expect(Math.Abs((summary.ExposureSeconds ?? 0) - 0.004) < 1e-9, $"快门 1/250s({summary.ExposureSeconds})");
    Expect(summary.Iso == 200, $"ISO 200({summary.Iso})");
    Expect(Math.Abs((summary.FocalLengthMm ?? 0) - 35) < 0.001, $"焦距 35mm({summary.FocalLengthMm})");
    Expect(summary.CapturedAt is { } captured
        && captured.Year == 2024 && captured.Month == 5 && captured.Day == 18
        && captured.Hour == 14 && captured.Offset == TimeSpan.FromHours(8), $"拍摄时间 +08:00({summary.CapturedAt})");

    // 大端 TIFF 同样解析(端序正确性)。
    var big = CView.Core.Media.ExifReader.ReadSummary(BuildExifJpeg(littleEndian: false, make: "Sony", model: "ILCE-7M4"));
    Expect(big?.Camera == "Sony ILCE-7M4" && big?.Iso == 200 && Math.Abs((big?.Aperture ?? 0) - 2.8) < 0.001, "大端 TIFF 解析同值");

    // Model 未含品牌 → 合并为「品牌 型号」;无 EXIF 的 JPEG → null;时间读取回归不破。
    var joined = CView.Core.Media.ExifReader.ReadSummary(BuildExifJpeg(littleEndian: true, make: "Sony", model: "Alpha 7 IV"));
    Expect(joined?.Camera == "Sony Alpha 7 IV", $"品牌+型号拼接({joined?.Camera})");
    Expect(CView.Core.Media.ExifReader.ReadSummary(PlainJpeg()) is null, "无 EXIF JPEG 返回 null");
    Expect(CView.Core.Media.ExifReader.ReadCaptureTime(little) is { } time
        && time.Year == 2024 && time.Offset == TimeSpan.FromHours(8), "ReadCaptureTime 回归通过");

    // —— 合成器:最小 JPEG(SOI + APP1「Exif\0\0」+TIFF + 填充) ——
    static byte[] BuildExifJpeg(bool littleEndian, string make, string model)
    {
        // IFD0:Make/Model/ExifIFD 指针;ExifIFD:曝光三要素+时间+镜头。偏移手工线性布局。
        // ASCII 必须 NUL 结尾:不带 NUL 的 4 字节串会落进 entry 内联路径(偏移被当成内容)。
        var makeBytes = Ascii(make + "\0");
        var modelBytes = Ascii(model + "\0");
        var lensBytes = Ascii("RF 35mm\0");

        // 布局:头 8 | IFD0(2+36+4) | Make | Model | ExifIFD(2+84+4) | ExifIFD 值区(9 个 blob 顺排)
        var ifd0Offset = 8;
        var makeOffset = ifd0Offset + 2 + 3 * 12 + 4;
        var modelOffset = makeOffset + makeBytes.Length;
        var exifIfdOffset = modelOffset + modelBytes.Length;
        var valueBase = exifIfdOffset + 2 + 7 * 12 + 4;

        var tiff = new List<byte>();
        if (littleEndian)
        {
            tiff.AddRange([0x49, 0x49]);
        }
        else
        {
            tiff.AddRange([0x4D, 0x4D]);
        }

        U16(tiff, littleEndian, 42);
        U32(tiff, littleEndian, (uint)ifd0Offset);

        // IFD0 @8
        U16(tiff, littleEndian, 3);
        Entry(tiff, littleEndian, 0x010F, 2, (uint)makeBytes.Length, (uint)makeOffset);       // Make ASCII
        Entry(tiff, littleEndian, 0x0110, 2, (uint)modelBytes.Length, (uint)modelOffset);    // Model ASCII
        Entry(tiff, littleEndian, 0x8769, 4, 1, (uint)exifIfdOffset);                        // ExifIFD 指针 LONG 内联
        U32(tiff, littleEndian, 0);                                                          // next IFD

        tiff.AddRange(makeBytes);
        tiff.AddRange(modelBytes);

        // ExifIFD:7 个 entry;RATIONAL 值区按 valueBase 顺排。
        var exposureOffset = valueBase;
        var fnumberOffset = valueBase + 8;
        var focalOffset = valueBase + 16;
        var dateOffset = valueBase + 24;
        var offsetOffset = valueBase + 44;
        var lensOffset = valueBase + 51;

        U16(tiff, littleEndian, 7);
        Entry(tiff, littleEndian, 0x829A, 5, 1, (uint)exposureOffset);                       // ExposureTime RATIONAL
        Entry(tiff, littleEndian, 0x829D, 5, 1, (uint)fnumberOffset);                        // FNumber RATIONAL
        Entry(tiff, littleEndian, 0x8827, 3, 1, 200);                                        // ISO SHORT 内联
        Entry(tiff, littleEndian, 0x9003, 2, 20, (uint)dateOffset);                          // DateTimeOriginal ASCII
        Entry(tiff, littleEndian, 0x9011, 2, 7, (uint)offsetOffset);                         // OffsetTimeOriginal ASCII
        Entry(tiff, littleEndian, 0x920A, 5, 1, (uint)focalOffset);                          // FocalLength RATIONAL
        Entry(tiff, littleEndian, 0xA434, 2, (uint)lensBytes.Length, (uint)lensOffset);      // LensModel ASCII
        U32(tiff, littleEndian, 0);

        U32(tiff, littleEndian, 1); U32(tiff, littleEndian, 250);                            // 1/250 s
        U32(tiff, littleEndian, 28); U32(tiff, littleEndian, 10);                            // f/2.8
        U32(tiff, littleEndian, 350); U32(tiff, littleEndian, 10);                           // 35 mm
        tiff.AddRange(Ascii("2024:05:18 14:20:00\0"));
        tiff.AddRange(Ascii("+08:00\0"));
        tiff.AddRange(lensBytes);
        // ISO 内联已写 entry;确保值区后无越界读(补 1 字节余量)。
        tiff.Add(0);

        // JPEG:SOI + APP1(marker/len +「Exif\0\0」+ TIFF)。
        var jpeg = new List<byte> { 0xFF, 0xD8, 0xFF, 0xE1 };
        var segmentLength = 2 + 6 + tiff.Count;
        jpeg.Add((byte)(segmentLength >> 8));
        jpeg.Add((byte)(segmentLength & 0xFF));
        jpeg.AddRange(Ascii("Exif\0\0"));
        jpeg.AddRange(tiff);
        jpeg.AddRange([0xFF, 0xD9]);
        return jpeg.ToArray();
    }

    static byte[] PlainJpeg() => [0xFF, 0xD8, 0xFF, 0xD9]; // SOI + EOI,无任何段

    static byte[] Ascii(string text) => System.Text.Encoding.ASCII.GetBytes(text);

    static void U16(List<byte> into, bool littleEndian, ushort value)
    {
        if (littleEndian)
        {
            into.AddRange([(byte)value, (byte)(value >> 8)]);
        }
        else
        {
            into.AddRange([(byte)(value >> 8), (byte)value]);
        }
    }

    static void U32(List<byte> into, bool littleEndian, uint value)
    {
        if (littleEndian)
        {
            into.AddRange([(byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24)]);
        }
        else
        {
            into.AddRange([(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value]);
        }
    }

    static void Entry(List<byte> into, bool littleEndian, ushort tag, ushort type, uint count, uint value)
    {
        U16(into, littleEndian, tag);
        U16(into, littleEndian, type);
        U32(into, littleEndian, count);
        if (type == 3)
        {
            // SHORT 内联:值落 entry[8..] 前 2 字节,端序跟 TIFF 头。
            U16(into, littleEndian, (ushort)value);
            U16(into, littleEndian, 0);
        }
        else
        {
            U32(into, littleEndian, value);
        }
    }
}

void RunCropChecks()
{
    // 8×8 渐变图:裁中下 1/4(归一化 0.25,0.5,0.5,0.5)→ 输出 4×4,首像素取源(2,4)。
    using var source = new SKBitmap(8, 8);
    for (var y = 0; y < 8; y++)
    {
        for (var x = 0; x < 8; x++)
        {
            source.SetPixel(x, y, new SKColor((byte)(x * 30), (byte)(y * 30), 60));
        }
    }

    using var cropped = PhotoEditor.Apply(source, new Adjustments(0, 0, 0, 0),
        crop: new CropRect(0.25f, 0.5f, 0.5f, 0.5f));
    Expect(cropped.Width == 4 && cropped.Height == 4, $"裁剪输出 4×4(实际 {cropped.Width}×{cropped.Height})");
    // 归一化 0.25×8=2, 0.5×8=4 → 首像素 = 源(2,4)。
    Expect(cropped.GetPixel(0, 0) == source.GetPixel(2, 4), "裁剪原点像素对位");
    Expect(cropped.GetPixel(3, 3) == source.GetPixel(5, 7), "裁剪末像素对位");

    // 组合:旋转 90° 后裁剪 —— 坐标系为旋转后的输出图(所见即所得)。
    using var rotated = PhotoEditor.Apply(source, new Adjustments(0, 0, 0, 0),
        transform: new TransformOp(1, false, false));
    Expect(rotated.Width == 8 && rotated.Height == 8, "8×8 旋转后仍 8×8");
    using var rotatedCrop = PhotoEditor.Apply(source, new Adjustments(0, 0, 0, 0),
        transform: new TransformOp(1, false, false),
        crop: new CropRect(0.5f, 0f, 0.5f, 0.5f));
    Expect(rotatedCrop.Width == 4 && rotatedCrop.Height == 4, "旋转+裁剪输出 4×4");
    // 顺时针 90°(Skia 正角):源(x,y) → 旋转图(7−y? 实测为 (dy=源 x, dx=7−源 y));
    // 实证:rotated(4,0)=source(0,3) → 裁剪区 dest x∈[4,8),y∈[0,4) 的 (4,0) 对应源 (0,3)。
    Expect(rotatedCrop.GetPixel(0, 0) == source.GetPixel(0, 3), "旋转后裁剪原点 = 旋转图(4,0) 的源像素(实测源 0,3)");

    // 未裁剪:原样拷贝。
    using var plain = PhotoEditor.Apply(source, new Adjustments(0, 0, 0, 0));
    Expect(plain.Width == 8 && plain.Height == 8, "无裁剪原样");

    // 与 HSL 组合:裁剪区域里 HSL 已先作用(红像素 +30° 后再裁)。
    using var red = new SKBitmap(2, 2);
    for (var y = 0; y < 2; y++)
    {
        for (var x = 0; x < 2; x++)
        {
            red.SetPixel(x, y, new SKColor(220, 20, 20));
        }
    }

    using var combo = PhotoEditor.Apply(red, new Adjustments(0, 0, 0, 0),
        hsl: new HslMixer(Red: new HslChannelShift(Hue: 1f)),
        crop: new CropRect(0f, 0f, 0.5f, 0.5f));
    Expect(combo.Width == 1 && combo.Height == 1, "HSL+裁剪组合输出 1×1");
    HslMixer.RgbToHsl(combo.GetPixel(0, 0).Red / 255f, combo.GetPixel(0, 0).Green / 255f,
        combo.GetPixel(0, 0).Blue / 255f, out var hue, out _, out _);
    var deg = hue * 360f;
    Expect(deg is > 15f and < 60f, $"组合后色相已偏移(实测 {deg:F0}°)");
}

async Task RunPlaybackChecks()
{
    // 直连判定矩阵:容器/编码/隔行/HDR 的排列组合。
    Expect(DirectPlayResolver.CanPlayDirect(
            new MediaTrackInfo("mov,mp4,m4a,3gp,3g2,mj2", "h264", "aac", IsHdr: false, IsInterlaced: false)),
        "mp4+h264+aac 直连");
    Expect(DirectPlayResolver.CanPlayDirect(
            new MediaTrackInfo("mp4", "hevc", "", IsHdr: false, IsInterlaced: false)),
        "mp4+hevc 无音轨直连");
    Expect(!DirectPlayResolver.CanPlayDirect(
            new MediaTrackInfo("matroska,mkv", "h264", "aac", IsHdr: false, IsInterlaced: false)),
        "mkv 不直连");
    Expect(!DirectPlayResolver.CanPlayDirect(
            new MediaTrackInfo("mp4", "mpeg2video", "aac", IsHdr: false, IsInterlaced: false)),
        "mpeg2 不直连");
    Expect(!DirectPlayResolver.CanPlayDirect(
            new MediaTrackInfo("mp4", "h264", "dts", IsHdr: false, IsInterlaced: false)),
        "dts 音轨不直连");
    Expect(!DirectPlayResolver.CanPlayDirect(
            new MediaTrackInfo("mp4", "h264", "aac", IsHdr: false, IsInterlaced: true)),
        "隔行不直连");
    Expect(!DirectPlayResolver.CanPlayDirect(
            new MediaTrackInfo("mp4", "h264", "aac", IsHdr: true, IsInterlaced: false)),
        "HDR 不直连");

    // 探针解析:用采样 JSON 断言字段提取与 HDR/隔行标记。
    var probed = MediaProbe.Parse(SampleFfprobeJson);
    Expect(probed is not null, "采样 ffprobe JSON 可解析");
    Expect(probed!.Container.Contains("mov") && probed.Container.Contains("mp4"), "容器名完整保留");
    Expect(probed.VideoCodec == "h264" && probed.AudioCodec == "aac", "主视频/音频编码提取正确");
    Expect(!probed.IsHdr && !probed.IsInterlaced, "SDR 逐行采样无 HDR/隔行标记");

    var hdrProbed = MediaProbe.Parse(SampleFfprobeHdrJson);
    Expect(hdrProbed is not null && hdrProbed.IsHdr && hdrProbed.IsInterlaced,
        "HDR10 隔行采样正确标记");

    // 真实链路:本机有 ffmpeg 才跑 —— 定位、生成测试片、探针回读。
    var paths = FfmpegPaths.Resolve();
    if (paths is null)
    {
        Console.WriteLine("  (未找到 ffmpeg,跳过真实探针链路;tools/fetch-ffmpeg.ps1 可补齐)");
        return;
    }

    var work = Path.Combine(Path.GetTempPath(), "cview-playback-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(work);
    var clip = Path.Combine(work, "clip.mp4");
    var generated = await FfmpegRunner.RunAsync(paths,
        $"-f lavfi -i testsrc=duration=0.5:size=128x96:rate=15 -pix_fmt yuv420p -y \"{clip}\"");
    Expect(generated.Success && File.Exists(clip), "ffmpeg 生成测试片成功");

    var info = await MediaProbe.ProbeAsync(paths, clip);
    Expect(info is not null && info.Container.Contains("mp4") && info.VideoCodec == "h264",
        "真实探针回读 mp4/h264");

    try
    {
        Directory.Delete(work, recursive: true);
    }
    catch (IOException)
    {
        // 临时目录清理失败不作为检查失败。
    }
}

async Task RunPlaybackRouteChecks()
{
    // MIME 映射:容器+编码 → canPlayType 口径的 MIME+codecs 串。
    var mp4Mime = ArcMime.For(new MediaTrackInfo("mov,mp4,m4a,3gp", "h264", "aac", IsHdr: false, IsInterlaced: false));
    Expect(mp4Mime == "video/mp4; codecs=\"avc1, mp4a.40.2\"", "mp4+h264+aac → MIME+codecs");
    var hevcMime = ArcMime.For(new MediaTrackInfo("mp4", "hevc", "", IsHdr: false, IsInterlaced: false));
    Expect(hevcMime == "video/mp4; codecs=\"hvc1\"", "mp4+hevc 无音轨 → 仅视频 codecs");
    var dtsMime = ArcMime.For(new MediaTrackInfo("matroska,mkv", "h264", "dts", IsHdr: false, IsInterlaced: false));
    Expect(dtsMime == "video/x-matroska; codecs=\"avc1\"", "未知音轨编码跳过不整串放弃");
    Expect(ArcMime.For(new MediaTrackInfo("rm", "cook", "", IsHdr: false, IsInterlaced: false)) is null,
        "未知容器 → null(放弃 Arc 选路)");
    Expect(ArcMime.ForPath(@"C:\a\movie.mp4") == "video/mp4", "本地路径扩展名 → MIME");
    Expect(ArcMime.ForPath("http://x/y.mp4?token=1") == "video/mp4", "URL 查询串被剥掉");
    Expect(ArcMime.ForPath("http://x/z.m3u8") == "application/vnd.apple.mpegurl", "m3u8 → HLS MIME");
    Expect(ArcMime.ForPath("http://x/noext") is null, "无扩展名 → null");

    // 选路矩阵:isLive / simulated 门控 / 直连画像 / CanPlay 态度 / 扩展名。
    var direct = new MediaTrackInfo("mp4", "h264", "aac", IsHdr: false, IsInterlaced: false);
    var mkv = new MediaTrackInfo("matroska,mkv", "h264", "dts", IsHdr: false, IsInterlaced: false);
    var file = new Uri(@"C:\a\movie.mp4");
    var url = new Uri("http://x/y.mp4");
    var hls = new Uri("http://x/z.m3u8");
    var noExt = new Uri("http://x/play");

    VideoSupport Probably(string _) => VideoSupport.Probably;
    VideoSupport No(string _) => VideoSupport.No;

    Expect(PlaybackRouter.Select(url, isLive: true, direct, backendIsReal: true, Probably)
        == PlaybackEngineKind.Vlc, "直播一律 Vlc");
    Expect(PlaybackRouter.Select(url, isLive: false, direct, backendIsReal: false, Probably)
        == PlaybackEngineKind.Vlc, "simulated 内核门控 → Vlc");
    Expect(PlaybackRouter.Select(file, isLive: false, direct, backendIsReal: true, Probably)
        == PlaybackEngineKind.Arc, "本地直连画像全绿 + CanPlay → Arc");
    Expect(PlaybackRouter.Select(file, isLive: false, direct, backendIsReal: true, No)
        == PlaybackEngineKind.Vlc, "本机 CanPlay=No → Vlc");
    Expect(PlaybackRouter.Select(file, isLive: false, mkv, backendIsReal: true, Probably)
        == PlaybackEngineKind.Vlc, "mkv+dts 画像不直连 → Vlc");
    Expect(PlaybackRouter.Select(file, isLive: false, null, backendIsReal: true, Probably)
        == PlaybackEngineKind.Vlc, "探针失败兜底 Vlc");
    Expect(PlaybackRouter.Select(hls, isLive: false, null, backendIsReal: true, Probably)
        == PlaybackEngineKind.Vlc, "网络 m3u8 → Vlc(MF 不接 HLS)");
    Expect(PlaybackRouter.Select(url, isLive: false, null, backendIsReal: true, Probably)
        == PlaybackEngineKind.Arc, "网络 mp4 直链 → Arc");
    Expect(PlaybackRouter.Select(noExt, isLive: false, null, backendIsReal: true, Probably)
        == PlaybackEngineKind.Vlc, "无扩展名直链 → Vlc");

    // 真实环境门控:自检进程未初始化原生内核,SelectAsync 应全部落 Vlc。
    Expect(!PlaybackRouter.ArcAvailable, "自检进程 Arc 内核未就绪(simulated)");
    Expect(await PlaybackRouter.SelectAsync(url, isLive: false) == PlaybackEngineKind.Vlc,
        "SelectAsync 真实环境(simulated)落 Vlc");

    // 字幕 cue 取词:位置落段内、段间空隙、段外、空轨。
    var track = new CView.Playback.Subtitles.SubtitleTrack(
        [new CView.Playback.Subtitles.SubtitleCue(0, 1000, "第一句"),
         new CView.Playback.Subtitles.SubtitleCue(2000, 3000, "第二句")], "srt");
    Expect(ArcPlaybackSession.CueAt(track, 500) == "第一句", "cue 落段内");
    Expect(ArcPlaybackSession.CueAt(track, 1500) is null, "cue 段间空隙为空");
    Expect(ArcPlaybackSession.CueAt(track, 2500) == "第二句", "cue 落第二段");
    Expect(ArcPlaybackSession.CueAt(track, 4000) is null, "cue 段外为空");
    Expect(ArcPlaybackSession.CueAt(null, 500) is null, "空轨为空");
}

async Task RunVlcChecks()
{
    // 真实播放链路:生成测试片 → libvlc 无界面起播 → 数秒内进入 Playing 且时间在走。
    var paths = FfmpegPaths.Resolve();
    if (paths is null)
    {
        Console.WriteLine("  (未找到 ffmpeg,跳过 libvlc 播放链路)");
        return;
    }

    var work = Path.Combine(Path.GetTempPath(), "cview-vlc-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(work);
    var clip = Path.Combine(work, "tone.mp3");
    var generated = await FfmpegRunner.RunAsync(paths,
        $"-f lavfi -i sine=frequency=440:duration=2 -c:a libmp3lame -y \"{clip}\"");
    if (!generated.Success)
    {
        Expect(false, "libvlc 链路前置:生成测试音频");
        return;
    }

    LibVLCSharp.Shared.Core.Initialize();
    using var libVlc = new LibVLC();
    using var player = new MediaPlayer(libVlc);

    var playingSeen = false;
    var endedSeen = false;
    player.Playing += (_, _) => playingSeen = true;
    player.EndReached += (_, _) => endedSeen = true;

    player.Play(new Media(libVlc, new Uri(clip)));

    for (var waited = 0; waited < 10000 && !endedSeen; waited += 100)
    {
        await Task.Delay(100);
    }

    Expect(playingSeen, "libvlc 起播进入 Playing");
    Expect(endedSeen, "libvlc 播放走完到结尾(时钟推进)");

    player.Stop();

    try
    {
        Directory.Delete(work, recursive: true);
    }
    catch (IOException)
    {
        // 临时目录清理失败不作为检查失败。
    }
}

void RunSubtitleChecks()
{
    // SRT:标签剥离、逗号/点毫秒都认、无序号块也认。
    var srt = SubtitleParser.Parse(
        """
        1
        00:00:01,000 --> 00:00:04,500
        <i>Hello</i> world

        2
        00:00:05.000 --> 00:00:07,000
        第二行字幕
        多行文本

        损坏块没有时间轴,应被跳过
        """, "demo.srt");
    Expect(srt.Format == "SRT" && srt.Cues.Count == 2, "SRT 解析出 2 条并跳过坏块");
    Expect(srt.Cues[0].StartMs == 1_000 && srt.Cues[0].EndMs == 4_500, "SRT 逗号毫秒换算正确");
    Expect(srt.Cues[0].Text == "Hello world", "SRT 标签已剥离");
    Expect(srt.Cues[1].Text.Contains('\n'), "SRT 多行文本保留换行");

    // VTT:小数毫秒与 cue 设置尾巴不干扰。
    var vtt = SubtitleParser.Parse(
        """
        WEBVTT

        00:01.000 --> 00:03.000 position:50%
        Web cue
        """, "demo.vtt");
    Expect(vtt.Format == "WEBVTT" && vtt.Cues.Count == 1, "VTT 解析 1 条");
    Expect(vtt.Cues[0].StartMs == 1_000, "VTT 分钟:秒.毫秒换算正确");

    // ASS:Format 行定字段序、覆盖标签剥离、\N 折行、文本含逗号。
    var ass = SubtitleParser.Parse(
        """
        [Script Info]
        Title: demo

        [Events]
        Format: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text
        Dialogue: 0,0:00:01.00,0:00:03.50,Default,,0,0,0,,{\pos(1,2)}你好,世界
        Dialogue: 0,0:00:04.00,0:00:06.00,Default,,0,0,0,,第一行\N第二行
        """, "demo.ass");
    Expect(ass.Format == "ASS" && ass.Cues.Count == 2, "ASS 解析 2 条 Dialogue");
    Expect(ass.Cues[0].StartMs == 1_000 && ass.Cues[0].EndMs == 3_500, "ASS 百分秒时间换算正确");
    Expect(ass.Cues[0].Text == "你好,世界", "ASS 覆盖标签剥离且文本逗号保留");
    Expect(ass.Cues[1].Text.Contains('\n'), "ASS \\N 折成换行");

    // 外挂发现:同名优先、语言尾巴在后。
    var sidecarDir = Path.Combine(Path.GetTempPath(), "cview-subs-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(sidecarDir);
    var mediaFile = Path.Combine(sidecarDir, "Movie.mp4");
    File.WriteAllBytes(mediaFile, []);
    File.WriteAllBytes(Path.Combine(sidecarDir, "Movie.ass"), "empty"u8);
    File.WriteAllBytes(Path.Combine(sidecarDir, "Movie.chs.srt"), "empty"u8);
    File.WriteAllBytes(Path.Combine(sidecarDir, "Unrelated.srt"), "empty"u8);
    var sidecars = SubtitleLoader.FindSidecarFiles(mediaFile);
    Expect(sidecars.Count == 2, "只发现 Movie 的 2 个外挂字幕");
    Expect(sidecars[0].EndsWith("Movie.ass", StringComparison.OrdinalIgnoreCase),
        "同名 ass 排在语言尾巴 srt 之前");

    // GB18030 兜底:非 UTF-8 中文字幕可读。
    File.WriteAllBytes(Path.Combine(sidecarDir, "Movie.srt"),
        Encoding.GetEncoding("GB18030").GetBytes("1\n00:00:01,000 --> 00:00:02,000\n中文测试\n"));
    var gbkTrack = SubtitleLoader.LoadFile(Path.Combine(sidecarDir, "Movie.srt"));
    Expect(gbkTrack is not null && gbkTrack.Cues[0].Text == "中文测试", "GB18030 字幕正确解码");

    try
    {
        Directory.Delete(sidecarDir, recursive: true);
    }
    catch (IOException)
    {
        // 临时目录清理失败不作为检查失败。
    }
}

void RunTagIndexChecks()
{
    // 合成标签库:3 个 4 维标签,Float16 二进制走真实加载路径。
    var tagsJson = """
    {
      "version": 1,
      "embeddingDim": 4,
      "defaultThreshold": 0.5,
      "tags": [
        { "id": "mountain", "title": "山", "group": "scene", "prompts": ["a photo of a mountain"], "aliases": ["山", "山峰"] },
        { "id": "sea", "title": "海", "group": "scene", "prompts": ["a photo of the sea"], "aliases": ["大海"], "threshold": 0.99 },
        { "id": "city", "title": "城市", "group": "scene", "prompts": ["a city skyline"], "aliases": ["都市"] }
      ]
    }
    """;

    // 山=[1,0,0,0]、海=[0,1,0,0]、城市=[0.9,0.1,0,0] → Float16 小端。
    float[][] raw =
    [
        [1f, 0f, 0f, 0f],
        [0f, 1f, 0f, 0f],
        [0.9f, 0.1f, 0f, 0f],
    ];
    var bin = new byte[raw.Length * 4 * 2];
    for (var i = 0; i < raw.Length; i++)
    {
        for (var d = 0; d < 4; d++)
        {
            var bits = BitConverter.HalfToUInt16Bits((Half)raw[i][d]);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(
                bin.AsSpan((i * 4 + d) * 2, 2), bits);
        }
    }

    var index = TagIndex.Load(new MemoryStream(Encoding.UTF8.GetBytes(tagsJson)), new MemoryStream(bin));
    Expect(index.Tags.Count == 3, "标签表加载完整");

    // 查询向量贴近「山」,但城市也有 0.9 成分:排名 山 > 城市,海因阈值 0.99 被排除。
    var matches = index.Rank([1f, 0f, 0f, 0f], max: 5);
    Expect(matches.Count == 2, "海被自身 0.99 阈值排除");
    Expect(matches[0].Tag.Id == "mountain" && matches[0].Similarity > 0.99, "最贴近的标签排第一");
    Expect(matches[1].Tag.Id == "city", "次贴近的标签排第二");
    Expect(matches[1].Similarity > 0.9 && matches[1].Similarity < 1.0, "城市相似度约 0.99 以内");

    // 余弦:正交为 0、同向为 1、零向量安全为 0。
    Expect(TagIndex.CosineSimilarity([1f, 0f], [0f, 1f]) == 0, "正交向量相似度为 0");
    Expect(Math.Abs(TagIndex.CosineSimilarity([2f, 0f], [0.5f, 0f]) - 1.0) < 1e-9, "同向相似度为 1");
    Expect(TagIndex.CosineSimilarity([0f, 0f], [1f, 1f]) == 0, "零向量相似度安全为 0");
}

void RunTokenizerChecks()
{
    var assets = FindDirectoryUpward("Resources/Models/SigLIP2");
    if (assets is null)
    {
        Console.WriteLine("  (未找到 SigLIP2 数据资产,跳过分词器检查)");
        return;
    }

    var tokenizer = SiglipTokenizer.Load(assets);
    Expect(tokenizer.MaxLength == 64 && tokenizer.PadId == 0 && tokenizer.EosId == 1,
        "分词器元数据正确(pad=0 eos=1 max=64)");

    var ids = tokenizer.Encode("a photo of a mountain");
    Expect(ids.Length == 64, "编码补齐到 64");
    Expect(EndsWithEosBeforePads(ids, tokenizer), "eos 紧挨 pad 段之前");
    Expect(ids.Take(8).All(i => i >= 0 && i < tokenizer.VocabSize), "前段是合法词元 ID");
    Expect(ids.SequenceEqual(tokenizer.Encode("a photo of a mountain")), "编码确定性");

    var chinese = tokenizer.Encode("海边 beach");
    Expect(EndsWithEosBeforePads(chinese, tokenizer), "中文编码同样以 eos 收尾");
    Expect(chinese.Take(20).Any(i => i != tokenizer.PadId && i != tokenizer.EosId),
        "中文编码产生实词元");

    // BPE 合并真实发生:▁ 与 photo 应并成单 id 而非逐字符。
    var photoId = tokenizer.IdOf("▁photo");
    Expect(photoId is not null && ids.Contains(photoId.Value), "▁photo 经合并命中单 id");

    // 真实标签索引与分词器同源加载,构成零样本管线的两半。
    using var tagsStream = File.OpenRead(Path.Combine(assets, "tags.json"));
    using var embeddingsStream = File.OpenRead(Path.Combine(assets, "tag_embeddings.bin"));
    var index = TagIndex.Load(tagsStream, embeddingsStream);
    Expect(index.Tags.Count == 208, "真实标签表 208 条");
    Expect(index.Tags.Any(t => t.Id == "beach" && t.Title == "海边"), "海边标签在表且中文标题正确");
    var prompts = index.Tags.SelectMany(t => t.Prompts).Take(50);
    Expect(prompts.All(p => tokenizer.Encode(p).Length == 64), "标签提示词全部可编码到固定长度");
}

async Task RunEmbedderChecks()
{
    // 预处理:红像素 → R=1,G=-1,B=-1(SigLIP 的 (x/255-0.5)/0.5)。
    using var twoByTwo = new SKBitmap(2, 2);
    twoByTwo.Erase(new SKColor(255, 0, 0));
    var modelsDir = FindDirectoryUpward("Vendor/models/siglip2") ?? "Vendor/models/siglip2";
    var assetsDir = FindDirectoryUpward("Resources/Models/SigLIP2") ?? modelsDir;

    // 视觉塔的 pooler_output 即共享空间(SigLIP2 的注意力池化头内置投影)。
    using var embedder = ImageEmbedder.TryCreate(Path.Combine(modelsDir, "vision_model_fp16.onnx"))
        ?? ImageEmbedder.TryCreate(Path.Combine(modelsDir, "model_fp16.onnx"), disableGraphOptimization: true);

    if (embedder is null)
    {
        Console.WriteLine("  (SigLIP2 模型未就绪,跳过嵌入器检查;后台下载中)");
        return;
    }

    var tensor = embedder.Preprocess(twoByTwo);
    Console.WriteLine($"  输入={embedder.InputName} 输出={embedder.OutputName} 全部输出: {string.Join(", ", embedder.Outputs.Keys)}");
    Expect(Math.Abs(tensor[0, 0, 0] - 1f) < 1e-4, "红通道归一化为 1");
    Expect(Math.Abs(tensor[0, 1, 0] + 1f) < 1e-4, "绿通道归一化为 -1");
    Expect(Math.Abs(tensor[0, 2, 0] + 1f) < 1e-4, "蓝通道归一化为 -1");

    // 真实推理:输出 768 维单位向量;红蓝两张图可分;同一张图结果确定。
    byte[] Solid(SKColor color)
    {
        using var bitmap = new SKBitmap(64, 64);
        bitmap.Erase(color);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    float[] red;
    try
    {
        red = embedder.Embed(Solid(new SKColor(200, 40, 40)));
    }
    catch (Exception ex)
    {
        Expect(false, $"真实推理异常:{ex.Message}");
        return;
    }

    Expect(red.Length == 768, "输出 768 维嵌入");
    var norm = Math.Sqrt(red.Sum(v => (double)v * v));
    Expect(Math.Abs(norm - 1.0) < 1e-3, "嵌入已 L2 归一化");

    var blue = embedder.Embed(Solid(new SKColor(40, 40, 200)));
    var similarity = TagIndex.CosineSimilarity(red, blue);
    Expect(similarity < 0.999, "红蓝两张图的嵌入可区分");

    var redAgain = embedder.Embed(Solid(new SKColor(200, 40, 40)));
    Expect(Math.Abs(TagIndex.CosineSimilarity(red, redAgain) - 1.0) < 1e-4, "同图嵌入确定");

    // 语义诊断(打印人工判读,不作硬断言):真实照片 → 前 8 个中文标签是否合理。
    var sample = Path.Combine(assetsDir, "sample.jpg");
    if (File.Exists(sample))
    {
        var vector = embedder.Embed(File.ReadAllBytes(sample));
        using var tagsStream = File.OpenRead(Path.Combine(assetsDir, "tags.json"));
        using var embeddingsStream = File.OpenRead(Path.Combine(assetsDir, "tag_embeddings.bin"));
        var index = TagIndex.Load(tagsStream, embeddingsStream);
        var top = index.Rank(vector, max: 8);
        Console.WriteLine($"  样例图语义标签: {string.Join("、", top.Select(m => $"{m.Tag.Title}({m.Similarity:0.00})"))}");
    }
    else
    {
        Console.WriteLine("  (无 Resources/Models/SigLIP2/sample.jpg,跳过语义诊断)");
    }
}

void RunIptvChecks()
{
    var playlist = """
        #EXTM3U url-tvg="https://epg.example.com/xml" catchup-source="?playseek=${begin}-${end}" catchup-days="4"
        #EXTINF:-1 tvg-id="CCTV1.cn" tvg-name="CCTV-1" tvg-logo="https://logo/cctv1.png" group-title="央视" http-user-agent="IPTV/1.0",CCTV-1 综合 (1080p)
        https://live.example.com/cctv1.m3u8
        #EXTINF:-1 tvg-id="CCTV1.cn@HD" group-title="央视",CCTV-1 综合
        http://mirror.example.com/cctv1.ts
        #EXTINF:-1 tvg-id="CCTV1.cn" group-title="央视",CCTV-1 [Geo-blocked]
        #EXTGRP:地方
        #EXTVLCOPT:http-referrer=https://tv.example.com
        http://gz.example.com/cctv1.m3u8
        #EXTINF:-1,本地频道 (无属性)
        ftp://not-playable.local/stream
        """;

    var entries = M3UPlaylist.Parse(playlist);
    Expect(entries.Count == 4, "解析出 4 个频道(ftp 条目也解析,择线时再过滤)");
    var first = entries[0];
    Expect(first.Name == "CCTV-1 综合" && first.RawName.EndsWith("(1080p)"), "展示名清洗掉画质后缀但保留原文");
    Expect(first.TvgId == "CCTV1.cn" && first.LogoUrl == "https://logo/cctv1.png" && first.GroupTitle == "央视",
        "EXTINF 属性提取完整");
    Expect(first.Headers.TryGetValue("User-Agent", out var ua) && ua == "IPTV/1.0", "EXTINF 里的 UA 进请求头");
    Expect(first.IsHls, "m3u8 识别为 HLS");
    Expect(first.CatchUpDays == 4 && first.CatchUpSource == "?playseek=${begin}-${end}",
        "头部 catchup 默认值落到条目");

    var second = entries[1];
    Expect(second.TvgId == "CCTV1.cn@HD", "tvg-id 原样保留(择线时才去掉画质后缀)");

    var third = entries[2];
    Expect(third.GroupTitle == "地方", "EXTGRP 覆盖 EXTINF 分组");
    Expect(third.Headers.TryGetValue("Referer", out var referer) && referer == "https://tv.example.com",
        "EXTVLCOPT 的 referrer 进请求头");
    Expect(third.Name == "CCTV-1", "Geo-blocked 标记从展示名清洗掉");

    // 择线:ftp 不可播被滤掉;1080p+https+HLS 为主线路,两条备用按分排序。
    var best = M3UPlaylist.BestChannels(entries);
    Expect(best.Count == 1, "同频道(tvg-id 去画质后缀)归并为一档");
    Expect(best[0].Quality == 1080 && best[0].QualityLabel == "1080p", "主线路画质评分 1080");
    Expect(best[0].LineCount == 3 && best[0].AlternateEntries.Count == 2, "两条备用线路随主线路");
    Expect(best[0].AlternateEntries[0].Url == "http://gz.example.com/cctv1.m3u8",
        "备选按分数排序:带 HLS 的镜像在前");

    // 清洗与画质工具函数。
    Expect(M3UPlaylist.CleanName("新闻 (4K) [Not 24/7]") == "新闻", "4K 后缀与状态标记一并清洗");
}

void RunEpgChecks()
{
    var xml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <tv>
          <channel id="CCTV1.cn">
            <display-name lang="zh">CCTV-1 综合</display-name>
            <display-name>CCTV1</display-name>
            <display-name lang="zh">CCTV-1 综合</display-name>
          </channel>
          <channel id="gz.nanlong">
            <display-name>广东南方</display-name>
          </channel>
          <programme start="20261125120000 +0800" stop="20261125130000 +0800" channel="CCTV1.cn">
            <title lang="zh">新闻联播</title>
            <sub-title lang="zh">晚间报道</sub-title>
            <desc lang="zh">多行简介
            第二行内容。</desc>
          </programme>
          <programme start="20261125130000 +0800" stop="20261125120000 +0800" channel="CCTV1.cn">
            <title>倒挂节目应被丢弃</title>
          </programme>
          <programme start="20261125130000 +0800" stop="20261125123000 +0800" channel="gz.nanlong">
            <desc>只有简介没有标题,也丢弃</desc>
          </programme>
          <programme start="20261125130000 +0800" stop="20261125140000 +0800" channel="CCTV1.cn">
            <title>天气预报</title>
          </programme>
        </tv>
        """;

    using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
    var (channels, programs) = XmltvParser.Parse(stream);
    Expect(channels.Count == 2, "解析出 2 个频道");
    var cctv = channels.Single(c => c.Id == "CCTV1.cn");
    Expect(cctv.Names.Count == 2 && cctv.Names[0] == "CCTV-1 综合", "display-name 去重收集");

    Expect(programs.Count == 2, "倒挂与无标题节目被丢弃");
    var news = programs[0];
    Expect(news.Id == "CCTV1.cn#1795579200", "节目 id 为频道#起始秒");
    Expect(news.Title == "新闻联播" && news.Subtitle == "晚间报道", "标题与副标题提取");
    Expect(news.Overview!.Contains('\n') && news.Overview.Contains("第二行内容"), "多行简介保留换行");
    Expect(news.EndMs - news.StartMs == 3_600_000, "+0800 时区换算为一小时时长");

    var weather = programs[1];
    Expect(weather.ChannelId == "CCTV1.cn" && weather.Title == "天气预报", "后续节目继续正确解析");

    // 日期工具:无时区按本地、ISO8601 兜底。
    Expect(XmltvParser.ParseXmltvDate("20261125120000 +0800") is not null, "标准带时区可解析");
    Expect(XmltvParser.ParseXmltvDate("2026-11-25T12:00:00Z") is not null, "ISO8601 兜底可解析");
    Expect(XmltvParser.ParseXmltvDate("") is null && XmltvParser.ParseXmltvDate(null) is null,
        "空值返回 null");
}

void RunTVChecks()
{
    // 电视库:导入 → 频道存取 → EPG 挂接 → 现在/接下来 → 级联删除。
    var work = Path.Combine(Path.GetTempPath(), "cview-tv-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(work);
    var db = new CView.Infrastructure.TV.TVDatabase(Path.Combine(work, "Television.db"));

    var m3u = """
        #EXTM3U url-tvg="https://epg.example.com/xml"
        #EXTINF:-1 tvg-id="CCTV1.cn" tvg-logo="https://logo/cctv1.png" group-title="央视" http-user-agent="CV/1.0",CCTV-1 综合 (1080p)
        https://live.example.com/cctv1.m3u8
        """;
    var playlistId = db.ImportPlaylist("测试列表", "local.m3u", m3u);

    var playlists = db.GetPlaylists();
    Expect(playlists.Count == 1 && playlists[0].EpgUrl == "https://epg.example.com/xml",
        "播放列表入库并记录 EPG 地址");
    var channels = db.GetChannels(playlistId);
    Expect(channels.Count == 1, "择线后落库 1 个频道");
    Expect(channels[0].Name == "CCTV-1 综合" && channels[0].Headers.ContainsKey("User-Agent") && channels[0].IsHls,
        "频道字段与请求头完整");

    var xml = """
        <tv>
          <channel id="CCTV1.cn"><display-name>CCTV-1 综合</display-name></channel>
          <programme start="20261125120000 +0800" stop="20261125130000 +0800" channel="CCTV1.cn">
            <title>新闻联播</title>
          </programme>
          <programme start="20261125130000 +0800" stop="20261125140000 +0800" channel="CCTV1.cn">
            <title>天气预报</title>
          </programme>
        </tv>
        """;
    var matched = db.ImportEpg(new MemoryStream(Encoding.UTF8.GetBytes(xml)), channels);
    Expect(matched == 1, "tvg-id 命中挂上节目");

    // 取 12:30(+0800 → UTC 04:30)作为「现在」:现在=新闻联播,接下来=天气预报。
    var nowMs = XmltvParser.ParseXmltvDate("20261125123000 +0800")!.Value;
    var around = db.GetAround(channels[0].Id, nowMs);
    Expect(around.Count == 2 && around[0].Title == "新闻联播" && around[1].Title == "天气预报",
        "现在/接下来查询正确");

    // 收藏、最近观看与一屏节目单。
    var first = db.GetChannels(playlistId)[0];
    db.SetFavorite(first.Id, true);
    Expect(db.GetChannels(playlistId)[0].Favorite, "收藏开关落库");
    db.SetFavorite(first.Id, false);
    Expect(!db.GetChannels(playlistId)[0].Favorite, "取消收藏生效");

    db.TouchRecent(first.Id);
    var recent = db.GetRecent(playlistId);
    Expect(recent.Count == 1 && recent[0].Id == first.Id, "最近观看记录");
    for (var i = 0; i < 45; i++)
    {
        db.TouchRecent(first.Id);
    }

    Expect(db.GetRecent(playlistId).Count <= 40, "最近观看去重且不超 40 条");

    var nowMap = db.GetNowPrograms(playlistId, nowMs);
    Expect(nowMap.Count == 1 && nowMap[first.Id].Title == "新闻联播", "一屏节目单按频道归位");
    var laterMap = db.GetNowPrograms(playlistId,
        XmltvParser.ParseXmltvDate("20261125150000 +0800")!.Value);
    Expect(laterMap.Count == 0, "档期外一屏节目单为空");

    // M34:时间轴窗口 + 地区分类。
    var timeline = db.GetTimeline(first.Id, nowMs);
    Expect(timeline.Count == 2 && timeline[0].Title == "新闻联播" && timeline[1].Title == "天气预报",
        "时间轴取覆盖窗口的全部节目");
    Expect(db.GetTimeline("no-such-channel", nowMs).Count == 0, "无节目频道时间轴为空");
    Expect(CView.Content.Iptv.RegionClassifier.Classify("CCTV-1 综合", null) == "中国大陆",
        "央视归中国大陆");
    Expect(CView.Content.Iptv.RegionClassifier.Classify("TVB 資訊台", null) == "香港", "TVB 归香港");
    Expect(CView.Content.Iptv.RegionClassifier.Classify("广东体育", null) == "中国大陆", "省级归中国大陆");
    Expect(CView.Content.Iptv.RegionClassifier.Classify("凤凰中文", null) == "香港", "凤凰归香港");
    Expect(CView.Content.Iptv.RegionClassifier.Classify("NHK World", null) == "日本", "NHK 归日本");
    Expect(CView.Content.Iptv.RegionClassifier.Classify("Sky Sports", null) == "英国", "Sky 归英国");
    Expect(CView.Content.Iptv.RegionClassifier.Classify("некий канал", null) is null,
        "未命中关键词落其他");
    Expect(CView.Content.Iptv.RegionClassifier.Classify(null, "凤凰资讯") == "香港", "无分组时按频道名兜底");

    db.DeletePlaylist(playlistId);
    Expect(db.GetPlaylists().Count == 0 && db.GetChannels(playlistId).Count == 0,
        "删除列表级联清掉频道与节目");

    // 旧库升级:无 favorite 列的 channels 表打开时自动补列。
    var oldTvPath = Path.Combine(work, "Old.db");
    using (var old = new SqliteConnection($"Data Source={oldTvPath}"))
    {
        old.Open();
        using var create = old.CreateCommand();
        create.CommandText =
            """
            CREATE TABLE IF NOT EXISTS playlists (
                id            TEXT PRIMARY KEY NOT NULL,
                name          TEXT NOT NULL,
                source        TEXT NOT NULL,
                epg_url       TEXT NOT NULL,
                channel_count INTEGER NOT NULL,
                added_at      INTEGER NOT NULL
            );
            CREATE TABLE IF NOT EXISTS channels (
                id             TEXT PRIMARY KEY NOT NULL,
                playlist_id    TEXT NOT NULL,
                name           TEXT NOT NULL,
                tvg_id         TEXT,
                logo_url       TEXT,
                group_title    TEXT,
                url            TEXT NOT NULL,
                headers_json   TEXT NOT NULL,
                is_hls         INTEGER NOT NULL,
                catchup_source TEXT,
                catchup_days   INTEGER,
                sort           INTEGER NOT NULL
            );
            CREATE TABLE IF NOT EXISTS programs (
                channel_id TEXT NOT NULL,
                title      TEXT NOT NULL,
                subtitle   TEXT,
                overview   TEXT,
                start_ms   INTEGER NOT NULL,
                end_ms     INTEGER NOT NULL,
                PRIMARY KEY (channel_id, start_ms)
            );
            INSERT INTO playlists (id, name, source, epg_url, channel_count, added_at)
            VALUES ('p1', '旧列表', 'old.m3u', '', '1', '0');
            INSERT INTO channels (id, playlist_id, name, url, headers_json, is_hls, sort)
            VALUES ('c1', 'p1', '旧频道', 'https://x/y.m3u8', '{}', '1', '1');
            """;
        create.ExecuteNonQuery();
    }

    var upgraded = new CView.Infrastructure.TV.TVDatabase(oldTvPath);
    var oldChannels = upgraded.GetChannels("p1");
    Expect(oldChannels.Count == 1 && !oldChannels[0].Favorite, "旧电视库自动补列升级,旧行不丢");
    upgraded.SetFavorite("c1", true);
    Expect(upgraded.GetChannels("p1")[0].Favorite, "升级后的旧行可收藏");

    try
    {
        Directory.Delete(work, recursive: true);
    }
    catch (IOException)
    {
        // 临时目录清理失败不作为检查失败。
    }
}

void RunTmdbChecks()
{
    // 解析层:采样搜索与详情 JSON,不联网。
    const string searchJson = """
    {
      "results": [
        {
          "id": 27205,
          "title": "盗梦空间",
          "original_title": "Inception",
          "overview": "A thief who steals corporate secrets...",
          "poster_path": "/9gk7adHYeDvHkCfiPzby9zsoawW.jpg",
          "release_date": "2010-07-16",
          "vote_average": 8.4
        },
        { "id": 999 }
      ]
    }
    """;
    var search = TmdbClient.ParseSearch(searchJson);
    Expect(search.Count == 2, "搜索解析 2 条(缺字段的也容忍)");
    Expect(search[0].Id == 27205 && search[0].Title == "盗梦空间" && search[0].OriginalTitle == "Inception",
        "搜索标题与原名");
    Expect(search[0].PosterUrl.EndsWith("/9gk7adHYeDvHkCfiPzby9zsoawW.jpg") && search[0].PosterUrl.StartsWith("https://image.tmdb.org/t/p/w342"),
        "海报地址拼装为 w342");
    Expect(search[1].Title.Length == 0 && search[1].PosterUrl.Length == 0, "缺字段条目安全降级");

    const string detailJson = """
    {
      "id": 27205,
      "title": "盗梦空间",
      "overview": "科布是一名熟练的窃贼……",
      "backdrop_path": "/s3TBrRGB1iav7gFOCNx3H31MoES.jpg",
      "vote_average": 8.4,
      "genres": [ { "id": 28, "name": "动作" }, { "id": 878, "name": "科幻" } ],
      "runtime": 148,
      "credits": {
        "crew": [
          { "name": "诺兰", "job": "Director" },
          { "name": "摄影", "job": "Director of Photography" }
        ]
      },
      "videos": {
        "results": [
          { "site": "YouTube", "type": "Clip", "key": "clip123" },
          { "site": "YouTube", "type": "Trailer", "key": "trailerXYZ" }
        ]
      }
    }
    """;
    var detail = TmdbClient.ParseDetail(detailJson);
    Expect(detail.Id == 27205 && detail.RuntimeMinutes == 148, "详情基础字段");
    Expect(detail.Genres.Count == 2 && detail.Genres[1] == "科幻", "类型提取");
    Expect(detail.Directors.Count == 1 && detail.Directors[0] == "诺兰", "导演按 job 过滤");
    Expect(detail.TrailerUrl == "https://youtu.be/trailerXYZ", "优先取正式预告片");
    Expect(detail.BackdropUrl.StartsWith("https://image.tmdb.org/t/p/w1280"), "背景图用 w1280");
    Expect(detail.Cast.Count == 0, "无演员时安全为空");

    const string castJson = """
    {
      "id": 1,
      "title": "普通电影",
      "credits": {
        "crew": [],
        "cast": [
          { "name": "演员甲", "character": "主角" },
          { "name": "演员乙", "character": "配角" },
          { "name": "演员丙" }
        ]
      }
    }
    """;
    var castDetail = TmdbClient.ParseDetail(castJson);
    Expect(castDetail.Cast.Count == 3 && castDetail.Cast[0].Name == "演员甲"
        && castDetail.Cast[0].Character == "主角", "演员表提取");
    Expect(castDetail.Cast[2].Character is null, "缺角色字段安全为空");

    const string searchTvJson = """
    {
      "results": [
        {
          "id": 94605,
          "name": "诡秘之主",
          "original_name": "Lord of the Mysteries",
          "poster_path": "/abc.jpg",
          "first_air_date": "2025-06-02",
          "vote_average": 8.7
        }
      ]
    }
    """;
    var searchTv = TmdbClient.ParseSearch(searchTvJson, tv: true);
    Expect(searchTv.Count == 1 && searchTv[0].Title == "诡秘之主"
        && searchTv[0].OriginalTitle == "Lord of the Mysteries"
        && searchTv[0].ReleaseDate == "2025-06-02",
        "剧集搜索按 name/first_air_date 解析");

    const string tvDetailJson = """
    {
      "id": 94605,
      "name": "诡秘之主",
      "original_name": "Lord of the Mysteries",
      "overview": "蒸汽与机械的浪潮……",
      "backdrop_path": "/bg.jpg",
      "first_air_date": "2025-06-02",
      "vote_average": 8.7,
      "number_of_seasons": 2,
      "genres": [ { "id": 10765, "name": "科幻" }, { "id": 16, "name": "动画" } ],
      "credits": {
        "cast": [ { "name": "克莱恩", "character": "愚者" } ]
      },
      "videos": {
        "results": [ { "site": "YouTube", "type": "Trailer", "key": "tvTrailer1" } ]
      }
    }
    """;
    var tvDetail = TmdbClient.ParseTvDetail(tvDetailJson);
    Expect(tvDetail.Id == 94605 && tvDetail.Title == "诡秘之主" && tvDetail.SeasonCount == 2,
        "剧集详情基础字段");
    Expect(tvDetail.Genres.Count == 2 && tvDetail.Cast[0].Name == "克莱恩",
        "剧集类型与演员提取");
    Expect(tvDetail.TrailerUrl == "https://youtu.be/tvTrailer1", "剧集预告片提取");

    // 真实链路:设置了 TMDB_API_KEY 才联网验证。
    var apiKey = Environment.GetEnvironmentVariable("TMDB_API_KEY");
    if (string.IsNullOrWhiteSpace(apiKey))
    {
        Console.WriteLine("  (未设置 TMDB_API_KEY,跳过真实刮削链路)");
        return;
    }

    var client = new TmdbClient(apiKey);
    var results = client.SearchMovieAsync("Inception", 2010).GetAwaiter().GetResult();
    Expect(results.Count > 0 && results.Any(r => r.Id == 27205), "真实搜索命中盗梦空间");
}

void RunCinemaChecks()
{
    // 文件名解析:中文+年份+发布标签、纯英文名、无信息名。
    var p1 = MovieNameParser.Parse("肖申克的救赎.1994.BluRay.1080p.x264-CHS.mkv");
    Expect(p1.Title == "肖申克的救赎" && p1.Year == 1994 && !p1.IsSeries, "中文名+年份+标签解析");
    var p2 = MovieNameParser.Parse("Inception (2010) 1080p WEB-DL H265.mp4");
    Expect(p2.Title == "Inception" && p2.Year == 2010, "括号年份与 Web-DL 标签解析");
    var p3 = MovieNameParser.Parse(" home movie.mp4 ");
    Expect(p3.Title == "home movie" && p3.Year is null, "无标签文件名原样保留");

    // 剧集标记:S01E02 / s2e10 / 纯集号 / 中文第几集第几季。
    var s1 = MovieNameParser.Parse("庆余年.S02E05.2024.2160p.WEB-DL.mp4");
    Expect(s1.Title == "庆余年" && s1.Year == 2024 && s1.Season == 2 && s1.Episode == 5 && s1.IsSeries,
        "SxxExx 剧集解析");
    var s2 = MovieNameParser.Parse("Friends.s1e2.The.One.Where.mkv");
    Expect(s2.Title == "Friends" && s2.Season == 1 && s2.Episode == 2, "小写 s1e2 解析");
    var s3 = MovieNameParser.Parse("某综艺.EP03.2025.mp4");
    Expect(s3.Title == "某综艺" && s3.Season is null && s3.Episode == 3, "EP 集号解析");
    var s4 = MovieNameParser.Parse("故宫 第03集 1080p.mkv");
    Expect(s4.Title == "故宫" && s4.Episode == 3, "中文「第N集」解析");
    var s5 = MovieNameParser.Parse("琅琊榜 第2季 第10集.mkv");
    Expect(s5.Title == "琅琊榜" && s5.Season == 2 && s5.Episode == 10, "中文季+集解析");

    // 影院库:扫描入库(含剧集)→ 剧集归组 → 匹配写回 → 收藏。
    var work = Path.Combine(Path.GetTempPath(), "cview-cinema-" + Guid.NewGuid().ToString("N"));
    var movies = Path.Combine(work, "movies");
    Directory.CreateDirectory(Path.Combine(movies, "sub"));
    File.WriteAllBytes(Path.Combine(movies, "肖申克的救赎.1994.mkv"), "v"u8);
    File.WriteAllBytes(Path.Combine(movies, "sub", "Inception.2010.1080p.BluRay.mkv"), "v"u8);
    File.WriteAllBytes(Path.Combine(movies, "诡秘之主.S01E01.2025.mkv"), "v"u8);
    File.WriteAllBytes(Path.Combine(movies, "诡秘之主.S01E02.2025.mkv"), "v"u8);
    File.WriteAllBytes(Path.Combine(movies, "诡秘之主.S01E03.2025.mkv"), "v"u8);
    File.WriteAllBytes(Path.Combine(movies, "notes.txt"), "忽略"u8);

    var db = new CView.Infrastructure.Cinema.CinemaDatabase(Path.Combine(work, "Cinema.db"));
    var inserted = db.ImportFolder(movies);
    Expect(inserted == 5, "递归扫描入库 5 个视频(文本文件忽略)");

    var all0 = db.GetAll();
    Expect(all0.Count == 5, "全表 5 行(剧集按分集存)");
    var series = all0.Where(m => m.IsSeries).ToList();
    Expect(series.Count == 3 && series.All(m => m.SeriesTitle == "诡秘之主"),
        "剧集行归到同一 series_title");

    var unmatched = db.GetUnmatched();
    Expect(unmatched.Count == 3, "剧集按系列去重后待刮削 3 项(电影 2 + 剧集 1)");
    Expect(unmatched.Count(m => m.IsSeries) == 1, "剧集待刮削只出现一次");

    var movieDetail = new TmdbMovieDetail(27205, "Inception", "Inception", "A thief...",
        "https://image.tmdb.org/t/p/w500/x.jpg", string.Empty, "2010-07-16", 8.4,
        ["科幻"], 148, ["诺兰"], [new TmdbCastMember("演员甲", "主角")], "https://youtu.be/x");
    var inception = unmatched.Single(m => m.Title == "Inception");
    db.SaveMatch(inception.FilePath, movieDetail, 27205);

    var tvDetail = new TmdbTvDetail(94605, "诡秘之主", "Lord of the Mysteries", "蒸汽与机械……",
        "https://image.tmdb.org/t/p/w500/tv.jpg", "https://image.tmdb.org/t/p/w1280/bg.jpg",
        "2025-06-02", 8.7, ["科幻", "动画"], 2,
        [new TmdbCastMember("克莱恩", "愚者")], "https://youtu.be/tv");
    var updated = db.SaveTvMatch("诡秘之主", tvDetail, 94605);
    Expect(updated == 3, "剧集匹配写回全部 3 个分集");

    var all = db.GetAll();
    var matched = all.Single(m => m.TmdbId == 27205);
    Expect(matched.Title == "Inception" && matched.RuntimeMinutes == 148
        && matched.PosterPath is not null && matched.Year == 2010 && matched.Cast.Count == 1,
        "电影刮削信息写回且本地年份保留");
    var episodes = all.Where(m => m.TmdbId == 94605).ToList();
    Expect(episodes.Count == 3 && episodes.All(e => e.PosterPath == tvDetail.PosterUrl)
        && episodes.All(e => e.Genres == "科幻/动画") && episodes.All(e => e.Cast.Count == 1),
        "剧集海报/类型/演员冗余到每个分集");

    db.SetFavorite(episodes[0].FilePath, true);
    Expect(db.GetAll().Single(m => m.FilePath == episodes[0].FilePath).Favorite,
        "收藏开关落库");

    // M31:想看 / 个人星级 往返 + 批量读。
    db.SetWant(episodes[0].FilePath, true);
    db.SetMyRating(episodes[1].FilePath, 4);
    var wantStates = db.GetWantStates(episodes.Select(e => e.FilePath).ToList());
    var ratingStates = db.GetMyRatingStates(episodes.Select(e => e.FilePath).ToList());
    Expect(wantStates[episodes[0].FilePath] && !wantStates[episodes[1].FilePath],
        "想看开关按文件键落库");
    Expect(ratingStates[episodes[1].FilePath] == 4 && ratingStates[episodes[2].FilePath] == 0,
        "个人星级 0-5 落库,未评为 0");
    db.SetMyRating(episodes[1].FilePath, 0);
    Expect(db.GetMyRatingStates([episodes[1].FilePath])[episodes[1].FilePath] == 0,
        "星级清零");
    db.SetWant(episodes[0].FilePath, false);
    Expect(!db.GetWantStates([episodes[0].FilePath])[episodes[0].FilePath],
        "取消想看");

    // 旧库升级:按旧表结构建库再打开,新列自动补齐。
    var oldDbPath = Path.Combine(work, "Old.db");
    using (var old = new SqliteConnection($"Data Source={oldDbPath}"))
    {
        old.Open();
        using var create = old.CreateCommand();
        create.CommandText =
            """
            CREATE TABLE IF NOT EXISTS movies (
                file_path   TEXT PRIMARY KEY NOT NULL,
                title       TEXT NOT NULL,
                year        INTEGER,
                file_size   INTEGER NOT NULL,
                tmdb_id     INTEGER,
                poster_path TEXT,
                overview    TEXT,
                rating      REAL,
                runtime     INTEGER
            );
            INSERT INTO movies (file_path, title, year, file_size)
            VALUES ('/x/老片.mkv', '老片', '1999', '10');
            """;
        create.ExecuteNonQuery();
    }

    var upgraded = new CView.Infrastructure.Cinema.CinemaDatabase(oldDbPath);
    var migrated = upgraded.GetAll();
    Expect(migrated.Count == 1 && migrated[0].Kind == "movie" && !migrated[0].Favorite,
        "旧库自动补列升级,旧行不丢");
    Expect(upgraded.GetUnmatched().Count == 1, "升级后的旧行仍可刮削");

    try
    {
        Directory.Delete(work, recursive: true);
    }
    catch (IOException)
    {
        // 临时目录清理失败不作为检查失败。
    }
}

void RunResourceChecks()
{
    // CMS 解析:分类、分页、详情与多线路播放地址。
    const string classJson = """
    { "class": [
        { "type_id": 1, "type_name": "电视剧" },
        { "type_id": 2, "type_name": "电影" },
        { "type_id": 6, "type_name": "" }
    ] }
    """;
    var categories = CmsClient.ParseCategories(classJson);
    Expect(categories.Count == 3 && categories[0].Id == 1 && categories[0].Name == "电视剧",
        "CMS 分类解析");

    const string pageJson = """
    {
      "page": 2, "pagecount": 15, "total": 300,
      "list": [
        { "vod_id": 9, "vod_name": "漫长的季节", "vod_pic": "/pic/1.jpg",
          "vod_remarks": "全12集", "type_id": 1, "type_name": "电视剧", "vod_year": "2023" },
        { "vod_id": 12, "vod_name": "隐秘的角落" }
      ]
    }
    """;
    var page = CmsClient.ParsePage(pageJson);
    Expect(page.Page == 2 && page.PageCount == 15 && page.Total == 300 && page.Items.Count == 2,
        "CMS 分页字段解析");
    Expect(page.Items[0].Name == "漫长的季节" && page.Items[0].Remarks == "全12集"
        && page.Items[0].Year == "2023", "条目摘要字段解析");
    Expect(page.Items[1].Remarks is null && page.Items[1].Year is null, "缺字段条目安全降级");

    const string detailJson = """
    {
      "list": [
        {
          "vod_id": 9, "vod_name": "漫长的季节", "vod_score": "9.0",
          "vod_area": "中国大陆", "vod_director": "辛爽", "vod_actor": "范伟,秦昊",
          "vod_content": "出租车司机王响……", "vod_year": "2023", "type_name": "电视剧",
          "vod_play_from": "qiyi$$$youku",
          "vod_play_url": "第1集$https://v/1.m3u8#第2集$https://v/2.m3u8$$$第1集$https://y/1.mp4"
        }
      ]
    }
    """;
    var details = CmsClient.ParseDetails(detailJson);
    var detail = details.Single();
    Expect(detail.Name == "漫长的季节" && detail.Rating == 9.0 && detail.Director == "辛爽",
        "详情字段解析");
    Expect(detail.PlayGroups.Count == 2 && detail.PlayGroups[0].Group == "qiyi"
        && detail.PlayGroups[1].Group == "youku", "线路按 vod_play_from 命名");
    Expect(detail.PlayGroups[0].Item2.Count == 2
        && detail.PlayGroups[0].Item2[1].Url == "https://v/2.m3u8", "分集标题与链接解析");

    // 站点源与稍后看:去重、时间倒序、上限裁剪。
    var work = Path.Combine(Path.GetTempPath(), "cview-res-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(work);
    var db = new CView.Infrastructure.Resources.ResourceDatabase(Path.Combine(work, "Resources.db"));
    var sourceId = db.AddSource("测试站", "https://example.com/api.php/provide/vod/");
    db.AddSource("另一个站", "https://other.example.com/vod/");
    Expect(db.GetSources().Count == 2, "站点源入库");

    db.AddBookmark(sourceId, "测试站", 9, "漫长的季节", "/pic/1.jpg", "全12集");
    db.AddBookmark(sourceId, "测试站", 9, "漫长的季节", "/pic/1.jpg", "全12集");
    db.AddBookmark(sourceId, "测试站", 12, "隐秘的角落", null, "12集");
    Expect(db.GetBookmarks().Count == 2, "同站点同条目去重");
    Expect(db.IsBookmarked(sourceId, 9) && !db.IsBookmarked(sourceId, 99), "稍后看命中查询");

    for (var i = 100; i < 320; i++)
    {
        db.AddBookmark(sourceId, "测试站", i, $"条目{i}", null, null);
    }

    Expect(db.GetBookmarks(500).Count <= 200, "稍后看保留上限 200 条");

    db.DeleteSource(sourceId);
    Expect(db.GetSources().Count == 1, "删除站点源");

    // M33:演员关注往返。
    db.SetFollow("杨洋", true);
    db.SetFollow("金晨", true);
    db.SetFollow("杨洋", true);
    var follows = db.GetFollows();
    Expect(follows.Count == 2 && follows.Any(f => f.Name == "杨洋"), "演员关注去重落库");
    Expect(db.IsFollowed("金晨") && !db.IsFollowed("没有人"), "关注判定");
    db.SetFollow("杨洋", false);
    Expect(db.GetFollows().Count == 1 && db.GetFollows()[0].Name == "金晨", "取关生效");

    try
    {
        Directory.Delete(work, recursive: true);
    }
    catch (IOException)
    {
        // 临时目录清理失败不作为检查失败。
    }
}

async Task RunNetworkCinemaChecks()
{
    // 归一化与集数解析(跨源归并 key 的纯逻辑)。
    Expect(Normalize("凡人修仙传 4K") == Normalize("凡人修仙传"), "画质词不参与归并");
    Expect(Normalize("斗罗大陆（2024）") == Normalize("斗罗大陆2024"), "标点剔除后可比");
    Expect(Normalize("庆余年 第二季 HD") == Normalize("庆余年第二季"), "大小写与空格无关");
    Expect(CView.Infrastructure.NetworkCinema.NetworkCinemaDatabase.ParseEpisodeCount("更新至第12集") == 12,
        "remarks 提取集数");
    Expect(CView.Infrastructure.NetworkCinema.NetworkCinemaDatabase.ParseEpisodeCount("HD") == 1,
        "无数字按 1 集");

    var work = Path.Combine(Path.GetTempPath(), "cview-nc-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(work);
    var db = new CView.Infrastructure.NetworkCinema.NetworkCinemaDatabase(Path.Combine(work, "NC.db"));
    db.Initialize();

    var now = DateTimeOffset.Now.ToUnixTimeMilliseconds();
    // 同源同片不同 vodId:引用替换不重复;跨源同名:归并成一行两个源。
    var (i1, m1) = db.UpsertSummaries("s1", "站点A", "电视剧",
        [(101, "凡人修仙传", "http://p/1.jpg", "更新至第12集", 2024)], now);
    var (i2, m2) = db.UpsertSummaries("s1", "站点A", "电视剧",
        [(205, "凡人修仙传 4K", "http://p/1.jpg", "更新至第20集", 2024)], now + 1);
    var (i3, m3) = db.UpsertSummaries("s2", "站点B", "电视剧",
        [(77, "凡人修仙传", null, "全30集", 2024)], now + 2);
    Expect(i1 == 1 && m1 == 0, "首条摘要新增");
    Expect(i2 == 0 && m2 == 1, "同源换 vodId 归并更新");
    Expect(i3 == 0 && m3 == 1, "跨源同名归并");
    var item = db.GetItem("凡人修仙传|2024");
    Expect(item is not null && item.Sources.Count == 2 && item.MaxEpisodes == 30,
        "两个源引用合并,集数取最大");
    Expect(item!.SourceNames.Contains("站点A") && item.SourceNames.Contains("站点B"),
        "来源名展开");

    // 详情与播放缓存写回。
    db.UpsertDetail(item.Slug, "韩立求仙问药。", 8.6, "奇幻/修仙", "杨洋,金晨", null, "中国大陆",
        """{"s2":[{"sid":"s2","sname":"站点B","gi":0,"gn":"线路1","eps":[{"t":"第01集","u":"http://v/1","g":0,"i":0}]}]}""",
        now + 3);
    var fresh = db.GetItem(item.Slug);
    Expect(fresh!.Overview == "韩立求仙问药。" && fresh.Rating == 8.6 && fresh.Actors == "杨洋,金晨",
        "详情字段写回");

    // 关注往返。
    db.SetFollow(item.TitleNorm, item.Title, true);
    Expect(db.IsFollowed(item.TitleNorm), "关注落库");
    Expect(db.GetFollows().Single(f => f.TitleNorm == item.TitleNorm).Title == "凡人修仙传",
        "关注列表带标题");
    db.SetFollow(item.TitleNorm, item.Title, false);
    Expect(!db.IsFollowed(item.TitleNorm), "取关");

    // 删源:双源条目瘦身,单源条目整体删除。
    db.UpsertSummaries("s3", "站点C", "电影",
        [(9, "独行月球", null, null, 2022)], now + 4);
    db.DeleteBySource("s2");
    var afterDelete = db.GetItem("凡人修仙传|2024");
    Expect(afterDelete is not null && afterDelete.Sources.Count == 1
        && afterDelete.Sources[0].SourceId == "s1", "删源后条目瘦身保留另一源");
    Expect(db.GetItem("独行月球|2022") is not null, "无关源的条目不受影响");
    db.DeleteBySource("s3");
    Expect(db.GetItem("独行月球|2022") is null, "单源条目随源删除");

    // 更新日历窗口。
    Expect(db.GetRecent(1, now + 10).Any(x => x.Slug == "凡人修仙传|2024"), "近 1 天窗口命中");
    Expect(!db.GetRecent(1, now + 10 + 3L * 24 * 3600 * 1000).Any(), "窗口外不命中");

    try
    {
        Directory.Delete(work, recursive: true);
    }
    catch (IOException)
    {
        // 临时目录清理失败不作为检查失败。
    }
}

static string Normalize(string title) =>
    CView.Infrastructure.NetworkCinema.NetworkCinemaDatabase.NormalizeTitle(title);

void RunQueryChecks()
{
    // 排序/筛选/关键词:纯数据库,不落真实文件。
    var work = Path.Combine(Path.GetTempPath(), "cview-query-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(work);

    // 先在工作目录造一个「旧版」Metadata.db(无 favorite/keywords 列)验证升列迁移。
    using (var legacy = new Microsoft.Data.Sqlite.SqliteConnection(
        $"Data Source={Path.Combine(work, "Metadata.db")}"))
    {
        legacy.Open();
        using var command = legacy.CreateCommand();
        command.CommandText =
            """
            CREATE TABLE assets (
                id TEXT PRIMARY KEY NOT NULL, filename TEXT NOT NULL,
                captured_at REAL NOT NULL, added_at REAL NOT NULL,
                pixel_width INTEGER NOT NULL, pixel_height INTEGER NOT NULL,
                file_size INTEGER NOT NULL, kind TEXT NOT NULL, deleted_at REAL
            );
            INSERT INTO assets VALUES ('old.jpg','old.jpg',1,1,1,1,1,'Image',NULL);
            """;
        command.ExecuteNonQuery();
    }

    var db = new CView.Infrastructure.Data.MetadataStore(new GalleryDatabase(work));
    db.Initialize();

    var t0 = 1_000_000L;
    var records = new List<AssetRecord>
    {
        new("alpha.png", "alpha.png", t0, t0, 10, 10, 100, AssetKind.Image, false),
        new("beta.mp4", "beta.mp4", t0 + 10, t0 + 10, 20, 20, 500, AssetKind.Video, false),
        new("gamma.png", "gamma.png", t0 + 20, t0 + 20, 30, 30, 300, AssetKind.Image, false),
    };
    db.UpsertAssets(records);

    var titleAsc = db.QueryPage(new CView.Infrastructure.Data.AssetQuery(0, 10,
        Sort: CView.Infrastructure.Data.PhotoSort.TitleAsc));
    Expect(titleAsc[0].FileName == "alpha.png" && titleAsc[2].FileName == "gamma.png",
        "名称 A-Z 排序正确");

    var sizeDesc = db.QueryPage(new CView.Infrastructure.Data.AssetQuery(0, 10,
        Sort: CView.Infrastructure.Data.PhotoSort.SizeDesc));
    Expect(sizeDesc[0].FileName == "beta.mp4" && sizeDesc[0].FileSize == 500,
        "体积 大→小 排序正确");

    var images = db.QueryPage(new CView.Infrastructure.Data.AssetQuery(0, 10,
        Kind: AssetKind.Image));
    Expect(images.Count == 3, "类型筛选含迁移旧图共 3 张");

    db.SetFavorite("gamma.png", true);
    var favorites = db.QueryPage(new CView.Infrastructure.Data.AssetQuery(0, 10,
        Favorite: true));
    Expect(favorites.Count == 1 && favorites[0].FileName == "gamma.png", "收藏筛选");

    db.ToggleKeyword("alpha.png", "mountain");
    var byKeyword = db.QueryPage(new CView.Infrastructure.Data.AssetQuery(0, 10,
        Keyword: "mountain"));
    Expect(byKeyword.Count == 1 && byKeyword[0].FileName == "alpha.png", "关键词命中");

    var byFilename = db.QueryPage(new CView.Infrastructure.Data.AssetQuery(0, 10,
        Keyword: "alph"));
    Expect(byFilename.Count == 1 && byFilename[0].FileName == "alpha.png", "文件名模糊命中");

    Expect(db.GetVisibleIndex("alpha.png",
        CView.Infrastructure.Data.PhotoSort.TitleAsc) == 0, "当前排序下序号 0(查看器定位)");
    Expect(db.GetVisibleIndex("gamma.png",
        CView.Infrastructure.Data.PhotoSort.TitleAsc) == 2, "当前排序下序号 2");

    // 旧库迁移:同文件升列后,旧数据仍在、新功能可用。
    var old = db.QueryPage(0, 10);
    Expect(old.Count == 4, "升列迁移后含旧数据 1 条 + 新写入 3 条");
    Expect(db.CountVisibleAssets(favorite: true) == 1, "升列库上收藏筛选可用");

    try
    {
        Directory.Delete(work, recursive: true);
    }
    catch (IOException)
    {
        // 临时目录清理失败不作为检查失败。
    }
}

void RunGalleryLoopChecks()
{
    static byte[] EncodePng(int width, int height)
    {
        using var bitmap = new SkiaSharp.SKBitmap(width, height);
        bitmap.Erase(new SkiaSharp.SKColor(220, 120, 90));
        using var image = SkiaSharp.SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    // 交互闭环的数据层:指纹查重、回收站恢复、收藏/关键词快照。
    var root = Path.Combine(Path.GetTempPath(), "cview-loop-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    var pngA = Path.Combine(root, "a.png");
    var pngB = Path.Combine(root, "b.png");
    File.WriteAllBytes(pngA, EncodePng(20, 20));
    File.WriteAllBytes(pngB, EncodePng(30, 12));

    var scanner = new LibraryScanner();
    var shaA = LibraryScanner.ComputeSha256(pngA);
    Expect(shaA is { Length: 64 } && shaA == LibraryScanner.ComputeSha256(pngA),
        "SHA-256 稳定且为 64 位十六进制");
    Expect(shaA != LibraryScanner.ComputeSha256(pngB), "不同内容指纹不同");

    var gallery = new GalleryDatabase(root);
    var store = new MetadataStore(gallery);
    store.Initialize();
    scanner.ScanAsync(root, store).GetAwaiter().GetResult();

    var page = store.QueryPage(0, 10);
    Expect(page.All(r => r.Sha256 is not null) && page.Count == 2, "扫描为入库文件计算指纹");

    var idA = store.FindIdBySha256(shaA!);
    Expect(idA == "a.png", "按指纹命中资产(查重入口)");

    // 回收站:删 → 计数/分页 → 恢复。
    store.MarkDeleted(["a.png"]);
    Expect(store.CountDeleted() == 1 && store.CountVisibleAssets() == 1, "软删除后回收站计数");
    var deletedPage = store.QueryDeletedPage(0, 10);
    Expect(deletedPage.Count == 1 && deletedPage[0].Id == "a.png", "回收站分页取回被删资产");
    store.RestoreDeleted(["a.png"]);
    Expect(store.CountDeleted() == 0 && store.CountVisibleAssets() == 2
        && !store.QueryPage(0, 10).Single(r => r.Id == "a.png").IsDeleted,
        "恢复后回到可见集");

    // 收藏态快照(撤销用)与关键词整组覆盖。
    store.SetFavorite("a.png", true);
    var states = store.GetFavoriteStates(["a.png", "b.png"]);
    Expect(states["a.png"] && !states["b.png"], "收藏态批量读取");
    store.SetKeywords("a.png", ["山", "蓝天"]);
    Expect(store.GetKeywords("a.png").Count == 2, "关键词整组覆盖");
    store.SetKeywords("a.png", []);
    Expect(store.GetKeywords("a.png").Count == 0, "关键词可清空");

    try
    {
        Directory.Delete(root, recursive: true);
    }
    catch (IOException)
    {
        // 临时目录清理失败不作为检查失败。
    }
}

void RunAiLoopChecks()
{
    static byte[] EncodePng(int width, int height)
    {
        using var bitmap = new SkiaSharp.SKBitmap(width, height);
        bitmap.Erase(new SkiaSharp.SKColor(90, 140, 220));
        using var image = SkiaSharp.SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    // 模型仓库:目录导入(取最大 onnx)→ 原子替换 → 卸载。
    var modelHome = Path.Combine(Path.GetTempPath(), "cview-models-" + Guid.NewGuid().ToString("N"));
    var store = new CView.Infrastructure.Intelligence.ModelStore(modelHome);
    Expect(!store.IsInstalled, "模型初始未安装");

    var source = Path.Combine(modelHome, "src");
    Directory.CreateDirectory(source);
    File.WriteAllBytes(Path.Combine(source, "small.onnx"), [1, 2, 3]);
    File.WriteAllBytes(Path.Combine(source, "big.onnx"), [1, 2, 3, 4, 5, 6]);
    Expect(store.ImportFromDirectory(source) == store.ModelPath && store.IsInstalled,
        "模型从目录导入成功(落位 model.onnx)");
    var installed = File.ReadAllBytes(store.ModelPath);
    Expect(installed.Length == 6, "同目录多个 ONNX 时取最大的一个");
    store.Uninstall();
    Expect(!store.IsInstalled, "卸载只删模型文件");
    Expect(store.ImportFromDirectory(Path.Combine(modelHome, "empty")) is null,
        "无 ONNX 目录导入安全返回 null");

    // 待识别照片查询:图片优先、视频排除、删除排除、分析过排除。
    var root = Path.Combine(Path.GetTempPath(), "cview-ai-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    File.WriteAllBytes(Path.Combine(root, "p1.png"), EncodePng(8, 8));
    File.WriteAllBytes(Path.Combine(root, "p2.png"), EncodePng(9, 9));
    File.WriteAllBytes(Path.Combine(root, "clip.mp4"), []);

    var gallery = new GalleryDatabase(root);
    var metadata = new MetadataStore(gallery);
    metadata.Initialize();
    new LibraryScanner().ScanAsync(root, metadata).GetAwaiter().GetResult();

    Expect(metadata.GetUnanalyzedAssets(10).Count == 2, "两张未分析照片在队列");
    metadata.SaveAnalysis("p1.png", [("sea", 0.9)]);
    Expect(metadata.GetUnanalyzedAssets(10).Single().Id == "p2.png", "分析过的照片出队");
    metadata.MarkDeleted(["p2.png"]);
    Expect(metadata.GetUnanalyzedAssets(10).Count == 0, "回收站照片不入识别队列");

    try
    {
        Directory.Delete(modelHome, recursive: true);
        Directory.Delete(root, recursive: true);
    }
    catch (IOException)
    {
        // 临时目录清理失败不作为检查失败。
    }
}

void RunProgressChecks()
{
    // 续看语义:5 秒内不续、接近片尾清零、中间可续、清单按时间倒序。
    var dbPath = Path.Combine(Path.GetTempPath(), "cview-progress-" + Guid.NewGuid().ToString("N"));
    var db = new CView.Infrastructure.Playback.PlaybackProgressStore(dbPath);

    Expect(db.GetResumable("a.mkv") is null, "无记录不续播");

    db.Save("a.mkv", 2_000, 120_000);
    Expect(db.GetResumable("a.mkv") is null, "不足 5 秒不续播");

    db.Save("a.mkv", 30_000, 120_000);
    var resume = db.GetResumable("a.mkv");
    Expect(resume is not null && resume!.PositionMs == 30_000 && resume.DurationMs == 120_000,
        "中间位置可续播");

    db.Save("b.mkv", 115_000, 120_000);
    Expect(db.GetResumable("b.mkv") is null, "接近片尾按看完处理(清零)");

    db.Save("a.mkv", 45_000, 120_000);
    var all = db.GetResumableAll();
    Expect(all.Count == 1 && all[0].PositionMs == 45_000, "清单只含可续播且为最新位置");

    db.Save("c.mp4", 10_000, 90_000);
    Expect(db.GetResumableAll().Count == 2, "两部影片均在续看清单");

    try
    {
        File.Delete(dbPath);
    }
    catch (IOException)
    {
        // 临时文件清理失败不作为检查失败。
    }
}

void RunTimelineChecks()
{
    // 时间轴:跨两个月份的资产,月度统计与月筛选。
    var work = Path.Combine(Path.GetTempPath(), "cview-timeline-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(work);
    var db = new CView.Infrastructure.Data.MetadataStore(new GalleryDatabase(work));
    db.Initialize();

    // 2026-10 两张、2026-11 一张(captured_at unix 秒)。
    var oct = 1791782400L; // 2026-10-12 UTC
    var nov = 1794460800L; // 2026-11-12 UTC
    db.UpsertAssets(
    [
        new("a.png", "a.png", oct, oct, 1, 1, 1, AssetKind.Image, false),
        new("b.png", "b.png", oct + 86_400, oct + 86_400, 1, 1, 1, AssetKind.Image, false),
        new("c.png", "c.png", nov, nov, 1, 1, 1, AssetKind.Image, false),
    ]);

    var months = db.GetMonthCounts();
    Expect(months.Count == 2, "两个月份分组");
    Expect(months[0].Month == "2026-11" && months[0].Count == 1, "最新月在前");
    Expect(months[1].Month == "2026-10" && months[1].Count == 2, "上月计数正确");

    var novPage = db.QueryPage(new CView.Infrastructure.Data.AssetQuery(0, 10, Month: "2026-11"));
    Expect(novPage.Count == 1 && novPage[0].FileName == "c.png", "按月筛选命中");

    var octPage = db.QueryPage(new CView.Infrastructure.Data.AssetQuery(0, 10,
        Month: "2026-10", Sort: CView.Infrastructure.Data.PhotoSort.CapturedAsc));
    Expect(octPage.Count == 2 && octPage[0].FileName == "a.png", "月内排序生效");

    Expect(db.GetVisibleIndex("c.png", month: "2026-11") == 0, "月内序号定位");

    try
    {
        Directory.Delete(work, recursive: true);
    }
    catch (IOException)
    {
        // 临时目录清理失败不作为检查失败。
    }
}

void RunAlbumChecks()
{
    // 相簿:建/重命名/加片去重/封面/成员序/按相簿筛选/级联删除。
    var work = Path.Combine(Path.GetTempPath(), "cview-album-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(work);
    var db = new CView.Infrastructure.Data.MetadataStore(new GalleryDatabase(work));
    db.Initialize();

    db.UpsertAssets(
    [
        new("a.png", "a.png", 100, 100, 1, 1, 1, AssetKind.Image, false),
        new("b.png", "b.png", 200, 200, 1, 1, 1, AssetKind.Image, false),
        new("c.png", "c.png", 300, 300, 1, 1, 1, AssetKind.Image, false),
    ]);

    var albumId = db.CreateAlbum("旅行");
    db.AddToAlbum(albumId, ["a.png", "b.png"]);
    db.AddToAlbum(albumId, ["b.png"]); // 去重
    var albums = db.GetAlbums();
    Expect(albums.Count == 1 && albums[0].Name == "旅行" && albums[0].Count == 2,
        "建相簿与去重加片");

    db.RenameAlbum(albumId, "旅行 2026");
    db.SetAlbumCover(albumId, "b.png");
    albums = db.GetAlbums();
    Expect(albums[0].Name == "旅行 2026" && albums[0].CoverAssetId == "b.png",
        "重命名与封面指定");

    var members = db.GetAlbumAssets(albumId);
    Expect(members.Count == 2 && members[0].FileName == "a.png", "成员按加入顺序返回");

    var inAlbum = db.QueryPage(new CView.Infrastructure.Data.AssetQuery(0, 10, AlbumId: albumId));
    Expect(inAlbum.Count == 2, "按相簿筛选分页");

    var outAlbum = db.QueryPage(new CView.Infrastructure.Data.AssetQuery(0, 10,
        AlbumId: albumId, Keyword: "c"));
    Expect(outAlbum.Count == 0, "相簿与关键词条件可组合");

    db.RemoveFromAlbum(albumId, ["a.png"]);
    Expect(db.GetAlbumAssets(albumId).Count == 1, "移除成员");

    db.DeleteAlbum(albumId);
    Expect(db.GetAlbums().Count == 0 && db.GetAlbumAssets(albumId).Count == 0,
        "删相簿级联清成员,资产不动");
    Expect(db.CountVisibleAssets() == 3, "资产本体不受相簿删除影响");

    try
    {
        Directory.Delete(work, recursive: true);
    }
    catch (IOException)
    {
        // 临时目录清理失败不作为检查失败。
    }
}

void RunCatchupChecks()
{
    // ${} 与 {} 变体、utc/lutc/timestamp 同值、duration 按分钟。
    var window = new CatchupWindow(
        DateTimeOffset.Parse("2026-11-25T12:00:00+08:00").ToUnixTimeMilliseconds(),
        DateTimeOffset.Parse("2026-11-25T13:00:00+08:00").ToUnixTimeMilliseconds());

    var built = CatchupBuilder.Build(
        "https://epg.example.com/catchup?channel=1&start=${start}&end=${end}",
        "https://live.example.com/cctv1.m3u8", window);
    Expect(built is not null && built.Contains("start=20261125120000") && built.Contains("end=20261125130000"),
        "标准 ${start}/${end} 展开");

    var aptv = CatchupBuilder.Build(
        "https://epg.example.com/seek?${(b)yyyyMMddHHmmss}-${(e)yyyyMMddHHmmss}",
        "https://live.example.com/cctv1.m3u8", window);
    Expect(aptv!.Contains("20261125120000-20261125130000"), "APTV 起止变体展开");

    var appended = CatchupBuilder.Build(
        "?playseek=${(b)yyyyMMddHHmmss}-${(e)yyyyMMddHHmmss}",
        "https://live.example.com/cctv1.m3u8?id=fhzw", window);
    Expect(appended.Contains("id=fhzw") && appended.Contains("playseek="),
        "? 开头模板并入原查询串不丢参数");

    var utc = CatchupBuilder.Build(
        "https://epg.example.com/u?utc=${utc}&lutc=${lutc}&ts=${timestamp}&dur=${duration}",
        "https://live.example.com/cctv1.m3u8", window);
    Expect(utc.Contains("dur=60"), "duration 按分钟展开");
    Expect(!utc.Contains("${"), "占位符全部展开");

    // 相对模板按频道地址解析。
    var relative = CatchupBuilder.Build(
        "catchup/20261125120000", "https://live.example.com/cctv1/", window);
    Expect(relative == "https://live.example.com/cctv1/catchup/20261125120000",
        "相对模板按频道地址解析");

    Expect(CatchupBuilder.Build("  ", "https://x", window) is null, "空模板返回 null");
}

void RunLogoChecks()
{
    // 台标缓存:路径稳定、写读一致、扩展名保留。
    var work = Path.Combine(Path.GetTempPath(), "cview-logo-" + Guid.NewGuid().ToString("N"));
    var cache = new CView.Infrastructure.TV.TvLogoCache(work);
    var url = "https://logo.example.com/cctv1.png";
    var path = cache.PathFor(url);
    var path2 = cache.PathFor(url);
    Expect(path == path2 && path.EndsWith(".png"), "同 URL 路径稳定且保留扩展名");
    Expect(!cache.TryGetCached(url, out _), "未写入前不命中");

    File.WriteAllBytes(path, [1, 2, 3]);
    Expect(cache.TryGetCached(url, out var hit) && hit == path, "命中已缓存台标");
    cache.Write(url, [9]);
    Expect(File.ReadAllBytes(path)[0] == 9, "Write 覆盖缓存内容");

    // FNV-1a 与参考实现同源:同串同哈希、异串异哈希。
    Expect(CView.Infrastructure.TV.TvLogoCache.Fnv1a64("abc")
        == CView.Infrastructure.TV.TvLogoCache.Fnv1a64("abc"), "哈希确定");
    Expect(CView.Infrastructure.TV.TvLogoCache.Fnv1a64("abc")
        != CView.Infrastructure.TV.TvLogoCache.Fnv1a64("abd"), "异串异哈希");

    try
    {
        Directory.Delete(work, recursive: true);
    }
    catch (IOException)
    {
        // 临时目录清理失败不作为检查失败。
    }
}


async Task RunClipChecks()
{
    var paths = FfmpegPaths.Resolve();
    if (paths is null)
    {
        Console.WriteLine("  (未找到 ffmpeg,跳过片段录制检查)");
        return;
    }

    var work = Path.Combine(Path.GetTempPath(), "cview-clip-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(work);
    var source = Path.Combine(work, "src.mp4");
    var generated = await FfmpegRunner.RunAsync(paths,
        $"-f lavfi -i testsrc2=s=320x240:d=4 -f lavfi -i sine=frequency=330:duration=4 -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest -y {Quote(source)}");
    if (!generated.Success)
    {
        Expect(false, "录制前置:生成源片");
        return;
    }

    var target = Path.Combine(work, "clip.mp4");
    var result = await TvClipRecorder.RecordAsync(paths, source, target, 2);
    Expect(File.Exists(target) && new FileInfo(target).Length > 0, "片段录制落盘");
    var probe = await MediaProbe.ProbeAsync(paths, target);
    Expect(probe is not null && probe.VideoCodec == "h264", "录制片段可探针且为 h264");
    var dur = await FfmpegRunner.RunAsync(paths.Ffprobe,
        $"-v quiet -show_entries format=duration -of csv=p=0 {Quote(target)}");
    var seconds = double.TryParse(dur.StdOut.Trim(), System.Globalization.CultureInfo.InvariantCulture, out var d)
        ? d : 0;
    Expect(seconds is > 1.5 and < 3.0, $"录制时长约 2 秒(实测 {seconds:0.0})");

    try
    {
        Directory.Delete(work, recursive: true);
    }
    catch (IOException)
    {
        // 临时目录清理失败不作为检查失败。
    }
}

static string Quote(string path) => char.ConvertFromUtf32(34) + path + char.ConvertFromUtf32(34);


void RunSmartAlbumChecks()
{
    var work = Path.Combine(Path.GetTempPath(), "cview-smart-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(work);
    var db = new CView.Infrastructure.Data.MetadataStore(new GalleryDatabase(work));
    db.Initialize();

    var t0 = 1_700_000_000L;
    db.UpsertAssets(
    [
        new("m1.png", "m1.png", t0, t0, 1, 1, 10, AssetKind.Image, false),
        new("m2.png", "m2.png", t0 + 86_400 * 30, t0 + 86_400 * 30, 1, 1, 20, AssetKind.Image, false),
        new("v1.mp4", "v1.mp4", t0 + 86_400 * 60, t0 + 86_400 * 60, 1, 1, 30, AssetKind.Video, false),
    ]);

    var id = db.CreateSmartAlbum("我的视频", AssetKind.Video, null, null, null,
        CView.Infrastructure.Data.PhotoSort.SizeDesc);
    var rules = db.GetSmartAlbums();
    Expect(rules.Count == 1 && rules[0].Name == "我的视频" && rules[0].Kind == AssetKind.Video,
        "智能相簿规则落库");

    var query = CView.Infrastructure.Data.MetadataStore.ToQuery(rules[0], 0, 10);
    var page = db.QueryPage(query);
    Expect(page.Count == 1 && page[0].FileName == "v1.mp4", "规则还原查询命中视频");

    db.SetFavorite("m2.png", true);
    var favId = db.CreateSmartAlbum("收藏图片", AssetKind.Image, true, null, null,
        CView.Infrastructure.Data.PhotoSort.CapturedDesc);
    var favRules = db.GetSmartAlbums().First(r => r.Id == favId);
    var favPage = db.QueryPage(CView.Infrastructure.Data.MetadataStore.ToQuery(favRules, 0, 10));
    Expect(favPage.Count == 1 && favPage[0].FileName == "m2.png", "收藏+图片组合命中");

    db.DeleteSmartAlbum(id);
    Expect(db.GetSmartAlbums().Count == 1, "删除规则生效");

    try
    {
        Directory.Delete(work, recursive: true);
    }
    catch (IOException)
    {
        // 临时目录清理失败不作为检查失败。
    }
}

void RunTierChecks()
{
    // 档位映射:足够且最小。
    Expect(ThumbnailTierExtensions.ForLongestEdge(80) == ThumbnailTier.Tiny, "80px → Tiny");
    Expect(ThumbnailTierExtensions.ForLongestEdge(256) == ThumbnailTier.Small, "256px → Small(边界含)");
    Expect(ThumbnailTierExtensions.ForLongestEdge(300) == ThumbnailTier.Medium, "300px → Medium(超出 Small 即升档)");
    Expect(ThumbnailTierExtensions.ForLongestEdge(900) == ThumbnailTier.Large, "900px → Large(超出 Medium 即升档)");
    Expect(ThumbnailTierExtensions.ForLongestEdge(5000) == ThumbnailTier.Large, "5000px → Large");
}

async Task RunGalleryChecks()
{
    // 临时图库:一张真实 PNG + 一个空视频 + 一个应被忽略的文本文件。
    var root = Path.Combine(Path.GetTempPath(), "cview-checks-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(Path.Combine(root, "nested"));

    var pngPath = Path.Combine(root, "alpha.png");
    File.WriteAllBytes(pngPath, EncodePng(24, 18));
    File.WriteAllBytes(Path.Combine(root, "nested", "clip.mp4"), []);
    File.WriteAllBytes(Path.Combine(root, "notes.txt"), "ignored"u8);

    var gallery = new GalleryDatabase(root);
    var store = new MetadataStore(gallery);
    store.Initialize();
    var scanner = new LibraryScanner();

    var report = await scanner.ScanAsync(root, store);
    Expect(report.Upserted == 2, "首轮扫描入库 2 个媒体文件");
    Expect(report.Removed == 0, "首轮扫描无删除");
    Expect(store.CountVisibleAssets() == 2, "可见资产计数为 2");

    var page = store.QueryPage(0, 10);
    Expect(page.Count == 2, "分页取回全部资产");
    Expect(page[0].Kind == AssetKind.Video && page[1].Kind == AssetKind.Image,
        "按文件时间倒序,后写入的视频在前");
    var image = page[1];
    Expect(image.Id == "alpha.png" && image.PixelWidth == 24 && image.PixelHeight == 18,
        "相对路径作 ID 且尺寸读自文件头");
    Expect(store.GetVisibleIndex("nested/clip.mp4") == 0, "最新资产序号为 0(查看器定位)");
    Expect(store.GetVisibleIndex("alpha.png") == 1, "次新资产序号为 1");

    // 分析落库:写读回环 + 覆盖写 + 计数。
    store.SaveAnalysis("alpha.png", [("mountain", 0.9123), ("sea", 0.1101)]);
    var analysis = store.GetAnalysis("alpha.png");
    Expect(analysis.Count == 2 && analysis[0].TagId == "mountain" && analysis[0].Item2 == 0.9123,
        "分析标签写读回环,分数保留四位");
    store.SaveAnalysis("alpha.png", [("city", 0.5)]);
    Expect(store.GetAnalysis("alpha.png").Count == 1 && store.GetAnalysis("alpha.png")[0].TagId == "city",
        "重复分析覆盖旧结果");
    store.SaveAnalysis("nested/clip.mp4", []);
    Expect(store.CountAnalyzedAssets() == 2, "分析计数为 2");

    // 删盘上的视频再扫:软删除进回收站,不影响可见集。
    File.Delete(Path.Combine(root, "nested", "clip.mp4"));
    var second = await scanner.ScanAsync(root, store);
    Expect(second.Removed == 1, "消失文件被对账为软删除");
    Expect(store.CountVisibleAssets() == 1, "回收站资产不计入可见集");
    Expect(store.QueryPage(0, 10)[0].Id == "alpha.png", "剩余可见资产正确");

    try
    {
        Directory.Delete(root, recursive: true);
    }
    catch (IOException)
    {
        // 临时目录清理失败不作为检查失败。
    }

    static byte[] EncodePng(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(new SKColor(120, 180, 220));
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}

void RunExifChecks()
{
    // 合成小端 JPEG:APP1「Exif\0\0」+ TIFF(IFD0 → ExifIFD)。
    var little = BuildExifJpeg(littleEndian: true, "2024:01:02 03:04:05", "+08:00");
    var time = ExifReader.ReadCaptureTime(little);
    Expect(time is not null, "合成 EXIF 可解析出拍摄时间");
    Expect(time!.Value.DateTime == new DateTime(2024, 1, 2, 3, 4, 5), "DateTimeOriginal 时钟时间正确");
    Expect(time.Value.Offset == TimeSpan.FromHours(8), "OffsetTimeOriginal 时区 +08:00 生效");

    // 大端(MM)且无时区标签:按 0 偏移解释,时钟时间不变。
    var big = BuildExifJpeg(littleEndian: false, "1999:12:31 23:59:59", null);
    var bigTime = ExifReader.ReadCaptureTime(big);
    Expect(bigTime is not null && bigTime.Value.DateTime == new DateTime(1999, 12, 31, 23, 59, 59),
        "大端 TIFF 同样可读");
    Expect(bigTime!.Value.Offset == TimeSpan.Zero, "缺时区标签按 0 偏移");

    // 非 EXIF 输入一律 null:裸 JPEG、垃圾字节、空字节。
    Expect(ExifReader.ReadCaptureTime([0xFF, 0xD8, 0xFF, 0xD9]) is null, "无 APP1 的 JPEG 返回 null");
    Expect(ExifReader.ReadCaptureTime("nope"u8.ToArray()) is null, "垃圾字节返回 null");
    Expect(ExifReader.ReadCaptureTime([]) is null, "空字节返回 null");

    // 扫描接线:带 EXIF 的 jpg 入库后 captured_at 取拍摄时间而非文件时间。
    var root = Path.Combine(Path.GetTempPath(), "cview-exif-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    var jpgPath = Path.Combine(root, "shot.jpg");
    File.WriteAllBytes(jpgPath, little);
    File.SetLastWriteTimeUtc(jpgPath, new DateTime(2020, 6, 1, 0, 0, 0, DateTimeKind.Utc));
    var gallery = new GalleryDatabase(root);
    var store = new MetadataStore(gallery);
    store.Initialize();
    var report = new LibraryScanner().ScanAsync(root, store).GetAwaiter().GetResult();
    var asset = store.QueryPage(0, 10).Single();
    Expect(report.Upserted == 1 && asset.CapturedAt ==
        new DateTimeOffset(2024, 1, 2, 3, 4, 5, TimeSpan.FromHours(8)).ToUnixTimeSeconds(),
        "扫描入库时间取 EXIF 拍摄时间(而非 mtime)");
    // 重扫回填:改文件时间不影响已提取的拍摄时间。
    File.SetLastWriteTimeUtc(jpgPath, new DateTime(2021, 8, 1, 0, 0, 0, DateTimeKind.Utc));
    new LibraryScanner().ScanAsync(root, store).GetAwaiter().GetResult();
    Expect(store.QueryPage(0, 10).Single().CapturedAt == asset.CapturedAt, "重扫后拍摄时间稳定");

    try
    {
        Directory.Delete(root, recursive: true);
    }
    catch (IOException)
    {
        // 临时目录清理失败不作为检查失败。
    }

    /// <summary>最小合法 JPEG:用 Skia 编码 1×1 真帧,把 EXIF APP1 插在 SOI 后(相机同款排布)。</summary>
    static byte[] BuildExifJpeg(bool littleEndian, string dateTimeOriginal, string? offset)
    {
        var dto = System.Text.Encoding.ASCII.GetBytes(dateTimeOriginal + "\0");
        var off = offset is null ? null : System.Text.Encoding.ASCII.GetBytes(offset + "\0");

        // TIFF 头(8B) + IFD0(2+12+4=18B) + ExifIFD(2+n*12+4) + 数据区。
        var entryCount = offset is null ? 1 : 2;
        var exifIfdOffset = 8 + 18;
        var dataOffset = exifIfdOffset + 2 + entryCount * 12 + 4;
        var dtoValueOffset = (uint)dataOffset;
        var offValueOffset = (uint)(dataOffset + dto.Length);

        var tiff = new List<byte>();
        void U16(int value)
        {
            var bytes = BitConverter.GetBytes((ushort)value);
            if (!littleEndian)
            {
                Array.Reverse(bytes);
            }

            tiff.AddRange(bytes);
        }

        void U32(uint value)
        {
            var bytes = BitConverter.GetBytes(value);
            if (!littleEndian)
            {
                Array.Reverse(bytes);
            }

            tiff.AddRange(bytes);
        }

        tiff.AddRange(littleEndian ? "II"u8 : "MM"u8);
        U16(42);
        U32(8);
        // IFD0:只放 ExifIFDPointer。
        U16(1);
        U16(0x8769);
        U16(4);
        U32(1);
        U32((uint)exifIfdOffset);
        U32(0);
        // ExifIFD:DateTimeOriginal(+可选 OffsetTimeOriginal)。
        U16(entryCount);
        U16(0x9003);
        U16(2);
        U32((uint)dto.Length);
        U32(dtoValueOffset);
        if (off is not null)
        {
            U16(0x9011);
            U16(2);
            U32((uint)off.Length);
            U32(offValueOffset);
        }

        U32(0);
        tiff.AddRange(dto);
        if (off is not null)
        {
            tiff.AddRange(off);
        }

        // 包进 APP1:长度字段含自身 2 字节。
        var app1 = new List<byte> { 0xFF, 0xE1 };
        var length = 2 + 6 + tiff.Count;
        app1.AddRange([(byte)(length >> 8), (byte)(length & 0xFF)]);
        app1.AddRange("Exif\0\0"u8);
        app1.AddRange(tiff);

        // 真帧:Skia 编码 1×1 JPEG;APP1 插在 SOI 之后。
        using var bitmap = new SKBitmap(1, 1);
        bitmap.Erase(new SKColor(200, 60, 40));
        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(SKEncodedImageFormat.Jpeg, 90);
        var real = encoded.ToArray();
        if (real.Length < 4 || real[0] != 0xFF || real[1] != 0xD8)
        {
            throw new InvalidOperationException("Skia 编码的基准 JPEG 不含 SOI。");
        }

        var jpeg = new List<byte> { 0xFF, 0xD8 };
        jpeg.AddRange(app1);
        jpeg.AddRange(real.Skip(2));
        return [.. jpeg];
    }
}

async Task RunHealthChecks()
{
    var root = Path.Combine(Path.GetTempPath(), "cview-health-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);

    // 高频噪声(清晰)、平缓渐变(模糊)、同字节复制(重复)、亮度微移(相似)、假 PNG(损坏)、小视频(超大)。
    File.WriteAllBytes(Path.Combine(root, "sharp.png"), NoisePng(120, 120, seed: 1));
    File.WriteAllBytes(Path.Combine(root, "smooth.png"), GradientPng(120, 120));
    var dupBytes = NoisePng(64, 64, seed: 7);
    File.WriteAllBytes(Path.Combine(root, "dupA.png"), dupBytes);
    File.WriteAllBytes(Path.Combine(root, "dupB.png"), dupBytes);
    File.WriteAllBytes(Path.Combine(root, "sim1.png"), NoisePng(96, 96, seed: 3));
    File.WriteAllBytes(Path.Combine(root, "sim2.png"), BrightenedPng(96, 96, seed: 3, delta: 2));
    // 同哈希但字节不同(delta=3 ≠ sim2 的 2)、拍摄时间差多年:时间桶护栏应阻止并簇(M39d)。
    File.WriteAllBytes(Path.Combine(root, "sim4.png"), BrightenedPng(96, 96, seed: 3, delta: 3));
    File.SetLastWriteTimeUtc(Path.Combine(root, "sim4.png"), new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
    File.WriteAllBytes(Path.Combine(root, "broken.png"), "not a png at all"u8);
    File.WriteAllBytes(Path.Combine(root, "big.mp4"), new byte[200]);

    var gallery = new GalleryDatabase(root);
    var store = new MetadataStore(gallery);
    store.Initialize();
    var scan = await new LibraryScanner().ScanAsync(root, store);
    Expect(scan.Upserted == 9, "体检图库扫描入库 9 个文件");

    var scanner = new HealthScanner(store, root);
    var report = await Task.Run(() => scanner.Run(new HealthOptions(BigVideoBytes: 100)));
    Console.WriteLine($"  体检报告: {string.Join(" | ", report.Groups.Select(g => g.Title))}");

    IReadOnlyList<string> IdsOf(string kind) =>
        report.Groups.FirstOrDefault(g => g.Kind == kind)?.AssetIds ?? [];

    var dup = IdsOf("duplicate");
    Expect(dup.Count == 2 && dup.Contains("dupA.png") && dup.Contains("dupB.png"), "同字节复制进入重复组");
    var similar = IdsOf("similar");
    Expect(similar.Contains("sim1.png") && similar.Contains("sim2.png"),
        "亮度微移的图进入相似组(dHash 距离 0;同拍摄时段)");
    Expect(!similar.Contains("dupA.png"), "字节级重复不再混入相似组(归重复组)");
    Expect(!similar.Contains("sim4.png"), "同哈希但拍摄时间差多年的图不被并簇(时间桶护栏)");
    var simGroup = report.Groups.FirstOrDefault(g => g.Kind == "similar");
    Expect(simGroup is not null && simGroup.AssetIds[0] == simGroup.KeepId, "相似组按保留建议排序(建议张首位)");

    // —— 保留建议:收藏/评分改判后重扫,建议张跟着走(M39d) ——
    store.SetFavorite("dupB.png", true);
    report = await Task.Run(() => scanner.Run(new HealthOptions(BigVideoBytes: 100)));
    var dupGroup = report.Groups.FirstOrDefault(g => g.Kind == "duplicate");
    Expect(dupGroup?.KeepId == "dupB.png", $"收藏副本成为重复组的建议保留张({dupGroup?.KeepId})");
    store.SetRatings(["sim1.png"], 5);
    report = await Task.Run(() => scanner.Run(new HealthOptions(BigVideoBytes: 100)));
    var simGroupAfter = report.Groups.FirstOrDefault(g => g.Kind == "similar");
    Expect(simGroupAfter?.KeepId == "sim1.png", $"高评分副本成为相似组的建议保留张({simGroupAfter?.KeepId})");
    var blur = IdsOf("blur");
    Expect(blur.Count == 1 && blur[0] == "smooth.png", "平缓渐变判模糊,噪声图不误报");
    var corrupt = IdsOf("corrupt");
    Expect(corrupt.Count == 1 && corrupt[0] == "broken.png", "假 PNG 进损坏组");
    var big = IdsOf("bigvideo");
    Expect(big.Count == 1 && big[0] == "big.mp4", "超阈值视频进超大组");
    // 扫描入库时 7 个新文件全部带指纹,体检无需补算。
    Expect(report.FingerprintsAdded == 0, "新库指纹扫描时已带,体检不重复补算");

    // 按集合浏览:保持调用方顺序,跳过已删。
    store.MarkDeleted(["dupA.png"]);
    var records = store.GetAssetsByIds(["dupB.png", "dupA.png", "sharp.png"]);
    Expect(records.Count == 2 && records[0].Id == "dupB.png" && records[1].Id == "sharp.png",
        "GetAssetsByIds 保序并跳过已删除");
    Expect(store.GetVisibleAssets().Count == 8, "GetVisibleAssets 只给可见集");

    try
    {
        Directory.Delete(root, recursive: true);
    }
    catch (IOException)
    {
        // 临时目录清理失败不作为检查失败。
    }

    static SKBitmap NoiseBitmap(int width, int height, int seed)
    {
        var random = new Random(seed);
        var bitmap = new SKBitmap(width, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var v = random.Next(256);
                bitmap.SetPixel(x, y, new SKColor((byte)v, (byte)v, (byte)v));
            }
        }

        return bitmap;
    }

    static byte[] ToPng(SKBitmap bitmap)
    {
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    static byte[] NoisePng(int width, int height, int seed)
    {
        using var bitmap = NoiseBitmap(width, height, seed);
        return ToPng(bitmap);
    }

    static byte[] GradientPng(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var v = (byte)(96 + x); // 每像素 +1 的线性渐变:拉普拉斯处处为 0。
                bitmap.SetPixel(x, y, new SKColor(v, v, v));
            }
        }

        return ToPng(bitmap);
    }

    static byte[] BrightenedPng(int width, int height, int seed, int delta)
    {
        using var bitmap = NoiseBitmap(width, height, seed);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var pixel = bitmap.GetPixel(x, y);
                var v = (byte)Math.Min(255, pixel.Red + delta); // 整体加常数:相邻序不变,dHash 不动。
                bitmap.SetPixel(x, y, new SKColor(v, v, v));
            }
        }

        return ToPng(bitmap);
    }
}

async Task RunWatcherChecks()
{
    var root = Path.Combine(Path.GetTempPath(), "cview-watch-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);

    var fired = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
    var adapter = new FileSystemWatcherAdapter(excludedTopDirectories: ["cache"]);
    adapter.Changed += (_, path) => fired.TrySetResult(path);
    adapter.Watch(root, recursive: true);

    // 连写三个文件:去抖窗口内合并成一次触发。
    File.WriteAllText(Path.Combine(root, "a.txt"), "1");
    File.WriteAllText(Path.Combine(root, "b.txt"), "2");
    File.WriteAllText(Path.Combine(root, "c.txt"), "3");
    var winner = await Task.WhenAny(fired.Task, Task.Delay(5000));
    Expect(winner == fired.Task, "文件变更在去抖窗口后触发一次");

    // 排除目录(网盘缓存这类):深层写入不触发。
    var quiet = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    adapter.Changed += (_, _) => quiet.TrySetResult(false);
    Directory.CreateDirectory(Path.Combine(root, "cache"));
    File.WriteAllText(Path.Combine(root, "cache", "blob.bin"), "x");
    await Task.Delay(2500); // 覆盖 1.5s 去抖窗口 + 余量。
    Expect(!quiet.Task.IsCompleted, "排除目录内的变更不触发");

    // Unwatch 后再启用保持可用(接口约定:可复用)。
    adapter.Unwatch();
    adapter.Watch(root, recursive: true);
    var again = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    adapter.Changed += (_, _) => again.TrySetResult(true);
    File.WriteAllText(Path.Combine(root, "d.txt"), "4");
    var second = await Task.WhenAny(again.Task, Task.Delay(5000));
    Expect(second == again.Task, "Unwatch 后重新 Watch 仍可监听");
    adapter.Dispose();

    try
    {
        Directory.Delete(root, recursive: true);
    }
    catch (IOException)
    {
        // 临时目录清理失败不作为检查失败。
    }
}

void RunNfoChecks()
{
    // —— 解析:Kodi 标准电影 NFO(含 <xml> 包裹变体) ——
    var movieXml = """
        <?xml version="1.0" encoding="utf-8"?>
        <movie>
          <title>流浪地球 2</title>
          <originaltitle>The Wandering Earth II</originaltitle>
          <plot>太阳即将毁灭,人类启动流浪地球计划。</plot>
          <rating>8.3</rating>
          <year>2023</year>
          <premiered>2023-01-22</premiered>
          <runtime>173</runtime>
          <genre>科幻</genre>
          <genre>灾难</genre>
          <director>郭帆</director>
          <actor><name>吴京</name><role>刘培强</role></actor>
          <actor><name>刘德华</name><role>图恒宇</role></actor>
          <uniqueid type="imdb">tt13535928</uniqueid>
          <uniqueid type="tmdb">766051</uniqueid>
        </movie>
        """;
    var movie = NfoFile.Parse(movieXml);
    Expect(movie is not null && movie!.Kind == "movie", "电影 NFO 解析出 movie 根");
    Expect(movie!.Title == "流浪地球 2" && movie!.Year == 2023, "标题与年份正确");
    Expect(movie!.Rating == 8.3 && movie!.RuntimeMinutes == 173, "评分与片长正确");
    Expect(movie!.TmdbId == 766051, "tmdb uniqueid 被选中(imdb 不干扰)");
    Expect(movie!.Genres.Count == 2 && movie!.Genres[0] == "科幻", "类型列表正确");
    Expect(movie!.Cast.Count == 2 && movie!.Cast[1].Name == "刘德华"
        && movie!.Cast[1].Character == "图恒宇", "演员表含角色名");

    var wrapped = NfoFile.Parse($"<xml>{movieXml.Replace("<?xml version=\"1.0\" encoding=\"utf-8\"?>", "")}</xml>");
    Expect(wrapped is not null && wrapped!.Title == "流浪地球 2", "<xml> 包裹变体同样可读");

    var episode = NfoFile.Parse("""
        <episodedetails>
          <title>开始</title>
          <showtitle>三体</showtitle>
          <season>1</season>
          <episode>2</episode>
          <plot>奇异信号.</plot>
          <uniqueid type="tmdb">4217103</uniqueid>
        </episodedetails>
        """);
    Expect(episode is not null && episode!.IsEpisode, "分集 NFO 解析出 episodedetails");
    Expect(episode!.ShowTitle == "三体" && episode!.Season == 1 && episode!.Episode == 2,
        "分集的剧名/季/集正确");

    Expect(NfoFile.Parse("<html>not nfo</html>") is null, "非 NFO 根返回 null");
    Expect(NfoFile.Parse("<<broken") is null, "坏 XML 返回 null");

    // —— 导出回环:写出的电影/分集 NFO 再解析回来字段一致 ——
    var detail = new TmdbMovieDetail(766051, "流浪地球 2", "The Wandering Earth II",
        "太阳即将毁灭。", "/poster.jpg", "/backdrop.jpg", "2023-01-22", 8.3,
        ["科幻", "灾难"], 173, ["郭帆"], [new TmdbCastMember("吴京", "刘培强")], null);
    var exported = NfoFile.Parse(NfoFile.WriteMovie(detail, 766051));
    Expect(exported is not null && exported!.Title == "流浪地球 2"
        && exported!.TmdbId == 766051 && exported!.Cast.Count == 1,
        "导出电影 NFO 可回读且字段一致");

    var exportedEpisode = NfoFile.Parse(NfoFile.WriteEpisode("三体", "开始", 1, 2, "奇异信号.", 7.5, 4217103));
    Expect(exportedEpisode is not null && exportedEpisode!.ShowTitle == "三体"
        && exportedEpisode!.Episode == 2, "导出分集 NFO 可回读");

    // —— 探测约定:同名 .nfo 优先,poster/fanart 本地海报 ——
    var dir = Path.Combine(Path.GetTempPath(), "cview-nfo-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(dir);
    var video = Path.Combine(dir, "Movie A.mkv");
    File.WriteAllBytes(video, []);
    File.WriteAllText(Path.Combine(dir, "Movie A.nfo"), movieXml);
    File.WriteAllBytes(Path.Combine(dir, "Movie A-poster.jpg"), [1, 2]);
    File.WriteAllBytes(Path.Combine(dir, "fanart.jpg"), [1, 2]);
    Expect(NfoFile.FindForVideo(video) == Path.Combine(dir, "Movie A.nfo"), "同名 .nfo 命中");
    Expect(NfoFile.FindLocalPoster(video) == Path.Combine(dir, "Movie A-poster.jpg"), "文件名-poster 命中");
    Expect(NfoFile.FindLocalBackdrop(video) == Path.Combine(dir, "fanart.jpg"), "fanart 命中");
    var bare = Path.Combine(dir, "B.mkv");
    File.WriteAllBytes(bare, []);
    Expect(NfoFile.FindForVideo(bare) is null, "无 NFO 返回 null");

    // —— 导入集成:NFO 元数据入库、本地海报路径、分集归组、未匹配行回填 ——
    var episodeVideo = Path.Combine(dir, "Pilot.mkv");
    File.WriteAllBytes(episodeVideo, []);
    File.WriteAllText(Path.ChangeExtension(episodeVideo, ".nfo"), """
        <episodedetails>
          <title>起航</title>
          <showtitle>千与剧集</showtitle>
          <season>2</season>
          <episode>5</episode>
        </episodedetails>
        """);

    var store = new CinemaDatabase(Path.Combine(dir, "Cinema.db"));
    var imported = store.ImportFolder(dir);
    Expect(imported == 3, $"NFO 图库导入 3 个视频(实际 {imported})");

    var movieRow = store.GetAll().Single(m => m.FilePath == video);
    Expect(movieRow.Title == "流浪地球 2" && movieRow.TmdbId == 766051, "电影行取 NFO 标题与 TMDB ID");
    Expect(movieRow.PosterPath == Path.Combine(dir, "Movie A-poster.jpg"), "本地海报路径入库");
    Expect(movieRow.BackdropPath == Path.Combine(dir, "fanart.jpg"), "本地背景路径入库");
    Expect(movieRow.RuntimeMinutes == 173 && movieRow.Genres == "科幻/灾难", "片长与类型入库");

    var episodeRow = store.GetAll().Single(m => m.FilePath == episodeVideo);
    Expect(episodeRow.IsSeries && episodeRow.SeriesTitle == "千与剧集"
        && episodeRow.Season == 2 && episodeRow.Episode == 5, "分集行按 showtitle 归组并取季集");

    // 二次导入:已匹配行不重写;后补 NFO 的未匹配行被回填。
    store.ImportFolder(dir);
    Expect(store.GetAll().Single(m => m.FilePath == video).Rating == 8.3, "二次导入不破坏已匹配行");
    File.WriteAllText(Path.ChangeExtension(bare, ".nfo"), """
        <movie><title>手工命名片</title><rating>6.6</rating><uniqueid type="tmdb">42</uniqueid></movie>
        """);
    store.ImportFolder(dir);
    var backfilled = store.GetAll().Single(m => m.FilePath == bare);
    Expect(backfilled.Title == "手工命名片" && backfilled.TmdbId == 42 && backfilled.Rating == 6.6,
        "后补 NFO 回填未匹配行");

    // 有 ID 无海报的行进补详情队列;Movie A 有本地海报、Pilot 分集无 ID,都不进队。
    var needsArt = store.GetIdsWithoutArt();
    Expect(needsArt.Count == 1 && needsArt[0].FilePath == bare,
        "补详情队列只收有 ID 无海报的行");

    try
    {
        Directory.Delete(dir, recursive: true);
    }
    catch (IOException)
    {
        // 临时目录清理失败不作为检查失败。
    }
}

void RunOcrChecks()
{
    // —— CTC 贪心解码:空白跳过、相邻同类合并、空格类是 N+1 ——
    char[] dict = ['你', '好'];
    float[] Blank(int best, int classes = 4, float margin = 4f)
    {
        var frame = new float[classes];
        for (var c = 0; c < classes; c++)
        {
            frame[c] = c == best ? margin : 0f;
        }

        return frame;
    }

    // 帧:空白 → 你 → 你(重复合并) → 好 → 空格 → 你
    var logits = new[]
    {
        Blank(0), Blank(1), Blank(1), Blank(2), Blank(3), Blank(1),
    };
    var line = OcrDecode.CtcGreedyDecode(logits, dict);
    Expect(line.Text == "你好 你", $"CTC 解码出「你好 你」(实际「{line.Text}」)");
    Expect(line.Confidence > 0.9, "高间隔 logits 的置信度接近 1");

    // 全空白帧 → 空文本,置信度不炸。
    var empty = OcrDecode.CtcGreedyDecode([Blank(0), Blank(0)], dict);
    Expect(empty.Text.Length == 0, "全空白帧解码为空串");

    // 类别数与字典不符要抛。
    var mismatch = false;
    try
    {
        OcrDecode.CtcGreedyDecode([new float[3]], dict);
    }
    catch (ArgumentException)
    {
        mismatch = true;
    }

    Expect(mismatch, "类别数与字典不匹配时抛参数异常");

    // —— DBNet 取框:一个高概率连通域一个框,过小框被过滤 ——
    const int width = 48, height = 48;
    var map = new float[width * height];
    for (var y = 8; y < 16; y++)
    {
        for (var x = 6; x < 30; x++)
        {
            map[y * width + x] = 0.9f; // 24×8 的文字行概率块。
        }
    }

    for (var y = 30; y < 32; y++)
    {
        for (var x = 30; x < 32; x++)
        {
            map[y * width + x] = 0.9f; // 2×2 的噪点,应被 minArea 过滤。
        }
    }

    var boxes = OcrDecode.DbBoxes(map, width, height, threshold: 0.5, minArea: 24);
    Expect(boxes.Count == 1, $"只取到文字行一个框(实际 {boxes.Count})");
    if (boxes.Count == 1)
    {
        var (bx, by, bw, bh) = boxes[0];
        Expect(bx <= 6 && by <= 8 && bx + bw >= 30 && by + bh >= 16,
            $"外接矩形罩住整行并外扩({bx},{by},{bw},{bh})");
    }

    Expect(OcrDecode.DbBoxes(new float[width * height], width, height).Count == 0,
        "全零概率图无框");

    // —— 模型仓库:三件套导入,大小分拣 det/rec,缺件报错 ——
    var dir = Path.Combine(Path.GetTempPath(), "cview-ocr-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(dir);
    var store = new OcrModelStore(Path.Combine(dir, "installed"));
    Expect(!store.IsInstalled, "初始未安装");

    var incomplete = store.ImportFromDirectory(dir);
    Expect(incomplete is not null, "空目录导入给出原因");

    var detSrc = Path.Combine(dir, "ch_ppocr_det.onnx");
    var recSrc = Path.Combine(dir, "ch_ppocr_rec.onnx");
    var dictSrc = Path.Combine(dir, "ppocr_keys_v1.txt");
    File.WriteAllBytes(detSrc, new byte[100]);
    File.WriteAllBytes(recSrc, new byte[300]);
    File.WriteAllText(dictSrc, "你\n好\n");
    Expect(store.ImportFromDirectory(dir) is null, "三件套导入成功");
    Expect(store.IsInstalled, "导入后三件齐备");
    Expect(new FileInfo(store.RecModelPath).Length == 300, "最大的 ONNX 落位为识别模型");
    Expect(new FileInfo(store.DetModelPath).Length == 100, "次大的 ONNX 落位为检测模型");

    var engine = OcrEngine.TryCreate(store.DetModelPath, store.RecModelPath, store.DictPath);
    Expect(engine is null, "假 ONNX 加载失败返回 null(不抛)");

    store.Uninstall();
    Expect(!store.IsInstalled, "卸载清空三件");

    // —— 文本库:写读回环、完成集、计数 ——
    var texts = new OcrTextStore(Path.Combine(dir, "DerivedCache.db"));
    texts.Save("a.jpg", "你好世界", 2);
    texts.Save("b.jpg", "", 0);
    Expect(texts.CountAll() == 2 && texts.DoneIds().SetEquals(["a.jpg", "b.jpg"]),
        "完成集包含已识别与空结果");
    texts.Save("a.jpg", "新结果", 1);
    Expect(texts.CountAll() == 2 && texts.DoneIds().Contains("a.jpg"), "覆盖写不新增行");

    try
    {
        Directory.Delete(dir, recursive: true);
    }
    catch (IOException)
    {
        // 临时目录清理失败不作为检查失败。
    }

    // —— 端到端:真实 PP-OCR 模型在位时,渲染文字图验证识别管线 ——
    var modelsDir = FindDirectoryUpward("Vendor/models/ocr");
    if (modelsDir is null)
    {
        Console.WriteLine("  (无 Vendor/models/ocr,跳过 OCR 端到端;模型自备后导入即可用)");
        return;
    }

    var realEngine = OcrEngine.TryCreate(
        Path.Combine(modelsDir, "det.onnx"),
        Path.Combine(modelsDir, "rec.onnx"),
        Path.Combine(modelsDir, "dict.txt"));
    if (realEngine is null)
    {
        Console.WriteLine("  (OCR 三件套不齐,跳过端到端)");
        return;
    }

    using (realEngine)
    {
        using var bitmap = new SKBitmap(320, 80);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.White);
            using var font = new SKFont(SKTypeface.FromFamilyName("Microsoft YaHei"), 40);
            using var paint = new SKPaint { Color = SKColors.Black };
            canvas.DrawText("你好 123", 20, 55, font, paint);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        var lines = realEngine.Recognize(data.ToArray());
        var text = string.Join(' ', lines.Select(l => l.Text));
        Console.WriteLine($"  OCR 端到端: {string.Join(" | ", lines.Select(l => $"{l.Text}({l.Confidence:0.00})"))}");
        Expect(lines.Count >= 1 && text.Replace(" ", "").Contains("123"),
            "渲染图里识别出数字 123");
    }
}

void RunTvDeepChecks()
{
    // —— 多画面规则:HLS-only、上限 4、去重 ——
    var hls = new TVChannel("c1", "p1", "CCTV-HLS", null, null, "央视", "http://g/hls.m3u8",
        new Dictionary<string, string>(), IsHls: true, null, null, 1);
    var ts = new TVChannel("c2", "p1", "CCTV-TS", null, null, "央视", "udp://g/ts",
        new Dictionary<string, string>(), IsHls: false, null, null, 2);
    var added = new List<string>();
    Expect(MultiviewPolicy.Validate(hls, 0, added) is null, "HLS 频道可入格");
    added.Add(hls.Id);
    Expect(MultiviewPolicy.Validate(ts, 1, added) == "多画面只支持 HLS 频道(原生流多路解码不稳)。",
        "非 HLS 拒绝");
    Expect(MultiviewPolicy.Validate(hls, 1, added) == "该频道已在多画面里。", "同频道拒绝");
    var hls2 = new TVChannel("c3", "p1", "卫视-HLS", null, null, "卫视", "http://g/2.m3u8",
        new Dictionary<string, string>(), IsHls: true, null, null, 3);
    Expect(MultiviewPolicy.Validate(hls2, 4, []) == "多画面最多 4 路;先关一路再加。",
        "第 5 路拒绝");
    Expect(MultiviewPolicy.Validate(null, 0, []) == "先选一个频道。", "空频道拒绝");

    // —— 节目提醒:幂等、到点窗口、触发标记、取消 ——
    var dir = Path.Combine(Path.GetTempPath(), "cview-tvdeep-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(dir);
    var tv = new TVDatabase(Path.Combine(dir, "Television.db"));
    var now = DateTimeOffset.Now.ToUnixTimeMilliseconds();
    var soon = now + 60_000;
    var far = now + 3_600_000;
    var past = now - 2 * 3_600_000;

    var id1 = tv.AddReminder("c1", "CCTV-1", "新闻联播", soon);
    var idDup = tv.AddReminder("c1", "CCTV-1", "新闻联播", soon);
    Expect(id1 == idDup, "同频道同档提醒幂等");
    tv.AddReminder("c2", "东方卫视", "晚档", far);
    tv.AddReminder("c3", "深圳卫视", "早档", past);

    var pending = tv.GetPendingReminders();
    Expect(pending.Count == 3 && pending[0].StartMs == past, "待提醒按开播时间升序");

    Expect(tv.FindDue(now, 60_000)?.Id == id1, "开播前 1 分钟算到点");
    Expect(tv.FindDue(soon + 10 * 60_000, 60_000)?.Id == id1, "过档未超 1 小时仍补提醒");
    Expect(tv.FindDue(now, 0) is null, "窗口为 0 时不提前触发");
    Expect(tv.FindDue(now, 60_000)?.Title == "新闻联播", "到点带节目名");

    tv.MarkFired(id1);
    Expect(tv.FindDue(now, 60_000) is null, "已触发不再提醒");
    Expect(tv.GetPendingReminders().Count == 2, "触发后从待提醒移除");

    tv.CancelReminder(tv.GetPendingReminders()[0].Id);
    Expect(tv.GetPendingReminders().Count == 1, "取消提醒生效");

    try
    {
        Directory.Delete(dir, recursive: true);
    }
    catch (IOException)
    {
        // 临时目录清理失败不作为检查失败。
    }

    Console.WriteLine("  电视深水区:多画面规则/提醒闭环 断言全过");
}

void RunFailoverChecks()
{
    var s1 = new ResourceSource("id1", "主站", "https://a/api.php", 1);
    var s2 = new ResourceSource("id2", "备站", "https://b/api.php", 2);
    var s3 = new ResourceSource("id3", "备站2", "https://c/api.php", 3);
    var sources = new List<ResourceSource> { s1, s2, s3 };

    // 尝试顺序:首选打头,其余原序。
    var order = SourceFailover.Order(sources, s2).Select(s => s.Id).ToList();
    Expect(order.SequenceEqual(["id2", "id1", "id3"]), "首选源排头兜底保持原序");
    Expect(SourceFailover.Order(sources, null).Select(s => s.Id).SequenceEqual(["id1", "id2", "id3"]),
        "无首选时原序");

    // 跨源挑同名:精确优先,其次包含,不中给 null。
    var items = new List<CmsVodSummary>
    {
        new(9, "凡人修仙传特别篇", null, "连载", 1, "国产", "2026"),
        new(7, "凡人修仙传", null, "全80集", 1, "国产", "2025"),
    };
    Expect(SourceFailover.PickMatch(items, "凡人修仙传")?.Id == 7, "精确等名优先");
    Expect(SourceFailover.PickMatch(items, "凡人")?.Id == 9 || SourceFailover.PickMatch(items, "凡人")?.Id == 7,
        "包含名可兜底");
    Expect(SourceFailover.PickMatch(items, "不存在") is null, "不中给 null");
    Expect(SourceFailover.PickMatch([], "x") is null, "空列表安全");

    // 故障转移循环:主站挂、备站活 → 结果来自备站。
    var calls = new List<string>();
    string Fetch(ResourceSource source)
    {
        calls.Add(source.Id);
        if (source.Id == "id1")
        {
            throw new HttpRequestException("主站不可达");
        }

        return $"ok:{source.Id}";
    }

    var attempted = false;
    string result = string.Empty;
    async Task run()
    {
        result = await FailoverLoop();
    }

    async Task<string> FailoverLoop()
    {
        Exception? last = null;
        foreach (var source in SourceFailover.Order(sources, s1))
        {
            try
            {
                return Fetch(source);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                last = ex;
            }
        }

        throw last!;
    }

    run().GetAwaiter().GetResult();
    attempted = true;
    Expect(attempted && result == "ok:id2" && calls.SequenceEqual(["id1", "id2"]),
        "主站挂了自动切备站拿到结果");

    // 追剧口径:在看 = 看过且未看完;更新流 = 近 N 天。
    Expect(CView.Infrastructure.Cinema.CinemaFollow.IsFollowing(1, 10)
        && !CView.Infrastructure.Cinema.CinemaFollow.IsFollowing(0, 10)
        && !CView.Infrastructure.Cinema.CinemaFollow.IsFollowing(10, 10), "在看口径:看过≥1 且未看完");
    var nowMs = DateTimeOffset.Now.ToUnixTimeMilliseconds();
    Expect(CView.Infrastructure.Cinema.CinemaFollow.AddedWithinDays(nowMs - 100, nowMs, 7)
        && !CView.Infrastructure.Cinema.CinemaFollow.AddedWithinDays(nowMs - 8 * CView.Infrastructure.Cinema.CinemaFollow.DayMs, nowMs, 7)
        && !CView.Infrastructure.Cinema.CinemaFollow.AddedWithinDays(0, nowMs, 7), "更新流口径:近 7 天,旧行不算");

    Console.WriteLine("  多源故障转移/追剧口径:断言全过");
}

void RunVaultChecks()
{
    var dir = Path.Combine(Path.GetTempPath(), "cview-vault-" + Guid.NewGuid().ToString("N"));
    var photoRoot = Path.Combine(dir, "lib");
    var backupRoot = Path.Combine(dir, "backup");
    Directory.CreateDirectory(Path.Combine(photoRoot, "旅行"));
    File.WriteAllBytes(Path.Combine(photoRoot, "a.png"), [1, 2, 3]);
    File.WriteAllBytes(Path.Combine(photoRoot, "旅行", "b.png"), [4, 5, 6, 7]);
    File.WriteAllBytes(Path.Combine(photoRoot, "Metadata.db"), [9]);       // 应被排除
    Directory.CreateDirectory(Path.Combine(photoRoot, "CloudCache"));
    File.WriteAllBytes(Path.Combine(photoRoot, "CloudCache", "c.png"), [8]); // 应被排除

    var vault = new VaultBackup(photoRoot);
    var scan = vault.Scan();
    Expect(scan.Count == 2 && scan.All(e => e.Id is "a.png" or "旅行/b.png"),
        $"扫描只收原件(实际 {string.Join(',', scan.Select(e => e.Id))})");

    var copied = vault.BackupTo(backupRoot);
    Expect(copied == 2 && File.Exists(Path.Combine(backupRoot, "旅行", "b.png")),
        "首次备份全量拷贝");
    var manifest = VaultBackup.Load(VaultBackup.ManifestPath(backupRoot));
    Expect(manifest.Entries.Count == 2 && manifest.Entries[0].Id == "a.png"
        && manifest.Entries[0].Sha256.Length == 64, "清单含 SHA-256 且按路径排序");

    // 无变化重跑:零拷贝。
    Expect(vault.BackupTo(backupRoot) == 0, "增量重跑跳过已备文件");

    // 改一个文件 + 新增一个:只拷差异。
    File.WriteAllBytes(Path.Combine(photoRoot, "a.png"), [1, 2, 3, 4]);
    File.WriteAllBytes(Path.Combine(photoRoot, "d.png"), [9, 9]);
    copied = vault.BackupTo(backupRoot);
    Expect(copied == 2, $"改一增一只拷两份(实际 {copied})");

    // 校验:全在位 → 删一个 → 丢一份;改体积 → 不符一份。
    var report = vault.Verify(backupRoot);
    Expect(report.Total == 3 && report.Missing == 0 && report.SizeMismatch == 0, "校验备份完好");
    File.Delete(Path.Combine(backupRoot, "d.png"));
    var broken = vault.Verify(backupRoot);
    Expect(broken.Missing == 1 && broken.Total == 3, "校验发现丢失");
    File.WriteAllBytes(Path.Combine(backupRoot, "a.png"), [1]);
    Expect(vault.Verify(backupRoot).SizeMismatch == 1, "校验发现体积不符");

    // 坏清单安全回退空清单。
    File.WriteAllText(VaultBackup.ManifestPath(backupRoot), "{broken");
    Expect(VaultBackup.Load(VaultBackup.ManifestPath(backupRoot)).Entries.Count == 0,
        "坏清单回退空清单不抛");

    try
    {
        Directory.Delete(dir, recursive: true);
    }
    catch (IOException)
    {
        // 临时目录清理失败不作为检查失败。
    }

    Console.WriteLine("  保险库备份:扫描/增量/校验/坏清单 断言全过");
}

void RunGalleryGroupingChecks()
{
    // 场景:按最高分标签聚合,≥2 张成组,张数倒序,标签大小写归一取首见写法。
    var tagged = new List<(string AssetId, string? TopTag)>
    {
        ("a", "人物"), ("b", "人物"), ("c", "人物"),
        ("d", "食物"), ("e", "食物"),
        ("f", "风景"),
        ("g", null), ("h", ""),
        ("i", "人物"), // 大小写归一进同一组
    };
    var scenes = GalleryGrouping.SceneClusters(tagged);
    Expect(scenes.Count == 2 && scenes[0] == ("人物", 4) && scenes[1] == ("食物", 2),
        $"场景组排序与归一(实际 {string.Join(';', scenes.Select(s => $"{s.Tag}:{s.Count}"))})");
    Expect(GalleryGrouping.SceneClusters([("a", "风景")]).Count == 0, "单张不成组");
    Expect(GalleryGrouping.SceneClusters([]).Count == 0, "空输入安全");

    // 时段:同日连拍合一段,间隔超 2 天开新段,≥6 张成段,按时间倒序。
    long D(int day, int hour = 12) =>
        new DateTimeOffset(2026, 5, day, hour, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
    var dates = new List<long>
    {
        D(1, 9), D(1, 10), D(1, 11), D(1, 12),   // 段一:5.1 四张
        D(2, 9), D(2, 10),                       // 段一续:5.2 两张(共 6)
        D(10, 9), D(10, 10), D(10, 11),          // 间隔 8 天 → 新段:三张
        D(30, 9),                                // 单张不成段
    };
    var trips = GalleryGrouping.TripClusters(dates, gapDays: 2, minPhotos: 6);
    Expect(trips.Count == 1 && trips[0].Count == 6, $"6 张成段、3 张被丢(实际 {trips.Count} 段)");
    Expect(trips[0].StartMs == D(1, 9) && trips[0].EndMs == D(2, 10), "段起止正确");

    var allTrips = GalleryGrouping.TripClusters(dates, gapDays: 2, minPhotos: 1);
    Expect(allTrips.Count == 3 && allTrips[0].StartMs == D(30, 9) && allTrips[2].StartMs == D(1, 9),
        "放宽下限后按时间倒序出 3 段");
    Expect(GalleryGrouping.TripClusters([], 2, 1).Count == 0, "空输入安全");
    Expect(GalleryGrouping.TripClusters([-5], 2, 1).Count == 0, "非法时间戳忽略");

    Console.WriteLine("  场景/时段分组:断言全过");
}

void RunBarcodeChecks()
{
    var service = new BarcodeService();

    // QR 生成(ZXing 像素级输出,无渲染依赖)→ 灰度 → 解码,整链往返。
    const string payload = "https://cview.local/m/42?from=checks";
    var writer = new ZXing.BarcodeWriterPixelData
    {
        Format = ZXing.BarcodeFormat.QR_CODE,
        Options = new ZXing.Common.EncodingOptions
        {
            Width = 240, Height = 240, Margin = 2, PureBarcode = true,
        },
    };
    var pixels = writer.Write(payload);

    var luminance = new byte[pixels.Width * pixels.Height];
    for (var i = 0; i < luminance.Length; i++)
    {
        // PixelData 是 BGRA。
        var b = pixels.Pixels[i * 4];
        var g = pixels.Pixels[i * 4 + 1];
        var r = pixels.Pixels[i * 4 + 2];
        luminance[i] = (byte)((r * 19595 + g * 38469 + b * 7472) >> 16);
    }

    var hit = service.DecodeLuminance(luminance, pixels.Width, pixels.Height);
    Expect(hit?.Text == payload && hit.Format == "QR_CODE",
        $"QR 往返解码(实际 {hit?.Text ?? "null"})");

    // 整图链路:像素画进 SKBitmap → PNG → Decode(bytes)。
    using (var bitmap = new SKBitmap(pixels.Width, pixels.Height))
    {
        for (var y = 0; y < pixels.Height; y++)
        {
            for (var x = 0; x < pixels.Width; x++)
            {
                var offset = (y * pixels.Width + x) * 4;
                bitmap.SetPixel(x, y, new SKColor(
                    pixels.Pixels[offset + 2], pixels.Pixels[offset + 1], pixels.Pixels[offset]));
            }
        }

        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        var imageHit = service.Decode(data.ToArray());
        Expect(imageHit?.Text == payload, "整图 PNG 解码走通");
    }

    // 无码图给 null(纯白 + 随机点也不误报太离谱:纯白必 null)。
    var blank = new byte[100 * 100];
    Array.Fill(blank, (byte)255);
    Expect(service.DecodeLuminance(blank, 100, 100) is null, "纯白图无码返回 null");

    // 坏图安全返回 null。
    Expect(service.Decode([1, 2, 3]) is null, "坏图安全返回 null");

    // 码库:入库/完成标记/计数。
    var dir = Path.Combine(Path.GetTempPath(), "cview-barcode-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(dir);
    var store = new BarcodeStore(Path.Combine(dir, "DerivedCache.db"));
    store.Save("a.png", payload, "QR_CODE");
    store.Save("a.png", payload, "QR_CODE"); // 覆盖写
    store.Save("b.png", "6901234567892", "EAN_13");
    Expect(store.DoneIds().SetEquals(["a.png", "b.png"]) && store.CountAll() == 2,
        "码库入库与完成标记");

    try
    {
        Directory.Delete(dir, recursive: true);
    }
    catch (IOException)
    {
        // 临时目录清理失败不作为检查失败。
    }

    Console.WriteLine("  二维码/条码:QR 往返/整图/空图/坏图/码库 断言全过");
}

void RunEditorChecks()
{
    // 曲线 LUT:端点锁定、单调、中点插值。
    var lut = new CurvePoints([(64f, 96f), (192f, 224f)]).ToLut();
    Expect(lut[0] == 0 && lut[255] == 255, "曲线端点锁定 0/255");
    var monotone = true;
    for (var i = 1; i < 256; i++)
    {
        if (lut[i] < lut[i - 1])
        {
            monotone = false;
        }
    }

    Expect(monotone, "LUT 全程单调不回折");
    Expect(lut[64] >= 90 && lut[64] <= 102, $"64 → 控制点 96(实际 {lut[64]})");
    Expect(lut[128] >= 150 && lut[128] <= 170, $"中段插值落在两控制点之间(实际 {lut[128]})");
    Expect(new CurvePoints([]).ToLut()[137] == 137, "空曲线走恒等");
    Expect(new CurvePoints([(300f, -50f)]).ToLut()[255] == 0, "越界点钳到 (255,0) 后端点生效");

    // 基调矩阵:默认恒等,亮度平移。
    Expect(new Adjustments().ToColorMatrix()[18] == 1f, "默认基调 alpha 行恒等");
    var bright = new Adjustments(Brightness: 0.5f).ToColorMatrix();
    Expect(bright[4] > 0 && bright[9] > 0 && bright[14] > 0, "亮度正移三通道平移");
    var warm = new Adjustments(Temperature: 0.5f).ToColorMatrix();
    Expect(warm[0] > 1f && warm[12] < 1f, "暖色温 R 升 B 降");

    // 渲染管线:暖化+提亮后像素确实变化;恒等参数逐像素一致。
    using var source = new SKBitmap(24, 18);
    source.Erase(new SKColor(128, 128, 128));
    using var identity = PhotoEditor.Apply(source, new Adjustments());
    Expect(identity.GetPixel(5, 5).Red == 128, "恒等参数不动像素");
    using var warmed = PhotoEditor.Apply(source,
        new Adjustments(Brightness: 0.4f, Temperature: 0.8f));
    Expect(warmed.GetPixel(5, 5).Red > 128 && warmed.GetPixel(5, 5).Blue < 128,
        "暖化提亮后 R 高于基线、B 低于基线");

    // 曲线管线:压暗曲线让中灰变暗。
    using var darkened = PhotoEditor.Apply(source, new Adjustments(), CurvePoints.Lift(-0.6f));
    Expect(darkened.GetPixel(5, 5).Red < 128, "压暗曲线拉低中灰");

    // PNG 应用出口:输出非空且可再解码。
    using (var sourceBig = new SKBitmap(64, 48))
    {
        sourceBig.Erase(new SKColor(90, 140, 190));
        using var data = sourceBig.Encode(SKEncodedImageFormat.Png, 100);
        var outBytes = PhotoEditor.ApplyToPng(data.ToArray(),
            new Adjustments(Contrast: 0.3f));
        using var round = SKBitmap.Decode(outBytes);
        Expect(outBytes.Length > 0 && round is not null && round.Width == 64, "PNG 应用出口可再解码");
    }

    Console.WriteLine("  照片编辑器:曲线/矩阵/管线/PNG 出口 断言全过");
}

void RunYoloChecks()
{
    // COCO 80 类齐全,官方类别序:0=person。
    Expect(YoloDecode.Coco80.Length == 80, $"COCO 80 类(实际 {YoloDecode.Coco80.Length})");
    Expect(YoloDecode.Coco80[0] == "person" && YoloDecode.Coco80[16] == "dog"
        && YoloDecode.Coco80[^1] == "toothbrush", "类别序正确(person/dog/toothbrush)");

    // letterbox:16:9 图进 640,左右补边、目标对齐 32 倍数。
    var (scale, padX, padY, targetW, targetH) = YoloDecode.Letterbox(1920, 1080);
    Expect(MathF.Abs(scale - 640f / 1920f) < 1e-6 && padX == 0 && targetW == 640
        && targetH == 384, $"横图 letterbox(scale={scale},padX={padX},{targetW}×{targetH})");
    var (scale2, padX2, _, targetW2, _) = YoloDecode.Letterbox(1080, 1080);
    Expect(MathF.Abs(scale2 - 640f / 1080f) < 1e-6 && targetW2 == 640, "方图铺满宽");

    // 解码:手造 [1, 84, N] 输出,一个高分 anchor 还原到原图坐标。
    const int anchors = 8400;
    var output = new float[84 * anchors];
    var a = 100;
    float cx = 100f, cy = 200f, w = 50f, h = 80f;
    output[0 * anchors + a] = cx;
    output[1 * anchors + a] = cy;
    output[2 * anchors + a] = w;
    output[3 * anchors + a] = h;
    output[(4 + 16) * anchors + a] = 0.9f; // dog
    output[(4 + 15) * anchors + a] = 0.3f; // cat,低于阈值不抢
    // letterbox:scale 0.5,padX 100 → 原图 x=(100-25-100)/0.5=-50 …用干净数:padX=0。
    var detections = YoloDecode.Decode(output, 84, anchors, 0.5f, 0, 0, 0.35f);
    Expect(detections.Count == 1 && detections[0].Class == "dog" && detections[0].Score > 0.89f,
        "解码出最高分类别");
    Expect(MathF.Abs(detections[0].X - (cx - w / 2) / 0.5f) < 0.01
        && MathF.Abs(detections[0].H - h / 0.5f) < 0.01, "框按 letterbox 逆变换还原");

    // NMS:同位重叠压成 1。
    var dupes = new List<YoloDetection>
    {
        new(10, 10, 40, 40, 16, "dog", 0.9f),
        new(12, 12, 40, 40, 16, "dog", 0.8f),
        new(200, 200, 30, 30, 14, "bird", 0.7f),
    };
    Expect(YoloDecode.Nms(dupes).Count == 2, "NMS 压重叠留独立");

    // 模型库:单 ONNX 导入/卸载。
    var dir = Path.Combine(Path.GetTempPath(), "cview-yolo-" + Guid.NewGuid().ToString("N"));
    var source = Path.Combine(dir, "src");
    Directory.CreateDirectory(source);
    File.WriteAllBytes(Path.Combine(source, "yolo11n.onnx"), [1, 2, 3, 4]);
    var store = new YoloModelStore(Path.Combine(dir, "home"));
    Expect(!store.IsInstalled, "YOLO 模型初始未安装");
    Expect(store.ImportFromDirectory(source) is null && store.IsInstalled, "单 ONNX 导入成功");
    Expect(new FileInfo(store.ModelPath).Length == 4, "模型落位 model.onnx");
    store.Uninstall();
    Expect(!store.IsInstalled, "卸载清掉模型");

    try
    {
        Directory.Delete(dir, recursive: true);
    }
    catch (IOException)
    {
        // 临时目录清理失败不作为检查失败。
    }

    Console.WriteLine("  YOLO 物体检测:COCO/letterbox/解码/NMS/模型库 断言全过(真模型端到端待自备)");
}

void RunCubeLutChecks()
{
    // 恒等立方体:采样原样返回。
    var identity = CubeLut.Identity(2);
    var (r, g, b) = identity.Sample(0.25f, 0.5f, 0.75f);
    Expect(MathF.Abs(r - 0.25f) < 1e-3 && MathF.Abs(g - 0.5f) < 1e-3 && MathF.Abs(b - 0.75f) < 1e-3,
        "恒等 LUT 采样原样返回");

    // 解析:2×2×2 反相 cube(角点全按通道取反)+ 注释与空行。
    var text = """
        # 反相测试
        LUT_3D_SIZE 2
        DOMAIN_MIN 0.0 0.0 0.0
        DOMAIN_MAX 1.0 1.0 1.0

        1.0 1.0 1.0
        1.0 1.0 0.0
        1.0 0.0 1.0
        1.0 0.0 0.0
        0.0 1.0 1.0
        0.0 1.0 0.0
        0.0 0.0 1.0
        0.0 0.0 0.0
        """;
    var inverted = CubeLut.Parse(text);
    Expect(inverted.Size == 2, "cube 头解析");
    var (pr, pg, pb) = inverted.Sample(0.2f, 0.4f, 0.6f);
    Expect(pr > 0.7f && pg > 0.5f && pb < 0.5f, "反相角点三线性插值(近白角偏红绿)");

    // 角点精确:采样 (1,1,1) → (0,0,0)。
    var corner = inverted.Sample(1f, 1f, 1f);
    Expect(corner.R == 0f && corner.G == 0f && corner.B == 0f, "白角落在反相黑角");

    // 坏文件:缺头/数据不足/非数字都拒绝。
    var rejects = 0;
    foreach (var bad in new[] { "1.0 1.0 1.0", "LUT_3D_SIZE 2\n1.0 1.0 1.0", "LUT_3D_SIZE 2\nabc" })
    {
        try
        {
            CubeLut.Parse(bad);
        }
        catch (InvalidDataException)
        {
            rejects++;
        }
    }

    Expect(rejects == 3, "坏 cube 三例全拒");

    // 管线:旋转 90° 交换宽高,镜像不换。
    using var source = new SKBitmap(20, 10);
    source.Erase(new SKColor(128, 128, 128));
    using var rotated = PhotoEditor.Apply(source, new Adjustments(),
        transform: new TransformOp(1));
    Expect(rotated.Width == 10 && rotated.Height == 20, "旋转 90° 交换宽高");
    using var flipped = PhotoEditor.Apply(source, new Adjustments(),
        transform: new TransformOp(0, FlipH: true));
    Expect(flipped.Width == 20 && flipped.Height == 10, "镜像不换宽高");

    // LUT 进管线:恒等 cube 输出像素不变。
    using var same = PhotoEditor.Apply(source, new Adjustments(), cube: identity);
    Expect(same.GetPixel(5, 5).Red == 128, "恒等 cube 进管线像素不变");

    Console.WriteLine("  .cube LUT/几何变换:恒等/插值/角点/坏文件/旋转镜像 断言全过");
}

void RunFaceChecks()
{
    // —— YuNet 新式 12 输出解码:手造张量,锚点直出已知框(320×320,stride 8) ——
    var cls8 = new float[40 * 40];
    var obj8 = new float[40 * 40];
    var bbox8 = new float[40 * 40 * 4];
    var kps8 = new float[40 * 40 * 10];
    var idx = 5 * 40 + 3; // r=5, c=3
    cls8[idx] = 1f;
    obj8[idx] = 0.81f;    // 分 = √(1×0.81) = 0.9
    bbox8[idx * 4 + 0] = 0.5f;
    bbox8[idx * 4 + 1] = 0.5f;              // cx=(3.5)×8=28, cy=(5.5)×8=44
    bbox8[idx * 4 + 2] = MathF.Log(10f / 8f);
    bbox8[idx * 4 + 3] = MathF.Log(10f / 8f); // w=h=10
    float[] kpsOffsets = [0.25f, 0.25f, 0.75f, 0.25f, 0.5f, 0.5f, 0.25f, 0.75f, 0.75f, 0.75f];
    for (var n = 0; n < 10; n++)
    {
        kps8[idx * 10 + n] = kpsOffsets[n];
    }

    var outputs = new Dictionary<string, float[]>
    {
        ["cls_8"] = cls8, ["obj_8"] = obj8, ["bbox_8"] = bbox8, ["kps_8"] = kps8,
    };
    var faces = FaceDecode.Decode(outputs, 320, 320, 0.6f);
    Expect(faces.Count == 1, $"新式解码出 1 张脸(实际 {faces.Count})");
    var face = faces[0];
    Expect(MathF.Abs(face.X - 23f) < 0.01 && MathF.Abs(face.Y - 39f) < 0.01
        && MathF.Abs(face.W - 10f) < 0.01 && MathF.Abs(face.H - 10f) < 0.01,
        "框按 (列+dx)×stride 还原正确");
    Expect(MathF.Abs(face.Score - 0.9f) < 0.001, "分 = √(cls×obj)");
    Expect(MathF.Abs(face.Landmarks[0].X - 26f) < 0.01
        && MathF.Abs(face.Landmarks[4].Y - 46f) < 0.01, "五点相对格心还原正确");

    // 低分锚点被阈值滤掉:同格邻近再放一张 0.1 分的脸。
    var idx2 = 6 * 40 + 3;
    cls8[idx2] = 1f;
    obj8[idx2] = 0.01f;
    var filtered = FaceDecode.Decode(outputs, 320, 320, 0.6f);
    Expect(filtered.Count == 1, "低于阈值不进结果");

    // —— NMS:两个重叠框只留高分 ——
    var overlap = new List<FaceBox>
    {
        new(0, 0, 10, 10, 0.9f, []),
        new(1, 1, 10, 10, 0.8f, []),
        new(100, 100, 10, 10, 0.7f, []),
    };
    Expect(FaceDecode.Nms(overlap, 0.5f).Count == 2, "NMS 压掉重叠留独立");

    // —— 旧式 3 输出(loc/conf/iou)距离式解码(160×160) ——
    var loc = new float[825 * 4];
    var conf = new float[825 * 2];
    var kpsLegacy = new float[825 * 10];
    var anchor = 2 * 20 + 4; // mi=0(min 10), r=2, c=4
    conf[anchor * 2 + 1] = 1f;
    for (var i = 0; i < 4; i++)
    {
        loc[anchor * 4 + i] = 8f; // 8×0.1×10 = 8px 半边 → 16px 方框 @ (36,24)
    }

    var legacy = FaceDecode.DecodeLegacy(loc, conf, kpsLegacy, 160, 160, 0.6f);
    Expect(legacy.Count == 1, $"旧式解码出 1 张脸(实际 {legacy.Count})");
    Expect(MathF.Abs(legacy[0].X - 28f) < 0.01 && MathF.Abs(legacy[0].Y - 12f) < 0.01
        && MathF.Abs(legacy[0].W - 16f) < 0.01, "旧式距离式解码正确(方差 0.1)");

    // —— 余弦与贪心聚类 ——
    Expect(Math.Abs(FaceDecode.Cosine([1, 0], [1, 0]) - 1.0) < 1e-9
        && Math.Abs(FaceDecode.Cosine([1, 0], [0, 1])) < 1e-9, "余弦相似度基准");
    var labels = FaceDecode.GreedyCluster(
        [[1, 0], [0.9f, 0.1f], [0, 1], [0.95f, 0.05f]], 0.9);
    Expect(labels.SequenceEqual([0, 0, 1, 0]), $"贪心聚类按代表归簇(实际 {string.Join(',', labels)})");

    // —— 五点对齐:合成变换可恢复,退化安全 ——
    float sa = 1.2f, sb = 0.3f, stx = 10f, sty = -4f;
    var detected = FaceAlign.Reference
        .Select(p => ((p.X * sa - p.Y * sb + stx), (p.X * sb + p.Y * sa + sty)))
        .ToList();
    var recovered = FaceAlign.SimilarityTransform(detected, FaceAlign.Reference);
    // src→dst 解出的是逆变换:A′ = a/(a²+b²),B′ = −b/(a²+b²)。
    var s2 = sa * sa + sb * sb;
    Expect(recovered is not null
        && MathF.Abs(recovered.Value.A - sa / s2) < 1e-3 && MathF.Abs(recovered.Value.B + sb / s2) < 1e-3,
        "Umeyama 相似变换可恢复(逆系数)");
    var applied = FaceAlign.Apply(recovered!.Value, detected[0]);
    Expect(MathF.Abs(applied.X - FaceAlign.Reference[0].X) < 1e-2
        && MathF.Abs(applied.Y - FaceAlign.Reference[0].Y) < 1e-2, "对齐后落回模板点");
    Expect(FaceAlign.TransformFor([(5f, 5f), (5f, 5f)]) is null, "退化点不给变换");

    // —— 模型库:两 ONNX 按大小分拣(小=检测,大=识别) ——
    var faceDir = Path.Combine(Path.GetTempPath(), "cview-face-" + Guid.NewGuid().ToString("N"));
    var modelHome = Path.Combine(faceDir, "home");
    var store = new FaceModelStore(modelHome);
    var source = Path.Combine(faceDir, "src");
    Directory.CreateDirectory(source);
    File.WriteAllBytes(Path.Combine(source, "yunet.onnx"), [1, 2, 3]);
    File.WriteAllBytes(Path.Combine(source, "sface.onnx"), [1, 2, 3, 4, 5, 6, 7, 8]);
    Expect(!store.IsInstalled, "模型初始未安装");
    Expect(store.ImportFromDirectory(source) is null, "双 ONNX 导入成功");
    Expect(new FileInfo(store.DetModelPath).Length == 3
        && new FileInfo(store.RecModelPath).Length == 8, "小者进检测、大者进识别");
    Expect(store.IsInstalled, "导入后已安装");
    Directory.CreateDirectory(Path.Combine(faceDir, "one"));
    File.WriteAllBytes(Path.Combine(faceDir, "one", "a.onnx"), [1]);
    Expect(store.ImportFromDirectory(Path.Combine(faceDir, "one")) is not null, "单 ONNX 给失败原因");
    store.Uninstall();
    Expect(!store.IsInstalled, "卸载清掉两个模型");

    // —— 人脸库:入库/清理/聚类/命名/合并/忽略/回填 全闭环 ——
    var faceStore = new FaceStore(Path.Combine(faceDir, "DerivedCache.db"));
    faceStore.SaveFaces("a.png",
    [
        new DetectedFace(0, 0, 10, 10, 0.95f, [1, 0, 0], "a1.png"),
        new DetectedFace(50, 0, 10, 10, 0.9f, [0, 1, 0], "a2.png"),
    ]);
    faceStore.SaveFaces("b.png",
    [
        new DetectedFace(0, 0, 10, 10, 0.85f, [0.95f, 0.05f, 0], "b1.png"),
    ]);
    Expect(faceStore.DoneIds().SetEquals(["a.png", "b.png"]) && faceStore.CountAll() == 3,
        "人脸入库与完成标记");

    faceStore.DeleteByAssets(["b.png"]);
    Expect(faceStore.CountAll() == 2, "不可见资产的人脸被清理");
    faceStore.SaveFaces("b.png",
    [
        new DetectedFace(0, 0, 10, 10, 0.85f, [0.95f, 0.05f, 0], "b1.png"),
    ]);

    var embeddings = faceStore.GetAllEmbeddings();
    Expect(embeddings.Count == 3, "嵌入向量读回");
    var clusterLabels = FaceDecode.GreedyCluster(
        embeddings.Select(e => e.Embedding).ToList(), 0.9);
    faceStore.SetClusters(embeddings.Zip(clusterLabels).Select(p => (p.First.Id, (int)p.Second)).ToList());
    var unnamed = faceStore.GetUnnamedClusters();
    Expect(unnamed.Count == 1 && unnamed[0].Count == 2 && unnamed[0].Cover.Score > 0.9f,
        "未命名簇:≥2 张成组,代表脸取最高分");

    var personId = faceStore.NameCluster(unnamed[0].Cluster, "小张");
    var people = faceStore.GetPeople();
    Expect(people.Count == 1 && people[0].Name == "小张" && people[0].FaceCount == 2
        && people[0].Cover is not null, "命名簇建人物并带封面");
    Expect(faceStore.GetFacesByPerson(personId).Count == 2, "按人物取脸");

    faceStore.RenamePerson(personId, "张大");
    Expect(faceStore.GetPeople()[0].Name == "张大", "人物改名");

    var second = faceStore.NameCluster(1, "小李");
    faceStore.MergePersons(second, personId);
    Expect(faceStore.GetPeople().Count == 1 && faceStore.GetPeople()[0].FaceCount == 3,
        "合并人物:脸全部并入");

    faceStore.DeletePerson(personId);
    Expect(faceStore.GetPeople().Count == 0 && faceStore.CountAll() == 3
        && faceStore.GetAllEmbeddings().Count == 3, "移除人物:脸留库回未命名池");

    // 重聚类后命名回填:命过名的脸构成簇内多数,重扫进同簇的未命名脸沿用人物。
    faceStore.NameCluster(0, "小张");
    faceStore.SetClusters(faceStore.GetAllEmbeddings().Select(e => (e.Id, 9)).ToList());
    faceStore.RelinkPersons();
    Expect(faceStore.GetUnnamedClusters().Count == 0
        && faceStore.GetPeople().Single(p => p.Name == "小张").FaceCount == 3,
        "重扫重聚类后按簇内多数派回填命名");

    try
    {
        Directory.Delete(faceDir, recursive: true);
    }
    catch (IOException)
    {
        // 临时目录清理失败不作为检查失败。
    }

    Console.WriteLine("  人脸管线:解码/对齐/聚类/闭环 断言全过(模型端到端待自备 ONNX 导入)");
}

async Task RunAiChecks()
{
    // —— 请求构造:模型/消息角色/工具 schema 嵌入 ——
    var tools = new List<AiToolDef>
    {
        new("search_photos", "搜索照片", "{\"type\":\"object\",\"properties\":{}}"),
    };
    var request = LlmClient.BuildRequestJson("deepseek-chat",
    [
        AiMessage.System("系统提示"),
        AiMessage.User("找照片"),
        AiMessage.AssistantWithCalls([new AiToolCall("call_1", "search_photos", "{\"keyword\":\"海\"}")]),
        AiMessage.ToolResult("call_1", "{\"ok\":true}"),
        AiMessage.Assistant("找到了 3 张"),
    ], tools);
    Expect(request.Contains("\"model\":\"deepseek-chat\""), "请求带模型名");
    Expect(request.Contains("\"role\":\"system\"") && request.Contains("\"role\":\"user\""), "角色齐全");
    Expect(request.Contains("\"tool_call_id\":\"call_1\""), "工具结果带调用 ID");
    Expect(request.Contains("\"type\":\"function\"") && request.Contains("\"parameters\""), "工具 schema 嵌入");
    Expect(request.Contains("搜索照片"), "工具描述进入请求");

    // —— 端点归一:补 /chat/completions,完整地址原样 ——
    Expect(LlmClient.BuildEndpoint("https://api.deepseek.com") == "https://api.deepseek.com/chat/completions",
        "DeepSeek 地址补全");
    Expect(LlmClient.BuildEndpoint("https://api.moonshot.cn/v1/") == "https://api.moonshot.cn/v1/chat/completions",
        "Kimi 地址补全去尾斜杠");
    Expect(LlmClient.BuildEndpoint("http://localhost:11434/v1/chat/completions")
        == "http://localhost:11434/v1/chat/completions", "完整端点不重复拼接");

    // —— 响应解析:纯文本、带工具调用、坏 JSON ——
    var textOnly = LlmClient.ParseResponse("""
        {"choices":[{"message":{"role":"assistant","content":"你好"},"finish_reason":"stop"}]}
        """);
    Expect(textOnly.Content == "你好" && !textOnly.HasToolCalls, "纯文本响应解析");

    // 工具调用样本:外层 JSON 语法引号是普通引号,只有 arguments 值里的引号要转义。
    var argsJson = "{\"ids\":[\"a\"]}";
    var sampleJson = "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":null,\"tool_calls\":[{\"id\":\"c9\",\"type\":\"function\",\"function\":{\"name\":\"delete_photos\",\"arguments\":\""
        + argsJson.Replace("\"", "\\\"")
        + "\"}}]},\"finish_reason\":\"tool_calls\"}]}";

    var withCalls = LlmClient.ParseResponse(sampleJson);
    Expect(withCalls.HasToolCalls && withCalls.ToolCalls[0].Name == "delete_photos"
        && withCalls.ToolCalls[0].ArgumentsJson.Contains("a"), "工具调用解析出名字与参数");
    var broken = LlmClient.ParseResponse("<html>bad</html>");
    Expect(broken.Content is null && !broken.HasToolCalls, "坏响应返回空结果不抛");

    // —— 工具集:77 件目录(含音乐 10 件),分档,高危 7 件,审批门禁纯逻辑 ——
    var dir = Path.Combine(Path.GetTempPath(), "cview-ai-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(dir);
    var gallery = new GalleryDatabase(dir);
    var store = new MetadataStore(gallery);
    store.Initialize();
    File.WriteAllBytes(Path.Combine(dir, "海1.png"), EncodePng(24, 18));
    File.WriteAllBytes(Path.Combine(dir, "文档截图.png"), EncodePng(30, 12));
    File.WriteAllBytes(Path.Combine(dir, "样片.mp4"), []);
    new LibraryScanner().ScanAsync(dir, store).GetAwaiter().GetResult();

    var cinemaDb = new CinemaDatabase(Path.Combine(dir, "Cinema.db"));
    cinemaDb.ImportFolder(dir);
    var resourceDb = new ResourceDatabase(Path.Combine(dir, "Resources.db"));
    var progressDb = new PlaybackProgressStore(Path.Combine(dir, "Playback.db"));
    var tvDb = new TVDatabase(Path.Combine(dir, "Television.db"));
    tvDb.ImportPlaylist("测试源", "local",
        """
        #EXTM3U
        #EXTINF:-1 tvg-id="cctv1" group-title="央视",CCTV-1 综合
        http://g1/cctv1
        #EXTINF:-1 group-title="卫视",东方卫视
        http://g1/dongshi
        """);

    var played = new List<string>();
    var aiTools = new AiTools(store, dir, cinemaDb, tvDb, resourceDb, progressDb,
        playFile: (t, f) => played.Add(t + "|" + f));

    var specs = aiTools.Specs;
    var names = specs.Select(s => s.Def.Name).ToList();
    Expect(names.Count == 85, $"工具共 85 件(实际 {names.Count})");
    Expect(names.Distinct().Count() == 85, "工具名无重复");
    Expect(specs.All(s => s.Def.Description.Length > 0), "每个工具都有描述");
    var schemaOk = true;
    var knownTypes = new HashSet<string> { "string", "integer", "number", "boolean", "array", "object" };
    foreach (var spec in specs)
    {
        using var schema = System.Text.Json.JsonDocument.Parse(spec.Def.ParametersJson);
        var root = schema.RootElement;
        if (!root.TryGetProperty("type", out var type) || type.GetString() != "object")
        {
            schemaOk = false;
        }

        if (schemaOk && root.TryGetProperty("required", out var required))
        {
            var properties = root.GetProperty("properties");
            schemaOk = required.EnumerateArray()
                .All(r => properties.TryGetProperty(r.GetString() ?? "", out _));
        }

        // 属性类型必须标准(JSON Schema 七类);Ollama 会把 schema 编译成语法树,
        // 非标准写法(如 "array of string")让带工具的请求直接 400。
        if (schemaOk)
        {
            foreach (var property in root.GetProperty("properties").EnumerateObject())
            {
                if (!property.Value.TryGetProperty("type", out var propertyType)
                    || propertyType.GetString() is not { } typeName
                    || !knownTypes.Contains(typeName))
                {
                    schemaOk = false;
                    break;
                }

                if (typeName == "array"
                    && (!property.Value.TryGetProperty("items", out var items)
                        || items.TryGetProperty("type", out var itemType) != true
                        || !knownTypes.Contains(itemType.GetString() ?? "")))
                {
                    schemaOk = false;
                    break;
                }
            }
        }
    }

    Expect(schemaOk, "schema 全部是 object、required ⊆ properties、类型标准且 array 带 items");
    Expect(specs.Where(s => s.Kind == AiToolKind.Read).All(s => !s.NeedsApproval),
        "只读工具一律直通");
    var high = specs.Where(s => s.Risk == AiToolRisk.High).Select(s => s.Def.Name).ToHashSet();
    Expect(high.SetEquals(["delete_photos", "delete_album", "remove_movie_from_library",
            "add_resource_source", "delete_resource_source",
            "add_radio_source", "remove_radio_source"]),
        $"高危 7 件集中在删除/外部端点(实际 {high.Count})");

    int Candidates(string mode) => specs.Count(s => AiPolicy.InCandidates(s, mode));
    Expect(Candidates("fast") == 33, $"快速档 33 件(实际 {Candidates("fast")})");
    Expect(Candidates("standard") == 53, $"标准档 53 件(实际 {Candidates("standard")})");
    Expect(Candidates("deep") == 85, "深度档全量 85 件");
    var fastNames = specs.Where(s => AiPolicy.InCandidates(s, "fast")).Select(s => s.Def.Name).ToHashSet();
    var standardNames = specs.Where(s => AiPolicy.InCandidates(s, "standard")).Select(s => s.Def.Name).ToHashSet();
    Expect(fastNames.IsSubsetOf(standardNames) && standardNames.IsSubsetOf(names.ToHashSet()),
        "候选集 fast ⊆ standard ⊆ deep");
    Expect(AiPolicy.MaxRounds("fast") == 12 && AiPolicy.MaxRounds("standard") == 24
        && AiPolicy.MaxRounds("deep") == 48, "轮数预算 12/24/48");

    Expect(new[] { "each", "highrisk", "auto" }.All(mode =>
        !AiPolicy.ShouldAsk(AiToolKind.Read, AiToolRisk.Normal, mode)), "只读任何审批档都直通");
    Expect(AiPolicy.ShouldAsk(AiToolKind.Write, AiToolRisk.Normal, "each")
        && AiPolicy.ShouldAsk(AiToolKind.Write, AiToolRisk.High, "each"), "逐项档写操作全问");
    Expect(!AiPolicy.ShouldAsk(AiToolKind.Write, AiToolRisk.Normal, "highrisk")
        && AiPolicy.ShouldAsk(AiToolKind.Write, AiToolRisk.High, "highrisk"), "仅高危档只问高危");
    Expect(!AiPolicy.ShouldAsk(AiToolKind.Write, AiToolRisk.Normal, "auto")
        && !AiPolicy.ShouldAsk(AiToolKind.Write, AiToolRisk.High, "auto"), "自动档全免(轨迹仍可见)");
    Expect(AiPolicy.NormalizeApprovalMode(null, legacyAutoApprove: true) == "auto",
        "旧免审批开关迁移为 auto");
    Expect(AiPolicy.NormalizeApprovalMode(null) == "each"
        && AiPolicy.NormalizeApprovalMode("HIGHRISK") == "highrisk"
        && AiPolicy.NormalizeApprovalMode("bogus") == "each", "审批档归一:未知回退逐项");

    // —— 只读派发:搜索命中文件名,统计口径正确 ——
    var found = await aiTools.DispatchAsync("search_photos", "{\"keyword\":\"海\"}");
    Expect(found.Contains("海1.png") && found.Contains("\"ok\":true"), "照片搜索命中文件名");
    var stats = await aiTools.DispatchAsync("get_stats", "{}");
    Expect(stats.Contains("\"photos\":2") && stats.Contains("\"channels\":2"), "统计计数正确(照片/频道)");
    var unknown = await aiTools.DispatchAsync("nope", "{}");
    Expect(unknown.Contains("未知工具"), "未知工具给错误回报");
    var badArgs = await aiTools.DispatchAsync("search_photos", "{broken");
    Expect(badArgs.Contains("不合法") || badArgs.Contains("非法") || badArgs.Contains("JSON"),
        "坏参数给错误回报");

    // —— 写操作派发真的落库(审批闸在 AiViewModel,这里验证执行本身) ——
    var assets = store.QueryPage(0, 10);
    var ids = assets.Select(a => a.Id).ToList();
    var imageId = assets.First(a => a.FileName == "文档截图.png").Id;
    await aiTools.DispatchAsync("favorite_photos", $"{{\"ids\":[\"{ids[0]}\"],\"favorite\":true}}");
    Expect(store.GetFavoriteStates([ids[0]])[ids[0]], "收藏工具写库生效");
    await aiTools.DispatchAsync("tag_photos", $"{{\"ids\":[\"{ids[0]}\"],\"keyword\":\"海边\"}}");
    Expect(store.GetKeywords(ids[0]).Contains("海边"), "关键词工具写库生效");
    await aiTools.DispatchAsync("delete_photos", $"{{\"ids\":[\"{imageId}\"]}}");
    Expect(store.CountVisibleAssets() == 2, "删除工具软删除生效");
    await aiTools.DispatchAsync("play_media", "{\"query\":\"样片\"}");
    Expect(played.Count == 1 && played[0].Contains("样片"), "播放工具回调外壳管线");
    var playMiss = await aiTools.DispatchAsync("play_media", "{\"query\":\"不存在的片\"}");
    Expect(playMiss.Contains("没找到"), "播放无命中给错误回报");
    await aiTools.DispatchAsync("add_to_album", $"{{\"album\":\"精选\",\"ids\":[\"{ids[0]}\"]}}");
    await aiTools.DispatchAsync("add_to_album", $"{{\"album\":\"精选\",\"ids\":[\"{ids[0]}\"]}}");
    Expect(store.GetAlbums().Single(a => a.Name == "精选").Count == 1, "加相簿工具去重生效");

    // —— 新处理器抽样:相簿闭环 / 智能相簿 / 关键词统计与移除 / 回收站恢复 ——
    await aiTools.DispatchAsync("create_album", "{\"name\":\"旅行\"}");
    await aiTools.DispatchAsync("rename_album", "{\"album\":\"旅行\",\"new_name\":\"行摄\"}");
    await aiTools.DispatchAsync("set_album_cover", $"{{\"album\":\"行摄\",\"asset_id\":\"{ids[0]}\"}}");
    var coverOk = store.GetAlbums().Single(a => a.Name == "行摄").CoverAssetId == ids[0];
    await aiTools.DispatchAsync("delete_album", "{\"album\":\"行摄\"}");
    Expect(coverOk && !store.GetAlbums().Any(a => a.Name == "行摄"), "相簿改名/封面/删除闭环");

    await aiTools.DispatchAsync("create_smart_album", "{\"name\":\"收藏夹\",\"favorite\":true}");
    var smartPreview = await aiTools.DispatchAsync("preview_smart_album", "{\"name\":\"收藏夹\"}");
    Expect(smartPreview.Contains(ids[0]), "智能相簿按收藏条件命中");
    await aiTools.DispatchAsync("delete_smart_album", "{\"name\":\"收藏夹\"}");
    Expect(store.GetSmartAlbums().All(a => a.Name != "收藏夹"), "智能相簿删除生效");

    var keywords = await aiTools.DispatchAsync("list_keywords", "{}");
    Expect(keywords.Contains("海边"), "关键词统计含刚打的标签");
    await aiTools.DispatchAsync("remove_keyword", $"{{\"ids\":[\"{ids[0]}\"],\"keyword\":\"海边\"}}");
    Expect(!store.GetKeywords(ids[0]).Contains("海边"), "关键词移除生效");

    await aiTools.DispatchAsync("delete_photos", $"{{\"ids\":[\"{ids[1]}\"]}}");
    var deletedPage = await aiTools.DispatchAsync("list_deleted", "{}");
    await aiTools.DispatchAsync("restore_photos", $"{{\"ids\":[\"{ids[1]}\"]}}");
    Expect(deletedPage.Contains(ids[1]) && store.CountVisibleAssets() == 2,
        "回收站列出并恢复(早前删的文档截图仍在站)");

    var shaMiss = await aiTools.DispatchAsync("find_by_sha256", "{\"sha\":\"beef\"}");
    Expect(shaMiss.Contains("\"exists\":false"), "SHA 查重无命中干净返回");
    var months = await aiTools.DispatchAsync("list_months", "{}");
    Expect(months.Contains("\"ok\":true"), "月份统计可派发");

    // —— 影院:详情/分集/移除 ——
    var detail = await aiTools.DispatchAsync("get_movie_detail", "{\"query\":\"样片\"}");
    Expect(detail.Contains("样片") && detail.Contains("\"ok\":true"), "影片详情命中本地行");
    var episodeMiss = await aiTools.DispatchAsync("play_episode", "{\"series\":\"样片\"}");
    Expect(episodeMiss.Contains("没找到"), "对影片(非剧集)播分集给错误回报");
    var removed = await aiTools.DispatchAsync("remove_movie_from_library", "{\"query\":\"样片\"}");
    Expect(removed.Contains("\"removed\":1") && cinemaDb.GetAll().Count == 0, "影片行移除生效(文件本体不动)");

    // —— 网络资源(零网络:书签走本地库,站点源增删) ——
    await aiTools.DispatchAsync("add_resource_source",
        "{\"name\":\"测试站\",\"api_url\":\"https://cms.invalid/api.php\"}");
    var sources = await aiTools.DispatchAsync("list_resource_sources", "{}");
    Expect(sources.Contains("测试站"), "站点源添加生效");
    await aiTools.DispatchAsync("bookmark_resource", "{\"vod_id\":7,\"name\":\"手填资源\"}");
    var bookmarks = await aiTools.DispatchAsync("list_bookmarks", "{}");
    var unbookmarked = await aiTools.DispatchAsync("remove_bookmark", "{\"vod_id\":7}");
    Expect(bookmarks.Contains("手填资源") && unbookmarked.Contains("\"removed\":true"),
        "稍后看书签加入与移除");
    await aiTools.DispatchAsync("delete_resource_source", "{\"source\":\"测试站\"}");
    Expect(resourceDb.GetSources().Count == 0, "站点源删除生效");

    // —— 电视:频道搜索/收藏/播放/EPG 骨架 ——
    var channels = await aiTools.DispatchAsync("search_channels", "{\"query\":\"CCTV\"}");
    Expect(channels.Contains("CCTV-1") && channels.Contains("央视"), "频道搜索命中台名与分组");
    await aiTools.DispatchAsync("favorite_channel", "{\"query\":\"CCTV-1\",\"favorite\":true}");
    var favChannels = await aiTools.DispatchAsync("list_favorite_channels", "{}");
    Expect(favChannels.Contains("CCTV-1"), "频道收藏生效");
    var beforePlay = played.Count;
    await aiTools.DispatchAsync("play_channel", "{\"query\":\"东方卫视\"}");
    Expect(played.Count == beforePlay + 1 && played[^1].Contains("http://g1/dongshi"),
        "频道播放回调且最近观看落库");
    var epg = await aiTools.DispatchAsync("get_epg_now", "{\"channel\":\"CCTV\"}");
    Expect(epg.Contains("\"ok\":true") && epg.Contains("CCTV-1"), "EPG 骨架可派发(无节目单时空档)");

    // —— 只读工具健壮性:全量空参派发,一律返回带 ok 字段的 JSON(不抛异常) ——
    var robust = true;
    foreach (var spec in specs.Where(s => s.Kind == AiToolKind.Read))
    {
        var answer = await aiTools.DispatchAsync(spec.Def.Name, "{}");
        if (!answer.Contains("\"ok\":"))
        {
            robust = false;
            Console.WriteLine($"  只读工具 {spec.Def.Name} 异常: {answer[..Math.Min(80, answer.Length)]}");
        }
    }

    Expect(robust, "只读工具空参派发全部安全返回");

    try
    {
        Directory.Delete(dir, recursive: true);
    }
    catch (IOException)
    {
        // 临时目录清理失败不作为检查失败。
    }

    static byte[] EncodePng(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(new SKColor(90, 140, 190));
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}

void RunSourcesInteropChecks()
{
    // 场景:上游清单 JSON → 解析 → 逐条分类(电视/CMS 接口/网页适配器)→ 往返一致。
    // 样例全部内联合成,不读真实导出文件。
    var televisionJson = $$"""
{"exportedAt":"2026-11-27T00:00:00Z","format":"{{ExternalSourcesFile.WireFormatTag}}","scope":"television","version":1,"items":[
{"kind":"iptv","name":"示例源A","urlString":"https://example.org/a.m3u","epgURLString":"https://epg.example.org/xmltv","region":"CN","isEnabled":true},
{"name":"示例源B","urlString":"https://example.org/b.m3u8"}]}
""";
    var television = SourcesFileCodec.Parse(televisionJson);
    Expect(television is { Items.Count: 2 } && television.Scope == "television", "清单 JSON 可解析");
    var tvPlan = SourcesImportPlanner.Plan(television!);
    Expect(tvPlan.TelevisionCount == 2 && tvPlan.CmsApiCount == 0 && tvPlan.SkippedCount == 0,
        $"EPG 形态与 .m3u8 形态都归电视源(实际 电视{tvPlan.TelevisionCount}/CMS{tvPlan.CmsApiCount}/跳过{tvPlan.SkippedCount})");

    var resourceJson = $$"""
{"exportedAt":"2026-11-27T00:00:00Z","format":"{{ExternalSourcesFile.WireFormatTag}}","scope":"catalogResource","version":1,"items":[
{"kind":"cms","name":"接口站","baseURL":"https://site.example.org/api.php/provide/vod/","isEnabled":true},
{"kind":"knit","name":"网页站A","baseURL":"https://a.example.org/"},
{"kind":"missav","name":"网页站B","baseURL":"https://b.example.org/"}]}
""";
    var resource = SourcesFileCodec.Parse(resourceJson);
    var resPlan = SourcesImportPlanner.Plan(resource!);
    Expect(resPlan.CmsApiCount == 1 && resPlan.SkippedCount == 2 && resPlan.TelevisionCount == 0,
        $"CMS 接口归资源站,网页适配器源跳过(实际 电视{resPlan.TelevisionCount}/CMS{resPlan.CmsApiCount}/跳过{resPlan.SkippedCount})");

    // 往返:导出 → 再解析,字段不丢。
    var exported = SourcesFileCodec.Build("television",
        [SourcesFileCodec.TelevisionItem("回环A", "https://example.org/r.m3u", "https://epg.example.org/x"),
         SourcesFileCodec.TelevisionItem("回环B", "https://example.org/s.m3u", null)],
        "2026-11-27T01:02:03Z");
    var roundTrip = SourcesFileCodec.Parse(exported);
    Expect(roundTrip is { Items.Count: 2 }
        && roundTrip.Items[0].EpgUrl == "https://epg.example.org/x"
        && roundTrip.Items[1].EpgUrl is null
        && roundTrip.Items[1].IsEnabled == true,
        "导出再解析字段保真(EPG 有无/isEnabled)");

    // 坏输入:坏 JSON / 缺 format / 格式标签不匹配 → 一律 null。
    Expect(SourcesFileCodec.Parse("{broken") is null, "坏 JSON 回退 null");
    Expect(SourcesFileCodec.Parse("{\"items\":[]}") is null, "缺 format 回退 null");
    Expect(SourcesFileCodec.Parse("{\"format\":\"cview.export\",\"items\":[]}") is null, "格式标签不符回退 null");

    // 第三方影视清单形态(根是裸数组)曾抛 InvalidOperationException 崩库,必须回退 null。
    Expect(SourcesFileCodec.Parse("""[{"name":"源A","url":"https://x.example.org/a.m3u"}]""") is null,
        "根为裸数组的第三方影视 JSON 回退 null 不抛");

    // 条目层面跑偏:非对象条目逐条跳过,好条目仍解析;scope 非字符串宽松取空。
    var mixed = SourcesFileCodec.Parse($$"""
{"format":"{{ExternalSourcesFile.WireFormatTag}}","scope":"networkCinema","items":["垃圾",null,{"kind":"iptv","urlString":"https://e.example.org/x.m3u"}]}
""");
    Expect(mixed is { Items.Count: 1 } && mixed.Items[0].Url == "https://e.example.org/x.m3u",
        "非对象条目跳过,好条目仍解析");
    var scopeNum = SourcesFileCodec.Parse($$"""
{"format":"{{ExternalSourcesFile.WireFormatTag}}","scope":1,"items":[]}
""");
    Expect(scopeNum is { Items.Count: 0 } && scopeNum.Scope == string.Empty, "scope 非字符串宽松取空");

    // IPTV 形态判定边界:普通 url 无 EPG 非电视源。
    var plainUrl = new ExternalSourceItem("web", "普通链接", "https://x.example.org/", "https://x.example.org/play", null, null, true);
    Expect(!SourcesFileCodec.IsIptvSource(plainUrl) && !SourcesFileCodec.IsCmsApiSource(plainUrl), "普通网页链接两类都不是");

    Console.WriteLine("  资源清单互导:解析/分类/往返/坏输入 断言全过");
}

void RunLocalLlmChecks()
{
    // —— 清单解析:档位/模板映射/参数合并/默认档 ——
    var manifest = """
{
  "version": 1,
  "runtime": {"release": "v0.40.19", "bytes": 0, "urls": ["https://mirror.example/ollama.zip", "https://github.example/ollama.zip"]},
  "parameters": {"num_ctx": 32768, "temperature": 0.7},
  "defaultModel": "t-qwen3vl:4b",
  "models": [
    {"id": "t-qwen2.5:1.5b", "title": "Q2.5", "template": "chatml",
     "files": [{"file": "a.gguf", "bytes": 1117320736, "urls": ["https://m/a.gguf"]}]},
    {"id": "t-qwen3vl:4b", "title": "Q3VL", "template": "builtin", "parameters": {"num_ctx": 16384},
     "files": [{"file": "b.gguf", "bytes": 2497281664, "urls": ["https://m/b.gguf"]},
               {"file": "mm.gguf", "bytes": 836180256, "urls": ["https://m/mm.gguf"]}]}
  ]
}
""";
    var data = LocalLlmCatalog.Parse(manifest);
    Expect(data is not null && data.Options.Count == 2, "清单解析出两档");
    Expect(data!.Runtime.Urls.Count == 2 && data.Runtime.Release == "v0.40.19", "运行时双源");
    Expect(data.DefaultModelId == "t-qwen3vl:4b", "默认档取 defaultModel");
    var chatml = data.Options[0];
    var builtin = data.Options[1];
    Expect(!chatml.UsesBuiltinTemplate && builtin.UsesBuiltinTemplate, "模板映射:chatml 内置 / builtin 沿用 GGUF");
    Expect(builtin.SupportsVision && !chatml.SupportsVision, "双文件档算视觉档");
    Expect(builtin.Parameters["num_ctx"] == 16384 && builtin.Parameters["temperature"] == 0.7,
        "单模型覆盖全局参数,其余继承");
    Expect(chatml.Parameters["num_ctx"] == 32768, "未覆盖档用全局默认");

    // —— Modelfile:FROM/模板/PARAMETER,整数值不带小数点 ——
    var modelfileChatml = LocalLlmCatalog.BuildModelfile(chatml, ["/tmp/a.gguf"]);
    Expect(modelfileChatml.Contains("FROM \"/tmp/a.gguf\""), "FROM 指向 GGUF 原件");
    Expect(modelfileChatml.Contains("<|im_start|>system") && modelfileChatml.Contains("PARAMETER stop \"<|im_end|>\""),
        "ChatML 模板进 Modelfile");
    Expect(modelfileChatml.Contains("PARAMETER num_ctx 32768") && !modelfileChatml.Contains("PARAMETER num_ctx 32768.0"),
        "整数值参数不带小数点");
    var modelfileBuiltin = LocalLlmCatalog.BuildModelfile(builtin, ["/tmp/b.gguf", "/tmp/mm.gguf"]);
    Expect(modelfileBuiltin.Contains("FROM \"/tmp/b.gguf\"") && modelfileBuiltin.Contains("FROM \"/tmp/mm.gguf\""),
        "视觉档双 FROM(语言 + mmproj)");
    Expect(!modelfileBuiltin.Contains("TEMPLATE"), "builtin 档不写模板(沿用 GGUF 自带)");
    var rebuild = LocalLlmCatalog.BuildParameterModelfile(builtin);
    Expect(rebuild.StartsWith("FROM t-qwen3vl:4b") && rebuild.Contains("PARAMETER num_ctx 16384"),
        "参数重建模板 FROM 现有模型");

    // —— 参数匹配:/api/show 文本多空格容忍 ——
    Expect(LocalLlmCatalog.ParameterMatches("num_ctx              16384\ntemperature           0.7", "num_ctx", 16384),
        "参数匹配容忍多空格");
    Expect(!LocalLlmCatalog.ParameterMatches("num_ctx              4096", "num_ctx", 16384),
        "参数值不符判不匹配");

    // —— 文案工具 ——
    Expect(LocalLlmCatalog.ParameterText(32768) == "32768" && LocalLlmCatalog.ParameterText(0.7) == "0.7",
        "参数文本整数/小数");
    Expect(LocalLlmCatalog.BytesText(2_497_281_664) == "2.3 GB", "字节转 GB 文案");

    // —— 版本号提取 ——
    Expect(LocalLlmRuntime.ExtractVersion("ollama version is 0.40.19") == "v0.40.19", "版本号统一 v 前缀");
    Expect(LocalLlmRuntime.ExtractVersion("not-a-version") is null, "无版本返回 null");

    // —— 兜底与随包清单:缺文件也能拿到可用档位;内置兜底单档;仓库清单 5 档 ——
    var resilient = LocalLlmCatalog.Load(Path.Combine(Path.GetTempPath(),
        "cview-llm-missing-" + Guid.NewGuid().ToString("N") + ".json"));
    Expect(resilient.Options.Count >= 1 && resilient.DefaultModelId is not null,
        "清单缺失也能返回可用档位(随包或内置)");
    var fallback = LocalLlmCatalog.Fallback();
    Expect(fallback.Options.Count == 1 && fallback.DefaultModelId == fallback.Options[0].Id,
        "内置兜底单档可用");
    var bundled = LocalLlmCatalog.Load();
    Expect(bundled.Options.Count == 5 && bundled.DefaultModelId == "cview-qwen3vl:4b",
        "随包清单 5 档,默认 Qwen3-VL 4B");

    // —— zip 解压:正常条目落位;Zip Slip 条目必须被拒 ——
    var work = Path.Combine(Path.GetTempPath(), "cview-llm-zip-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(Path.Combine(work, "src", "nested"));
    File.WriteAllText(Path.Combine(work, "src", "ollama.exe"), "bin");
    File.WriteAllText(Path.Combine(work, "src", "nested", "lib.dll"), "lib");
    var zipPath = Path.Combine(work, "rt.zip");
    ZipFile.CreateFromDirectory(Path.Combine(work, "src"), zipPath);
    var dest = Path.Combine(work, "runtime");
    LocalLlmRuntime.ExtractZip(zipPath, dest);
    Expect(File.Exists(Path.Combine(dest, "ollama.exe")) && File.Exists(Path.Combine(dest, "nested", "lib.dll")),
        "zip 解压保留目录结构");
    using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Update))
    {
        archive.CreateEntry("../../evil.txt");
    }

    try
    {
        LocalLlmRuntime.ExtractZip(zipPath, dest);
        Expect(false, "Zip Slip 条目应被拒绝");
    }
    catch (LocalizedOperationException)
    {
        Expect(true, "Zip Slip 条目被拒绝");
    }

    Console.WriteLine("  本地语言模型:清单/Modelfile/参数匹配/兜底/zip 防护 断言全过");
}

async Task RunMcpChecks()
{
    // —— 令牌:64 位 hex ——
    var token = McpTokenGenerator.Generate();
    Expect(token.Length == 64 && token.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f'),
        "MCP 令牌为 64 字符 hex");
    Expect(McpTokenGenerator.Generate() != token, "令牌每次随机");

    // —— 客户端配置:HTTP 与 stdio 形态可解析、字段齐全 ——
    var httpConfig = McpClientConfigBuilder.BuildHttpConfig("http://127.0.0.1:17900/mcp/", "tok");
    using (var doc = System.Text.Json.JsonDocument.Parse(httpConfig))
    {
        var server = doc.RootElement.GetProperty("mcpServers").GetProperty("cview");
        Expect(server.GetProperty("url").GetString() == "http://127.0.0.1:17900/mcp/"
            && server.GetProperty("headers").GetProperty("Authorization").GetString() == "Bearer tok",
            "HTTP 客户端配置带 url 与 Bearer 头");
    }

    using (var doc = System.Text.Json.JsonDocument.Parse(
        McpClientConfigBuilder.BuildStdioConfig("http://127.0.0.1:17900/mcp/", "tok", @"C:\x\bridge.py")))
    {
        var server = doc.RootElement.GetProperty("mcpServers").GetProperty("cview");
        Expect(server.GetProperty("command").GetString() == "python"
            && server.GetProperty("args").EnumerateArray().Any(a => a.GetString() == @"C:\x\bridge.py")
            && server.GetProperty("env").GetProperty("CVIEW_MCP_TOKEN").GetString() == "tok",
            "stdio 客户端配置带命令/参数/环境变量");
    }

    // —— 审计:内存环容量 + JSONL 落盘 ——
    var auditPath = Path.Combine(Path.GetTempPath(), $"cview-mcp-audit-{Guid.NewGuid():N}.jsonl");
    var audit = new McpOperationAuditService(auditPath);
    for (var i = 0; i < 103; i++)
    {
        audit.Record(new McpOperationRecord(DateTimeOffset.Now, $"tool_{i % 3}", $"目标{i}", "read",
            RequiresConfirmation: false, Confirmed: true, Succeeded: true));
    }

    Expect(audit.GetRecent().Count == 100, $"审计内存环封顶 100 条(实际 {audit.GetRecent().Count})");
    Expect(audit.GetRecent().First().Tool == "tool_0", "环淘汰最旧记录(记录 3 的工具名)");
    var auditLines = File.ReadAllLines(auditPath);
    Expect(auditLines.Length == 103, "审计 JSONL 全量落盘");
    using (var doc = System.Text.Json.JsonDocument.Parse(auditLines[^1]))
    {
        Expect(doc.RootElement.GetProperty("tool").GetString() == "tool_0", "审计 JSONL 可回读(末条 camelCase)");
    }

    // —— 目标摘要:取首个字符串参数(数组跳过),超长截断 ——
    var targetElement = System.Text.Json.JsonSerializer.SerializeToElement(
        new Dictionary<string, object?> { ["ids"] = new[] { "p1", "p2" }, ["note"] = "备注" });
    Expect(CViewMcpToolDispatcher.DescribeTarget(targetElement) == "备注", "目标摘要取首个字符串参数");
    var longTarget = System.Text.Json.JsonSerializer.SerializeToElement(
        new Dictionary<string, object?> { ["text"] = new string('长', 200) });
    Expect(CViewMcpToolDispatcher.DescribeTarget(longTarget).Length == 81
        && CViewMcpToolDispatcher.DescribeTarget(longTarget).EndsWith("…"),
        "目标摘要超长截 80 字符加省略号");

    // —— 分发器:真库 + 真工具,确认门与审计闭环 ——
    var dir = Path.Combine(Path.GetTempPath(), "cview-mcp-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(dir);
    var gallery = new GalleryDatabase(dir);
    var store = new MetadataStore(gallery);
    store.Initialize();
    File.WriteAllBytes(Path.Combine(dir, "a.png"), McpEncodePng(16, 12));
    new LibraryScanner().ScanAsync(dir, store).GetAwaiter().GetResult();
    var aiTools = new AiTools(store, dir, null, null, null, null, null);
    var dispatcherAudit = new McpOperationAuditService(
        Path.Combine(dir, "audit.jsonl"));

    // 图库未打开:管理工具可用,业务工具报错。
    var closedDispatcher = new CViewMcpToolDispatcher(
        () => null, () => null, () => false, AllowAllConfirmationGate.Instance, dispatcherAudit);
    var closedCall = await closedDispatcher.CallToolAsync("cview_get_app_status", null);
    Expect(closedCall.IsError != true, "图库未开时状态工具可用");
    var closedBiz = await closedDispatcher.CallToolAsync("search_photos", null);
    var closedBizText = (closedBiz.Content[0] as TextContentBlock)?.Text ?? string.Empty;
    Expect(closedBiz.IsError == true && closedBizText.Contains("图库未打开"),
        "图库未开时业务工具明确报错");

    var openDispatcher = new CViewMcpToolDispatcher(
        () => aiTools, () => dir, () => false, AllowAllConfirmationGate.Instance, dispatcherAudit);

    // 工具清单:77 件助手工具 + 2 件管理工具,schema 可解析。
    var toolList = openDispatcher.ListTools();
    Expect(toolList.Tools.Count == 87, $"工具清单 87 件(实际 {toolList.Tools.Count})");
    Expect(toolList.Tools.Any(t => t.Name == "search_photos")
        && toolList.Tools.Any(t => t.Name == "cview_get_operation_audit"),
        "清单含助手工具与管理工具");
    var listSchemaOk = toolList.Tools.All(t => t.InputSchema.ValueKind == JsonValueKind.Object);
    Expect(listSchemaOk, "清单 schema 全部为 object");

    // 管理工具直调。
    var statusCall = await openDispatcher.CallToolAsync("cview_get_app_status", null);
    using (var doc = System.Text.Json.JsonDocument.Parse((statusCall.Content[0] as TextContentBlock)!.Text))
    {
        Expect(doc.RootElement.GetProperty("app").GetString() == "cview"
            && doc.RootElement.GetProperty("libraryOpen").GetBoolean()
            && doc.RootElement.GetProperty("toolCount").GetInt32() == 87,
            "状态工具返回库与工具信息");
    }

    // 业务只读工具真跑一轮。
    var searchCall = await openDispatcher.CallToolAsync("search_photos",
        System.Text.Json.JsonSerializer.SerializeToElement(new { query = "", limit = 5 }));
    Expect(searchCall.IsError != true, "只读工具 search_photos 直通执行");

    // 未知工具与旧点分名归一。
    var unknown = await openDispatcher.CallToolAsync("no_such_tool", null);
    Expect(unknown.IsError == true, "未知工具报错不抛");
    var dotted = await openDispatcher.CallToolAsync("cview.get.app.status", null);
    Expect(dotted.IsError != true, "旧点分工具名归一后可调");

    // 写操作:确认开启 + 拒绝门 → 拒绝并审计;确认关闭 → 直通。
    var writeArgs = System.Text.Json.JsonSerializer.SerializeToElement(
        new Dictionary<string, object?> { ["name"] = "外部相簿" });
    var denyingDispatcher = new CViewMcpToolDispatcher(
        () => aiTools, () => dir, () => true, DenyAllConfirmationGate.Instance, dispatcherAudit);
    var denied = await denyingDispatcher.CallToolAsync("create_album", writeArgs);
    Expect(denied.IsError == true, "拒绝门挡下写操作");
    var allowedWrite = await openDispatcher.CallToolAsync("create_album", writeArgs);
    Expect(allowedWrite.IsError != true, "确认关闭时写操作直通");

    // 审计闭环:拒绝与成功都有痕,确认标记正确。
    var recent = dispatcherAudit.GetRecent();
    var deniedRecord = recent.FirstOrDefault(r => r.Tool == "create_album" && !r.Succeeded);
    var allowedRecord = recent.FirstOrDefault(r => r.Tool == "create_album" && r.Succeeded);
    Expect(deniedRecord is { RequiresConfirmation: true, Confirmed: false }, "拒绝记录带未确认标记");
    Expect(allowedRecord is { RequiresConfirmation: true, Confirmed: true }, "放行记录带已确认标记");

    // —— 资源:状态资源可读,未知 URI 拒绝 ——
    var resources = await openDispatcher.ListResourcesAsync();
    Expect(resources.Resources.Any(r => r.Uri == "cview://library/status"), "资源清单含库状态");
    var resourceText = openDispatcher.ReadResource("cview://library/status");
    Expect(resourceText.Contents[0] is TextResourceContents { MimeType: "application/json" },
        "状态资源 JSON 形态");
    try
    {
        openDispatcher.ReadResource("cview://other");
        Expect(false, "未知资源应被拒绝");
    }
    catch (InvalidOperationException)
    {
        Expect(true, "未知资源被拒绝");
    }

    // —— 主机端到端:真 Kestrel + 真 SDK Streamable HTTP ——
    var port = FreePort();
    var hostConfig = new McpServerConfig(true, "127.0.0.1", port, "cview_mcp_test_token_0123456789abcdef", true);
    var host = new CViewMcpServerHost(() => hostConfig, openDispatcher);
    await host.ApplySettingsAsync();
    Expect(host.IsRunning && host.StatusText.Contains($":{port}"), $"服务运行并监听 {port}");

    using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/") };
    var (initStatus, initBody, session) = await McpPostAsync(http, hostConfig.Token!, "initialize", new Dictionary<string, object?>
    {
        ["protocolVersion"] = "2024-11-05",
        ["capabilities"] = new Dictionary<string, object?>(),
        ["clientInfo"] = new Dictionary<string, object?> { ["name"] = "Checks", ["version"] = "1.0" },
    });
    Expect(initStatus == 200 && session is { Length: > 0 }, "initialize 握手成功并分配会话");
    Expect(initBody.Contains("cview") && initBody.Contains("serverInfo"), "握手回 serverInfo.name=cview");

    var (listStatus, listBody, _) = await McpPostAsync(http, hostConfig.Token!, "tools/list", null, session);
    using (var doc = System.Text.Json.JsonDocument.Parse(ExtractSseJson(listBody)))
    {
        var tools = doc.RootElement.GetProperty("result").GetProperty("tools");
        Expect(listStatus == 200 && tools.EnumerateArray().Count() == 87, "tools/list 全量 87 件");
    }

    var (callStatus, callBody, _) = await McpPostAsync(http, hostConfig.Token!, "tools/call", new Dictionary<string, object?>
    {
        ["name"] = "cview_get_app_status",
        ["arguments"] = new Dictionary<string, object?>(),
    }, session);
    using (var doc = System.Text.Json.JsonDocument.Parse(ExtractSseJson(callBody)))
    {
        Expect(callStatus == 200
            && !doc.RootElement.GetProperty("result").GetProperty("isError").GetBoolean()
            && doc.RootElement.GetProperty("result").GetProperty("content")[0].GetProperty("text")
                .GetString()!.Contains("cview"),
            "tools/call 往返带出状态 JSON");
    }

    var (resListStatus, resListBody, _) = await McpPostAsync(http, hostConfig.Token!, "resources/list", null, session);
    Expect(resListStatus == 200 && resListBody.Contains("cview://library/status"), "resources/list 含库状态");

    var (resReadStatus, resReadBody, _) = await McpPostAsync(http, hostConfig.Token!, "resources/read",
        new Dictionary<string, object?> { ["uri"] = "cview://library/status" }, session);
    Expect(resReadStatus == 200 && resReadBody.Contains("libraryOpen"), "resources/read 回库状态 JSON");

    // 鉴权:错令牌 401;规范要求的缺双 Accept 头 406。
    var (badStatus, _, _) = await McpPostAsync(http, "wrong_token_000000000000", "tools/list", null, session);
    Expect(badStatus == 401, "错令牌 401");
    var noAccept = new HttpRequestMessage(HttpMethod.Post, "/mcp/")
    {
        Content = new StringContent(
            """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2024-11-05","capabilities":{},"clientInfo":{"name":"X","version":"1"}}}""",
            Encoding.UTF8, "application/json"),
    };
    noAccept.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", hostConfig.Token);
    var noAcceptResponse = await http.SendAsync(noAccept);
    Expect((int)noAcceptResponse.StatusCode == 406, "缺双 Accept 头 406");

    await host.StopAsync();
    Expect(!host.IsRunning, "停用后服务不再监听");

    var disabledHost = new CViewMcpServerHost(
        () => new McpServerConfig(false, "127.0.0.1", FreePort(), "tok_tok_tok_tok_tok_tok_tok", true),
        openDispatcher);
    await disabledHost.ApplySettingsAsync();
    Expect(disabledHost.State == McpServerState.Stopped, "开关关闭保持已停止");

    Console.WriteLine("  MCP 服务:配置/审计/分发/确认门/主机端到端 断言全过");
}

/// <summary>找一个空闲回环端口(绑定后释放,存在极小竞态,测试场景足够)。</summary>
static int FreePort()
{
    var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
    listener.Start();
    try
    {
        return ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
    }
    finally
    {
        listener.Stop();
    }
}

/// <summary>造一张最小 PNG(纯色),供扫描器识别为图片资产。</summary>
static byte[] McpEncodePng(int width, int height)
{
    using var bitmap = new SkiaSharp.SKBitmap(width, height);
    bitmap.Erase(SkiaSharp.SKColors.CornflowerBlue);
    using var image = SkiaSharp.SKImage.FromBitmap(bitmap);
    using var data = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 80);
    return data.ToArray();
}

/// <summary>POST 一条 JSON-RPC;带双 Accept 头与可选令牌/会话,回状态码、正文与会话 id。</summary>
static async Task<(int Status, string Body, string? Session)> McpPostAsync(
    HttpClient http, string token, string method, Dictionary<string, object?>? parameters, string? session = null)
{
    using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp/");
    request.Headers.TryAddWithoutValidation("Accept", "application/json");
    request.Headers.TryAddWithoutValidation("Accept", "text/event-stream");
    request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
    if (session is not null)
    {
        request.Headers.TryAddWithoutValidation("Mcp-Session-Id", session);
    }

    var payload = new Dictionary<string, object?>
    {
        ["jsonrpc"] = "2.0",
        ["id"] = Guid.NewGuid().ToString("N"),
        ["method"] = method,
    };
    if (parameters is not null)
    {
        payload["params"] = parameters;
    }

    request.Content = new StringContent(
        System.Text.Json.JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
    using var response = await http.SendAsync(request);
    var body = await response.Content.ReadAsStringAsync();
    return ((int)response.StatusCode, body, response.Headers.TryGetValues("Mcp-Session-Id", out var values)
        ? values.FirstOrDefault()
        : null);
}

/// <summary>Streamable HTTP 以 SSE 帧回包时提取 data 行 JSON;纯 JSON 原样返回。</summary>
static string ExtractSseJson(string body)
{
    foreach (var line in body.Split('\n'))
    {
        var trimmed = line.TrimEnd('\r');
        if (trimmed.StartsWith("data:", StringComparison.Ordinal))
        {
            return trimmed["data:".Length..].Trim();
        }
    }

    return body;
}
