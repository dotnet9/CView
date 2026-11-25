using CView.Core.Imaging;
using CView.Core.Layout;
using CView.Core.Media;
using CView.Infrastructure.Data;
using CView.Infrastructure.Imaging;
using CView.Infrastructure.Platform;
using CView.Infrastructure.Scanning;
using SkiaSharp;

// 无 UI 断言自测(命令行工具链不引测试框架,先用可执行 target 做检查)。
var failures = new List<string>();

RunHashChecks();
RunTierChecks();
await RunGalleryChecks();
RunThumbnailChecks();
RunSettingsChecks();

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
