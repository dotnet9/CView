using CView.Core.Imaging;
using CView.Core.Layout;

// 无 UI 断言自测(命令行工具链不引测试框架,先用可执行 target 做检查)。
var failures = new List<string>();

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

// 档位映射:足够且最小。
Expect(ThumbnailTierExtensions.ForLongestEdge(80) == ThumbnailTier.Tiny, "80px → Tiny");
Expect(ThumbnailTierExtensions.ForLongestEdge(256) == ThumbnailTier.Small, "256px → Small(边界含)");
Expect(ThumbnailTierExtensions.ForLongestEdge(300) == ThumbnailTier.Medium, "300px → Medium(超出 Small 即升档)");
Expect(ThumbnailTierExtensions.ForLongestEdge(900) == ThumbnailTier.Large, "900px → Large(超出 Medium 即升档)");
Expect(ThumbnailTierExtensions.ForLongestEdge(5000) == ThumbnailTier.Large, "5000px → Large");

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
