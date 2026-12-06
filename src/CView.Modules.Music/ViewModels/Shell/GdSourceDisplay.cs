namespace CView.Modules.Music.ViewModels.Shell;

/// <summary>标题栏「曲库源」下拉的显示项:Id = GD 请求参数(绑 Search.GdSource),Title = 解码后的显示名。</summary>
public sealed class GdSourceDisplay
{
    public GdSourceDisplay(string id, string title)
    {
        Id = id;
        Title = title;
    }

    public string Id { get; }

    public string Title { get; }

    /// <summary>下拉框文本兜底(列表走 ItemTemplate 绑 Title)。</summary>
    public override string ToString() => Title;
}
