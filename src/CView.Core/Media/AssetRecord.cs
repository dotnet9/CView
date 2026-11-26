namespace CView.Core.Media;

/// <summary>
/// 图库资产记录:与 SQLite 的 assets 表一一对应。
/// Id 用「图库内相对路径」——稳定、可读、重扫即可对账;
/// 时间戳统一 Unix 秒(captured 暂取文件时间,EXIF 提纯是独立单元)。
/// </summary>
public sealed record AssetRecord(
    string Id,
    string FileName,
    long CapturedAt,
    long AddedAt,
    int PixelWidth,
    int PixelHeight,
    long FileSize,
    AssetKind Kind,
    bool IsDeleted,
    bool Favorite = false,
    string? Sha256 = null,
    int Rating = 0,
    int Flag = 0,
    string Label = "")
{
    /// <summary>未删除资产才参与浏览;回收站由 deleted_at 承载。</summary>
    public bool IsVisible => !IsDeleted;
}
