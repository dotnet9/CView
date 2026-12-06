using Lang = CView.Modules.Music.Localization.Language;

namespace CView.Modules.Music.Domain.Sources;

/// <summary>
/// GD 音乐台聚合的曲库源目录(原型标题栏搜索的「曲库源」下拉):上游一次聚合十家,
/// 一次检索只走其中一家(请求带 source 参数)。默认 QQ 音乐(原型定稿)。
/// 显示名走 i18n(键在 Search 组);Id 即 GD 请求的 source 参数,搜索结果落库的歌曲 SourceId 也用它,
/// 起播解析(Playback 地址)跟着同一 id 走,选了哪家就播哪家。
/// </summary>
public static class GdMusicSourceCatalog
{
    /// <summary>单个曲库源选项:Id = GD 请求的 source 参数;TitleKey = i18n 键(测试/设计态回退键名)。</summary>
    public sealed record GdSourceOption(string Id, string TitleKey);

    public static readonly GdSourceOption Tencent = new("tencent", Lang.Search.GdTencent);
    public static readonly GdSourceOption Netease = new("netease", Lang.Search.GdNetease);
    public static readonly GdSourceOption Kuwo = new("kuwo", Lang.Search.GdKuwo);
    public static readonly GdSourceOption Tidal = new("tidal", Lang.Search.GdTidal);
    public static readonly GdSourceOption Qobuz = new("qobuz", Lang.Search.GdQobuz);
    public static readonly GdSourceOption Joox = new("joox", Lang.Search.GdJoox);
    public static readonly GdSourceOption Bilibili = new("bilibili", Lang.Search.GdBilibili);
    public static readonly GdSourceOption Apple = new("apple", Lang.Search.GdApple);
    public static readonly GdSourceOption Ytmusic = new("ytmusic", Lang.Search.GdYtmusic);
    public static readonly GdSourceOption Embeat = new("embeat", Lang.Search.GdEmbeat);

    /// <summary>下拉顺序:QQ 音乐(默认)打头,其余照原型下拉顺序。</summary>
    public static readonly GdSourceOption[] Options =
        [Tencent, Netease, Kuwo, Tidal, Qobuz, Joox, Bilibili, Apple, Ytmusic, Embeat];

    /// <summary>默认曲库源(原型定稿:QQ 音乐)。</summary>
    public static readonly GdSourceOption Default = Tencent;
}
