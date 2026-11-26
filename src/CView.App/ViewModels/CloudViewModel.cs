using System.Collections.ObjectModel;
using CView.Content.Cloud;
using CView.Infrastructure.Cloud;
using CView.Playback.Engine;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CView.App.ViewModels;

/// <summary>面包屑一条。</summary>
public sealed record CloudCrumb(string Name, string Path);

/// <summary>网络存储面板:WebDAV 账号管理 + 目录树浏览;视频文件下载到图库缓存后播放。</summary>
public partial class CloudViewModel : ObservableObject
{
    private readonly CloudDatabase _db;
    private readonly string _cacheDir;
    private WebDavClient? _client;

    public CloudViewModel(CloudDatabase database, string cacheDir,
        Func<VideoPlayerSession> playerFactory)
    {
        _db = database;
        _cacheDir = cacheDir;
        PlayerFactory = playerFactory;
        ReloadAccounts();
    }

    public Func<VideoPlayerSession> PlayerFactory { get; }

    public ObservableCollection<CloudAccount> Accounts { get; } = new();

    public ObservableCollection<WebDavEntry> Entries { get; } = new();

    public ObservableCollection<CloudCrumb> Breadcrumbs { get; } = new();

    [ObservableProperty]
    public partial CloudAccount? SelectedAccount { get; set; }

    [ObservableProperty]
    public partial string NewName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NewUrl { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NewUser { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NewPass { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CurrentPath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StatusLine { get; set; } = "添加 WebDAV 账号开始(坚果云/Alist/群晖等)。";

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    /// <summary>视频文件请求播放(已下载到本地缓存);由视图转成播放会话。</summary>
    public event EventHandler<(string Title, string LocalFile)>? PlayRequested;

    partial void OnSelectedAccountChanged(CloudAccount? value)
    {
        _client?.Dispose();
        _client = null;
        Entries.Clear();
        Breadcrumbs.Clear();
        if (value is null)
        {
            return;
        }

        _client = new WebDavClient(value.BaseUrl, value.UserName, value.Password);
        CurrentPath = string.Empty;
        Breadcrumbs.Add(new CloudCrumb(value.Name, string.Empty));
        _ = OpenPathAsync(string.Empty);
    }

    /// <summary>测试连接:对根路径做一次 PROPFIND(连接失败给出可读原因)。</summary>
    [RelayCommand]
    private async Task TestConnectAsync()
    {
        if (string.IsNullOrWhiteSpace(NewUrl))
        {
            StatusLine = "先填服务器地址(https://dav.example.com/dav/)。";
            return;
        }

        IsBusy = true;
        StatusLine = "测试连接中…";
        try
        {
            using var probe = new WebDavClient(NewUrl, NewUser, NewPass);
            await probe.ListAsync(string.Empty);
            StatusLine = "连接成功,可以保存。";
        }
        catch (Exception ex)
        {
            StatusLine = $"连接失败:{ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void SaveAccount()
    {
        if (string.IsNullOrWhiteSpace(NewName) || string.IsNullOrWhiteSpace(NewUrl))
        {
            StatusLine = "名称与地址必填。";
            return;
        }

        if (SelectedAccount is { } editing)
        {
            _db.UpdateAccount(editing.Id, NewName.Trim(), NewUrl.Trim(), NewUser.Trim(), NewPass);
            StatusLine = $"已更新「{NewName}」";
        }
        else
        {
            _db.AddAccount(NewName.Trim(), NewUrl.Trim(), NewUser.Trim(), NewPass);
            StatusLine = $"已添加「{NewName}」";
        }

        ReloadAccounts();
    }

    [RelayCommand]
    private void DeleteAccount()
    {
        if (SelectedAccount is null)
        {
            return;
        }

        _db.DeleteAccount(SelectedAccount.Id);
        StatusLine = "已删除账号。";
        ReloadAccounts();
    }

    /// <summary>开始编辑选中账号(密码留空表示不改)。</summary>
    [RelayCommand]
    private void EditAccount()
    {
        if (SelectedAccount is not { } account)
        {
            return;
        }

        NewName = account.Name;
        NewUrl = account.BaseUrl;
        NewUser = account.UserName;
        NewPass = string.Empty;
    }

    /// <summary>进入目录 / 播放文件。</summary>
    public async Task OpenEntryAsync(WebDavEntry entry)
    {
        if (entry.IsDirectory)
        {
            await OpenPathAsync(NormalizePath(entry.Href));
            return;
        }

        if (!IsVideoFile(entry.DisplayName))
        {
            StatusLine = $"「{entry.DisplayName}」不是视频,暂不支持在线预览。";
            return;
        }

        if (_client is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            Directory.CreateDirectory(_cacheDir);
            var target = Path.Combine(_cacheDir, entry.DisplayName);
            StatusLine = $"缓存中:{entry.DisplayName}({entry.Size / 1024 / 1024} MB)…";
            await _client.DownloadAsync(entry.Href, target);
            StatusLine = $"已缓存 {entry.DisplayName},起播。";
            PlayRequested?.Invoke(this, (entry.DisplayName, target));
        }
        catch (Exception ex)
        {
            StatusLine = $"下载失败:{ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task OpenBreadcrumbAsync(object? parameter)
    {
        if (parameter is CloudCrumb crumb)
        {
            await OpenPathAsync(crumb.Path);
        }
    }

    [RelayCommand]
    private Task GoUpAsync()
    {
        var path = CurrentPath.TrimEnd('/');
        var index = path.LastIndexOf('/');
        var parent = index <= 0 ? string.Empty : path[..index];
        return OpenPathAsync(parent);
    }

    [RelayCommand]
    private Task RefreshAsync() => OpenPathAsync(CurrentPath);

    /// <summary>列目录并回填面包屑。</summary>
    private async Task OpenPathAsync(string path)
    {
        if (_client is null || SelectedAccount is null)
        {
            return;
        }

        IsBusy = true;
        StatusLine = $"打开 {SelectedAccount.Name}/{path} …";
        try
        {
            var entries = await _client.ListAsync(path);
            Entries.Clear();
            foreach (var entry in entries
                         .OrderByDescending(e => e.IsDirectory)
                         .ThenBy(e => e.DisplayName, StringComparer.CurrentCulture))
            {
                Entries.Add(entry);
            }

            CurrentPath = path;
            RebuildBreadcrumbs(path);
            var dirs = entries.Count(e => e.IsDirectory);
            StatusLine = $"{entries.Count} 项({dirs} 个文件夹)";
        }
        catch (Exception ex)
        {
            StatusLine = $"列目录失败:{ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void RebuildBreadcrumbs(string path)
    {
        Breadcrumbs.Clear();
        Breadcrumbs.Add(new CloudCrumb(SelectedAccount!.Name, string.Empty));
        var accumulated = string.Empty;
        foreach (var segment in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            accumulated += segment + "/";
            Breadcrumbs.Add(new CloudCrumb(segment, accumulated));
        }
    }

    private void ReloadAccounts()
    {
        Accounts.Clear();
        foreach (var account in _db.GetAccounts())
        {
            Accounts.Add(account);
        }

        SelectedAccount = Accounts.FirstOrDefault();
    }

    /// <summary>PROPFIND 返回的 href 已带尾斜杠;统一成「段/段/」形态。</summary>
    private static string NormalizePath(string href)
    {
        var prefix = "http";
        var index = href.IndexOf("://", StringComparison.Ordinal);
        if (index >= 0)
        {
            // 去掉协议与主机,只留路径。
            var pathStart = href.IndexOf('/', index + 3);
            href = pathStart < 0 ? string.Empty : href[pathStart..];
            prefix = string.Empty;
        }

        return Uri.UnescapeDataString(href).TrimStart('/');
    }

    private static bool IsVideoFile(string name)
    {
        var extension = Path.GetExtension(name).ToLowerInvariant();
        return extension is ".mp4" or ".mkv" or ".avi" or ".mov" or ".m4v" or ".webm" or ".wmv" or ".ts";
    }
}
