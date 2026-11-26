using CView.Core.Imaging;
using CView.Core.Media;
using CView.Infrastructure.Data;
using SkiaSharp;

namespace CView.Infrastructure.Scanning;

/// <summary>体检阈值(可按图库体量覆盖)。</summary>
public sealed record HealthOptions(
    /// <summary>超过该体积的视频算「超大」;默认 2 GB。</summary>
    long BigVideoBytes = 2L << 30,
    /// <summary>dHash 汉明距离不超过该值算相似;默认 8。</summary>
    int SimilarHamming = 8,
    /// <summary>拉普拉斯方差低于该值算模糊;默认 60。</summary>
    double BlurVariance = 60.0,
    /// <summary>模糊检测的降采样最长边。</summary>
    int SampleEdge = 160);

/// <summary>一个体检结论:同类问题资产的集合。</summary>
public sealed record HealthGroup(string Kind, string Title, IReadOnlyList<string> AssetIds);

/// <summary>体检进度(状态行展示)。</summary>
public sealed record HealthProgress(int Scanned, int Total, string Phase);

/// <summary>体检总报告:分组 + 扫描量 + 本次补算的指纹数。</summary>
public sealed record HealthReport(IReadOnlyList<HealthGroup> Groups, int Scanned, int FingerprintsAdded);

/// <summary>
/// 图库体检:模糊照片(拉普拉斯方差)、超大视频(体积阈值)、相似照片(dHash 聚类)、
/// 重复文件(SHA-256 分组)、损坏文件(解码失败)。纯读 + 指纹回写,不动照片本体;
/// 每张图一次解码,同时产出模糊度量与 dHash。
/// </summary>
public sealed class HealthScanner(MetadataStore store, string photoRoot)
{
    public HealthReport Run(
        HealthOptions? options = null,
        IProgress<HealthProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var opt = options ?? new HealthOptions();
        var assets = store.GetVisibleAssets();
        progress?.Report(new HealthProgress(0, assets.Count, "准备"));

        // —— 指纹补算:重复检测要 SHA-256,老库存量可能为空 ——
        var fingerprintsAdded = BackfillFingerprints(assets, progress, cancellationToken);
        if (fingerprintsAdded > 0)
        {
            assets = store.GetVisibleAssets(); // 指纹落库后重取,后续分组直接用列值。
        }

        // —— 重复文件:同 SHA-256 ≥ 2 ——
        var duplicateIds = assets
            .Where(a => a.Sha256 is not null)
            .GroupBy(a => a.Sha256!)
            .Where(group => group.Count() >= 2)
            .SelectMany(group => group)
            .Select(a => a.Id)
            .ToList();

        // —— 超大视频 ——
        var bigVideoIds = assets
            .Where(a => a.Kind == AssetKind.Video && a.FileSize >= opt.BigVideoBytes)
            .Select(a => a.Id)
            .ToList();

        // —— 图像逐张:模糊 / 相似 / 损坏 ——
        var images = assets.Where(a => a.Kind == AssetKind.Image).ToList();
        var blurryIds = new List<string>();
        var corruptIds = new List<string>();
        var hashes = new List<(string Id, ulong Hash)>(images.Count);
        for (var index = 0; index < images.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReportEvery(progress, index + 1, images.Count, "体检图片");

            var image = images[index];
            try
            {
                using var source = SKBitmap.Decode(File.ReadAllBytes(FilePath(image.Id)));
                if (source is null)
                {
                    corruptIds.Add(image.Id);
                    continue;
                }

                if (Math.Min(source.Width, source.Height) >= 64)
                {
                    var (gray, width, height) = ToGrayFitted(source, opt.SampleEdge);
                    if (LaplacianVariance(gray, width, height) < opt.BlurVariance)
                    {
                        blurryIds.Add(image.Id);
                    }
                }

                if (source.Width >= 9 && source.Height >= 8)
                {
                    var (tiny, _, _) = ToGrayExact(source, 9, 8);
                    hashes.Add((image.Id, PerceptualHash.DHash64(tiny)));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                or InvalidOperationException or InvalidDataException or ArgumentNullException)
            {
                // 解码失败(含 Skia 对坏数据抛 ArgumentNullException)= 损坏信号。
                corruptIds.Add(image.Id);
            }
        }

        var similarIds = ClusterSimilar(hashes, opt.SimilarHamming);

        var groups = new List<HealthGroup>
        {
            new("blur", $"模糊照片({blurryIds.Count})", blurryIds),
            new("bigvideo", $"超大视频(≥{opt.BigVideoBytes / (double)(1 << 30):0.#} GB,共 {bigVideoIds.Count})", bigVideoIds),
            new("similar", $"相似照片({similarIds.Count})", similarIds),
            new("duplicate", $"重复文件({duplicateIds.Count})", duplicateIds),
        };
        if (corruptIds.Count > 0)
        {
            groups.Add(new HealthGroup("corrupt", $"损坏/不可解码({corruptIds.Count})", corruptIds));
        }

        return new HealthReport(groups, images.Count, fingerprintsAdded);
    }

    /// <summary>给缺指纹的资产补 SHA-256 并分批落库;返回补算条数。</summary>
    private int BackfillFingerprints(
        IReadOnlyList<AssetRecord> assets,
        IProgress<HealthProgress>? progress,
        CancellationToken cancellationToken)
    {
        var pending = assets.Where(a => a.Sha256 is null).ToList();
        if (pending.Count == 0)
        {
            return 0;
        }

        var entries = new List<(string Id, string Sha)>();
        for (var index = 0; index < pending.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReportEvery(progress, index + 1, pending.Count, "补指纹");
            var sha = LibraryScanner.ComputeSha256(FilePath(pending[index].Id));
            if (sha is not null)
            {
                entries.Add((pending[index].Id, sha));
            }
        }

        foreach (var chunk in entries.Chunk(256))
        {
            store.SetSha256(chunk);
        }

        return entries.Count;
    }

    /// <summary>贪心聚类:与既有簇首距离 ≤ 阈值并入,否则开新簇;只返回成员 ≥ 2 的簇。</summary>
    private static List<string> ClusterSimilar(IReadOnlyList<(string Id, ulong Hash)> hashes, int threshold)
    {
        var heads = new List<ulong>();
        var clusters = new List<List<string>>();
        foreach (var (id, hash) in hashes)
        {
            var joined = -1;
            for (var i = 0; i < heads.Count; i++)
            {
                if (PerceptualHash.HammingDistance(heads[i], hash) <= threshold)
                {
                    joined = i;
                    break;
                }
            }

            if (joined < 0)
            {
                heads.Add(hash);
                clusters.Add([id]);
            }
            else
            {
                clusters[joined].Add(id);
            }
        }

        return clusters
            .Where(cluster => cluster.Count >= 2)
            .SelectMany(cluster => cluster)
            .ToList();
    }

    /// <summary>等比缩到最长边不超过 edge,展开为 8 位灰度(模糊检测用)。</summary>
    private static (byte[] Gray, int Width, int Height) ToGrayFitted(SKBitmap source, int edge)
    {
        var scale = Math.Min((float)edge / Math.Max(source.Width, source.Height), 1f);
        return ToGrayExact(source,
            Math.Max(1, (int)(source.Width * scale)),
            Math.Max(1, (int)(source.Height * scale)));
    }

    /// <summary>精确缩放到目标尺寸后展开 8 位灰度(dHash 需要 9×8)。</summary>
    private static (byte[] Gray, int Width, int Height) ToGrayExact(SKBitmap source, int width, int height)
    {
        using var resized = source.Resize(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque),
            new SKSamplingOptions(SKCubicResampler.Mitchell));
        if (resized is null)
        {
            throw new InvalidDataException("图像缩放失败。");
        }

        var pixels = resized.Pixels;
        var gray = new byte[pixels.Length];
        for (var i = 0; i < pixels.Length; i++)
        {
            var pixel = pixels[i];
            gray[i] = (byte)((pixel.Red * 299 + pixel.Green * 587 + pixel.Blue * 114) / 1000);
        }

        return (gray, width, height);
    }

    /// <summary>4 邻域拉普拉斯响应的方差:低方差 = 画面平滑 = 模糊。</summary>
    internal static double LaplacianVariance(byte[] gray, int width, int height)
    {
        if (width < 3 || height < 3)
        {
            return double.MaxValue;
        }

        double sum = 0, sumSq = 0;
        var count = 0;
        for (var y = 1; y < height - 1; y++)
        {
            var row = y * width;
            for (var x = 1; x < width - 1; x++)
            {
                var center = gray[row + x];
                var laplacian = 4 * center
                    - gray[row + x - 1] - gray[row + x + 1]
                    - gray[row - width + x] - gray[row + width + x];
                sum += laplacian;
                sumSq += (double)laplacian * laplacian;
                count++;
            }
        }

        if (count == 0)
        {
            return double.MaxValue;
        }

        var mean = sum / count;
        return sumSq / count - mean * mean;
    }

    private string FilePath(string assetId) => Path.Combine(photoRoot, assetId);

    private static void ReportEvery(IProgress<HealthProgress>? progress, int done, int total, string phase)
    {
        if (progress is not null && (done == 1 || done == total || done % 25 == 0))
        {
            progress.Report(new HealthProgress(done, total, phase));
        }
    }
}
