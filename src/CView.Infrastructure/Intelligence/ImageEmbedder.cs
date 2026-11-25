using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SkiaSharp;

namespace CView.Infrastructure.Intelligence;

/// <summary>
/// SigLIP2 图像编码器(ONNX):解码 → 拉伸到 256² → (x/255−0.5)/0.5 归一化 →
/// 推理 → L2 归一化输出 768 维向量,与 TagIndex 的标签向量同空间。
/// 输入/输出名从模型元数据自动发现,适配不同导出命名。
/// </summary>
public sealed class ImageEmbedder : IDisposable
{
    public const int InputSize = 256;
    private const float Mean = 0.5f;
    private const float Std = 0.5f;

    private readonly InferenceSession _session;
    private readonly string _inputName;
    private readonly string _outputName;

    private ImageEmbedder(InferenceSession session, string inputName, string outputName)
    {
        _session = session;
        _inputName = inputName;
        _outputName = outputName;
    }

    /// <summary>模型不存在或加载失败返回 null,调用方降级为无智能模式。</summary>
    public static ImageEmbedder? TryCreate(string modelPath)
    {
        if (!File.Exists(modelPath))
        {
            return null;
        }

        try
        {
            var session = new InferenceSession(modelPath);
            var inputName = session.InputMetadata.Keys.First();
            var outputName = session.OutputMetadata.Keys
                .FirstOrDefault(k => k.Contains("embed", StringComparison.OrdinalIgnoreCase))
                ?? session.OutputMetadata.Keys.First();
            return new ImageEmbedder(session, inputName, outputName);
        }
        catch (Exception ex) when (ex is OnnxRuntimeException or IOException)
        {
            return null;
        }
    }

    /// <summary>图像字节 → 归一化嵌入向量;解码失败抛 InvalidDataException。</summary>
    public float[] Embed(byte[] imageBytes)
    {
        using var bitmap = SKBitmap.Decode(imageBytes)
            ?? throw new InvalidDataException("无法解码图像。");
        var tensor = Preprocess(bitmap);
        using var results = _session.Run(new NamedOnnxValue[] { NamedOnnxValue.CreateFromTensor(_inputName, tensor) });
        var raw = results.First().AsEnumerable<float>().ToArray();
        Normalize(raw);
        return raw;
    }

    public DenseTensor<float> Preprocess(SKBitmap source)
    {
        using var resized = source.Resize(
            new SKImageInfo(InputSize, InputSize), new SKSamplingOptions(SKCubicResampler.Mitchell));

        var tensor = new DenseTensor<float>([1, 3, InputSize, InputSize]);
        var plane = InputSize * InputSize;
        for (var y = 0; y < InputSize; y++)
        {
            for (var x = 0; x < InputSize; x++)
            {
                var pixel = resized.GetPixel(x, y);
                var target = y * InputSize + x;
                tensor[0, 0, target] = NormalizeChannel(pixel.Red);
                tensor[0, 1, target] = NormalizeChannel(pixel.Green);
                tensor[0, 2, target] = NormalizeChannel(pixel.Blue);
            }
        }

        return tensor;
    }

    private static float NormalizeChannel(byte value) => (value / 255f - Mean) / Std;

    private static void Normalize(float[] vector)
    {
        double sum = 0;
        foreach (var value in vector)
        {
            sum += value * value;
        }

        var norm = Math.Sqrt(sum);
        if (norm == 0)
        {
            return;
        }

        for (var i = 0; i < vector.Length; i++)
        {
            vector[i] = (float)(vector[i] / norm);
        }
    }

    public void Dispose() => _session.Dispose();
}
