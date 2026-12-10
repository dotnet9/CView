using CView.Infrastructure.Library;
using CView.Modules.Gallery.ViewModels;
using CView.Shell.ViewModels;

using SkiaSharp;

using Xunit;

namespace CView.Modules.Gallery.Tests;

/// <summary>
/// 原型对齐(CViewer.html):侧栏收藏/保险库入口、「全部照片」数量徽标、
/// 筛选芯片状态、保险库覆盖层与备份/校验管线。
/// 单测进程未装载本地化资源(Tr 回退原键),文案断言只看结构与数字。
/// </summary>
public sealed class GalleryModuleTests
{
    private static readonly ShellProduct Product = new(
        Id: "cviewer", Brand: "CViewer", WindowTitle: "本地优先的相册",
        WelcomeTagline: "本地优先的照片库", WelcomeOpenLabel: "打开图库",
        WelcomeCreateLabel: "新建图库", WelcomeHint: "打开一个照片文件夹。",
        WizardHeadline: "选能力", DefaultModule: "gallery",
        AlwaysModules: ["gallery"], OptionalModules: ["ai"], DefaultMcpPort: 17900);

    [Fact]
    public async Task Sidebar_ContainsFavoritesAndVaultActions_WithGalleryCount()
    {
        using var workspace = new TestLibrary();
        var vm = workspace.CreateVm();
        await vm.OpenLibraryAsync(workspace.PhotoRoot);

        Assert.Contains(vm.NavItems, i => i.Module == "action:sidebar-favorites");
        Assert.Contains(vm.NavItems, i => i.Module == "action:sidebar-vault");
        Assert.Contains(vm.NavItems, i => i.Module == "action:sidebar-trash");
        Assert.Contains(vm.NavItems, i => i.Module == "action:sidebar-albums");
        Assert.Equal("3", vm.NavItems.First(i => i.Module == "gallery").Count);
    }

    [Fact]
    public async Task FavoritesBrowse_ShowsOnlyFavorites_AndLightsChip()
    {
        using var workspace = new TestLibrary();
        var vm = workspace.CreateVm();
        await vm.OpenLibraryAsync(workspace.PhotoRoot);

        var firstId = vm.Session!.Store.GetVisibleAssets()[0].Id;
        vm.Session.Store.SetFavorite(firstId, true);

        await vm.SetFilterAsync(null, favorite: true, trash: false);

        var cells = vm.Rows.SelectMany(r => r.Cells).Where(c => c is not null).ToList();
        Assert.Single(cells);
        Assert.Equal(firstId, cells[0]!.Asset.Id);
        Assert.Equal("favorite", vm.ActiveFilterChip);

        // 回收站是特殊态:不点亮任何筛选芯片。
        await vm.SetFilterAsync(null, null, trash: true);
        Assert.Equal(string.Empty, vm.ActiveFilterChip);
    }

    [Fact]
    public async Task QuickFilterChips_TrackBaseFilterState()
    {
        using var workspace = new TestLibrary();
        var vm = workspace.CreateVm();
        await vm.OpenLibraryAsync(workspace.PhotoRoot);

        await vm.ApplyQuickFilterAsync("image");
        Assert.Equal("image", vm.ActiveFilterChip);

        await vm.ApplyQuickFilterAsync("favorite");
        Assert.Equal("favorite", vm.ActiveFilterChip);

        await vm.ApplyQuickFilterAsync("flag");
        Assert.Equal("flag", vm.ActiveFilterChip);

        await vm.ApplyQuickFilterAsync("all");
        Assert.Equal("all", vm.ActiveFilterChip);
    }

    [Fact]
    public async Task VaultOverlay_OpensCloses_AndRunsBackupVerify()
    {
        using var workspace = new TestLibrary();
        var vm = workspace.CreateVm();
        await vm.OpenLibraryAsync(workspace.PhotoRoot);

        Assert.True(vm.ShowPhotoGrid);
        vm.RunSidebarAction("sidebar-vault");
        Assert.True(vm.InVaultMode);
        Assert.False(vm.ShowPhotoGrid);

        var backupRoot = Path.Combine(workspace.Root, "backup");
        await vm.RunVaultBackupAsync(backupRoot);
        Assert.False(string.IsNullOrEmpty(vm.VaultReportText));
        Assert.True(Directory.GetFiles(backupRoot, "*", SearchOption.AllDirectories).Length >= 2);

        await vm.RunVaultVerifyAsync(backupRoot);
        Assert.False(string.IsNullOrEmpty(vm.VaultReportText));

        vm.CloseVault();
        Assert.False(vm.InVaultMode);
        Assert.True(vm.ShowPhotoGrid);
    }

    [Fact]
    public async Task AlbumsPage_ListsCovers_AndOpensAlbumFromCard()
    {
        using var workspace = new TestLibrary();
        var vm = workspace.CreateVm();
        await vm.OpenLibraryAsync(workspace.PhotoRoot);

        vm.NewAlbumName = "旅行";
        await vm.CreateAlbumAsync();
        vm.SelectAll();
        await vm.AddSelectedToAlbumAsync();

        await vm.OpenAlbumsAsync();
        Assert.True(vm.InAlbumsMode);
        Assert.False(vm.ShowPhotoGrid);
        Assert.True(vm.HasAlbumCards);
        var card = Assert.Single(vm.AlbumCards);
        Assert.Equal(3, card.Count);
        // 封面渲染依赖 Avalonia 调度器(Dispatcher.Post),在 Snaps 界面自检里验证。

        await vm.OpenAlbumFromCardAsync(card);
        Assert.False(vm.InAlbumsMode);
        Assert.True(vm.ShowPhotoGrid);
        Assert.Equal(card.Id, vm.SelectedAlbumId);
        var cells = vm.Rows.SelectMany(r => r.Cells).Where(c => c is not null).ToList();
        Assert.Equal(3, cells.Count);
    }

    [Fact]
    public async Task HealthSummary_AutoScans_AndBrowsesGroupFromCard()
    {
        using var workspace = new TestLibrary();
        var vm = workspace.CreateVm();
        await vm.OpenLibraryAsync(workspace.PhotoRoot);

        // 测试库两张照片内容相同 → 体检必有重复组。
        await vm.OpenHealthSummaryAsync();
        Assert.True(vm.InHealthSummary);
        Assert.False(vm.ShowPhotoGrid);
        Assert.Contains(vm.HealthGroups, g => g.Kind == "duplicate");

        var duplicate = vm.HealthGroups.First(g => g.Kind == "duplicate");
        await vm.BrowseHealthGroupAsync(duplicate);
        Assert.False(vm.InHealthSummary);
        Assert.True(vm.InHealthMode);

        vm.CloseHealthSummary();
    }

    [Fact]
    public async Task TrashPurge_DeletesFilesOnDisk_AndRemovesRows()
    {
        using var workspace = new TestLibrary();
        var vm = workspace.CreateVm();
        await vm.OpenLibraryAsync(workspace.PhotoRoot);

        var firstId = vm.Session!.Store.GetVisibleAssets()[0].Id;
        var file = Path.Combine(workspace.PhotoRoot, firstId);
        vm.Session.Store.MarkDeleted([firstId]);

        await vm.SetFilterAsync(null, null, trash: true);
        vm.SelectAll();
        await vm.PurgeSelectedAsync();

        Assert.Equal(0, vm.Session.Store.CountDeleted());
        Assert.False(File.Exists(file));
        Assert.Equal(2, vm.Session.Store.CountVisibleAssets());
        Assert.Equal(string.Empty, vm.ActiveFilterChip); // 回收站态不点亮筛选芯片
    }

    [Fact]
    public async Task ScenesPage_GroupsAnalyzedTags_WithCoverAsset()
    {
        using var workspace = new TestLibrary();
        var vm = workspace.CreateVm();
        await vm.OpenLibraryAsync(workspace.PhotoRoot);

        // 种两条同标签分析(≥2 张成组):场景页按标签聚组,组带代表封面资产。
        var ids = vm.Session!.Store.GetVisibleAssets().Select(a => a.Id).ToList();
        vm.Session.Store.SaveAnalysis(ids[0], [("海边", 0.9)]);
        vm.Session.Store.SaveAnalysis(ids[1], [("海边", 0.8)]);

        await vm.OpenScenesAsync();
        var group = Assert.Single(vm.SceneGroups);
        Assert.Equal("海边", group.Tag);
        Assert.Equal(2, group.Count);

        vm.CloseScenes();
        Assert.False(vm.InSceneMode);
    }

    [Fact]
    public async Task HeadTitle_TracksBrowseState()
    {
        using var workspace = new TestLibrary();
        var vm = workspace.CreateVm();
        await vm.OpenLibraryAsync(workspace.PhotoRoot);

        var galleryTitle = vm.HeadTitle;

        vm.RunSidebarAction("sidebar-vault");
        Assert.NotEqual(galleryTitle, vm.HeadTitle);

        vm.CloseVault();
        Assert.Equal(galleryTitle, vm.HeadTitle);

        // 回收站态标题切换(SetFilterAsync → RefreshFilterChip → UpdateHead)。
        await vm.SetFilterAsync(null, null, trash: true);
        Assert.NotEqual(galleryTitle, vm.HeadTitle);
        await vm.SetFilterAsync(null, null, trash: false);
        Assert.Equal(galleryTitle, vm.HeadTitle);
    }

    [Fact]
    public async Task ImportFolder_CopiesSupportedMedia_AndSkipsOthers()
    {
        using var workspace = new TestLibrary();
        var vm = workspace.CreateVm();
        await vm.OpenLibraryAsync(workspace.PhotoRoot);

        var source = Directory.CreateTempSubdirectory("cview-import-src");
        try
        {
            using (var bitmap = new SkiaSharp.SKBitmap(200, 150))
            {
                bitmap.Erase(new SkiaSharp.SKColor(12, 34, 56));
                using var image = SkiaSharp.SKImage.FromBitmap(bitmap);
                using var data = image.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 90);
                File.WriteAllBytes(Path.Combine(source.FullName, "new_photo.jpg"), data.ToArray());
            }

            File.WriteAllText(Path.Combine(source.FullName, "notes.txt"), "不是媒体");
            Directory.CreateDirectory(Path.Combine(source.FullName, "nested"));
            File.WriteAllText(Path.Combine(source.FullName, "nested", "song.mp3"), "不在支持列表");

            await vm.ImportFolderFromPickerAsync(source.FullName);

            Assert.Equal(4, vm.Session!.Store.CountVisibleAssets());
        }
        finally
        {
            try
            {
                source.Delete(recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    /// <summary>临时图库:两张真 JPEG + 数据目录;CreateVm 装配与 Snaps 同参。</summary>
    private sealed class TestLibrary : IDisposable
    {
        public string Root { get; } = Directory.CreateTempSubdirectory("cview-nav-tests").FullName;

        public string PhotoRoot => Path.Combine(Root, "photos");

        public TestLibrary()
        {
            Directory.CreateDirectory(PhotoRoot);
            WritePhoto("IMG_20240101_0001.jpg", new SKColor(34, 139, 124));
            // 字节级副本:体检查重(SHA-256)端到端要用。
            File.Copy(Path.Combine(PhotoRoot, "IMG_20240101_0001.jpg"),
                Path.Combine(PhotoRoot, "IMG_20240101_0001_dup.jpg"), overwrite: true);
            WritePhoto("IMG_20240101_0002.jpg", new SKColor(217, 173, 84));
        }

        public GalleryAppViewModel CreateVm() => new(
            Product,
            new LibrarySessionFactory(Path.Combine(Root, "data")),
            () => throw new NotSupportedException("测试流程不触达播放器"),
            new CView.Infrastructure.Platform.SettingsStore(Path.Combine(Root, "data", "settings.cviewer.json")));

        private void WritePhoto(string name, SKColor color)
        {
            using var bitmap = new SKBitmap(320, 240);
            bitmap.Erase(color);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90);
            File.WriteAllBytes(Path.Combine(PhotoRoot, name), data.ToArray());
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (IOException)
            {
                // 临时目录被占用时留给系统清理,不让清理失败炸测试。
            }
        }
    }
}
