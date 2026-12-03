namespace CView.Modules.Music.ViewModels.Rows;

/// <summary>近 7 天播放明细行(时间 + 曲名 + 歌手,按播放次序倒序)。</summary>
public sealed record HistoryDetailRow(string PlayedText, string Title, string Artist);
