using CView.Infrastructure.Music;
using CView.Modules.Music.Infrastructure.Sources;

namespace CView.Modules.Music.Domain.Search;

/// <summary>
/// 单个搜歌源的检索端口:按关键词取歌曲列表(适配器负责进程内缓存,命中秒回)。
/// 这个源检索失败就抛异常,由搜歌用例按源记作失败,不拖垮其它源。
/// </summary>
public interface IOnlineSongSearch
{
    Task<IReadOnlyList<OnlineSong>> SearchAsync(MusicSource source, string keyword);
}
