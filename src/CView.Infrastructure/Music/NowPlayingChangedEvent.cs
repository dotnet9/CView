using CodeWF.Toolkit.EventBus;

namespace CView.Infrastructure.Music;

/// <summary>
/// 当前播放条目变化事件(进程内广播):换歌、队列游标移动、收编会话时由播放中心发布。
/// 消费方:曲库行高亮联动(音乐模块)、宿主窗口标题跟播(QQ 音乐任务栏形态)——
/// 双方都只依赖本事件,不互相引用。继承总线的 Command 基类(纯委托订阅,无反射)。
/// </summary>
public sealed class NowPlayingChangedEvent : Command
{
    public NowPlayingChangedEvent(string? title, string? artist, string kind)
    {
        Title = title;
        Artist = artist;
        Kind = kind;
    }

    /// <summary>当前曲目名(无会话为 null)。</summary>
    public string? Title { get; }

    /// <summary>当前歌手(未知为 null)。</summary>
    public string? Artist { get; }

    /// <summary>条目类型(local/online/station,NowPlayingKinds 稳定键)。</summary>
    public string Kind { get; }
}
