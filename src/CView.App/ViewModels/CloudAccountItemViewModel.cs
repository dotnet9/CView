using CView.Infrastructure.Cloud;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CView.App.ViewModels;

/// <summary>网盘账号列表条目:包一层便于列表高亮当前选中(IsCurrent)。</summary>
public sealed partial class CloudAccountItemViewModel(CloudAccount account) : ObservableObject
{
    public CloudAccount Account { get; } = account;

    public string Id => Account.Id;

    public string Name => Account.Name;

    public string BaseUrl => Account.BaseUrl;

    /// <summary>协议徽标:webdav / smb / aliyun。</summary>
    public string Kind => CView.Infrastructure.Cloud.CloudEndpoint.KindOf(Account.BaseUrl);

    [ObservableProperty]
    public partial bool IsCurrent { get; set; }
}
