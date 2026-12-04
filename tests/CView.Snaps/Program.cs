using System.Text;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia;
using CView.Infrastructure.Data;
using CView.Infrastructure.Intelligence;
using CView.Infrastructure.Library;
using CView.Infrastructure.Platform;
using CView.Modules.Gallery.ViewModels;
using CView.Modules.Gallery.Views;
using CView.Modules.Music.ViewModels.Pages;
using CView.Modules.Music.ViewModels.Rows.Cards;
using CView.Modules.Music.ViewModels.Rows;
using CView.Modules.Music.ViewModels.Shell;
using CView.Modules.Music.ViewModels;
using CView.Modules.Music.Views;
using CView.Modules.Video.ViewModels;
using CView.Modules.Video.Views;
using CView.Playback.Engine;
using CView.Shell.ViewModels;
using CView.Shell.ViewModels.Ai;
using CView.Shell.Views;
using CView.Shell;
using CView.Snaps;
using CView.Snaps.Music;
using CodeWF.Toolkit.EventBus;
using SkiaSharp;

// 界面快照:无头渲染各视图为 PNG,并做布局自检——
// 越界(被窗口边缘切掉)/挤压(容器装不下)/无模板(Arc 未覆盖的控件,渲染为空白)。
// 用法:dotnet run --project tests/CView.Snaps -- [输出目录]
var outDir = args.FirstOrDefault(a => !a.StartsWith("--"))
    ?? Path.Combine(Path.GetTempPath(), "cview-snaps");
Directory.CreateDirectory(outDir);

// 注意:必须直接调 ConfigureApp(builder),不能 builder.With(ConfigureApp)——
// Avalonia 的 With(Action<AppBuilder>) 会丢掉 UseArc 在 AfterSetup 里注册的安装回调,
// 实测两者分别得到 2123 个设计令牌与 0 个令牌(控件全部裸奔)。
var appBuilder = AppBuilder.Configure<SnapsApp>()
    .UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
ShellProgram.ConfigureApp(appBuilder);
appBuilder.SetupWithoutStarting();

var exitCode = 0;
var interactionFailures = 0;
using var done = new CancellationTokenSource();
Dispatcher.UIThread.Post(async () =>
{
    try
    {
        interactionFailures = await SnapAllAsync(outDir);
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine(ex);
        exitCode = 1;
    }
    finally
    {
        done.Cancel();
    }
});
Dispatcher.UIThread.MainLoop(done.Token);
if (interactionFailures > 0)
{
    Console.WriteLine($"CView.Snaps:点击自动化 {interactionFailures} 项失败");
    exitCode = 1;
}
return exitCode;

static async Task<int> SnapAllAsync(string outDir)
{
    var root = Path.Combine(Path.GetTempPath(), "cview-snaps-lib");
    if (Directory.Exists(root))
    {
        Directory.Delete(root, recursive: true);
    }

    var photoRoot = Path.Combine(root, "photos");
    var dataRoot = Path.Combine(root, "data");
    Directory.CreateDirectory(photoRoot);

    var photos = GeneratePhotos(photoRoot);
    // 造一对字节级重复(M39d 查重端到端用):与第一张同字节的副本。
    File.Copy(photos[0], Path.Combine(photoRoot, "IMG_20230312_0000_dup.jpg"), overwrite: true);
    var movies = Path.Combine(root, "movies");
    GenerateMovies(movies);
    var musicDir = Path.Combine(root, "music");
    Directory.CreateDirectory(musicDir);

    var galleryVm = new GalleryAppViewModel(SnapsProducts.CViewer,
        new LibrarySessionFactory(dataRoot), () => VideoPlayerSession.CreateShared(),
        new SettingsStore(Path.Combine(dataRoot, "settings.cviewer.json")));
    await galleryVm.OpenLibraryAsync(photoRoot);

    // 造一批相簿/智能相簿,让芯片条有足够的条数暴露换行问题。
    foreach (var name in new[] { "旅行", "家庭", "2023 夏天", "宠物", "风景", "朋友聚会", "工作中", "孩子成长" })
    {
        galleryVm.NewAlbumName = name;
        await galleryVm.CreateAlbumAsync();
    }

    await galleryVm.OpenAlbumAsync(null);
    galleryVm.NewSmartAlbumName = "全部收藏";
    await galleryVm.SaveSmartAlbumCommand.ExecuteAsync(null);

    var videoVm = new VideoAppViewModel(SnapsProducts.CVideo,
        new LibrarySessionFactory(dataRoot), () => VideoPlayerSession.CreateShared(),
        new SettingsStore(Path.Combine(dataRoot, "settings.cvideo.json")));
    await videoVm.OpenLibraryAsync(movies);
    SeedTv(videoVm.TV!, photoRoot);
    // 种子落在开库之后:装载时的自动选中已错过,显式重载一次让 SelectedPlaylist 落首位(否则频道墙永空)。
    videoVm.TvModule?.ReloadPlaylists();

    // 音乐库:生成几首 WAV,开库首扫自动入库。
    var musicRoot = Path.Combine(root, "music");
    Directory.CreateDirectory(musicRoot);
    GenerateMusic(musicRoot);
    var musicVm = new MusicAppViewModel(SnapsProducts.CMusic,
        new LibrarySessionFactory(dataRoot), () => VideoPlayerSession.CreateShared(),
        new SettingsStore(Path.Combine(dataRoot, "settings.cmusic.json")), new EventBus());
    await musicVm.OpenLibraryAsync(musicRoot);

    var report = new StringBuilder();
    var clippedTotal = 0;

    var galleryWindow = SnapsWindow.Create(galleryVm, "cviewer");
    galleryWindow.Show();
    var videoWindow = SnapsWindow.Create(videoVm, "cvideo");
    var musicWindow = SnapsWindow.Create(musicVm, "cmusic");
    await Task.Delay(2500);

    foreach (var (width, height) in new[] { (1360, 860), (1100, 700) })
    {
        foreach (var module in new[] { "gallery", "ai", "settings" })
        {
            await galleryVm.NavigateToAsync(module);
            await SnapTasks.SettleAsync();
            if (module == "ai")
            {
                // 快照前原地种两条示例对话(幂等),让 AI 快照覆盖助手版式。
                var ai = galleryVm.AiModule!;
                ai.Messages.Clear();
                ai.Messages.Add(AiChatItemViewModel.User("把去年的截图整理成相簿"));
                ai.Messages.Add(AiChatItemViewModel.Assistant(
                    "好的,我来处理。先按时间筛选,再建「去年截图」相簿并加入。",
                    toolLines: ["search_photos(query=截图, 去年) → 12 张", "create_album(name=去年截图) → ok"],
                    steps: 2, seconds: 4.6));
                await SnapTasks.SettleAsync();
            }

            clippedTotal += await SnapTasks.SnapAsync(galleryWindow, $"cviewer-{module}-{width}x{height}", outDir, width, height, report);
        }

        galleryWindow.Hide();
        videoWindow.Show();
        await Task.Delay(800);
        foreach (var module in new[] { "cinema", "netcinema", "resources", "tv", "ai", "settings" })
        {
            await videoVm.NavigateToAsync(module);
            await SnapTasks.SettleAsync();
            clippedTotal += await SnapTasks.SnapAsync(videoWindow, $"cvideo-{module}-{width}x{height}", outDir, width, height, report);
        }

        videoWindow.Hide();
        // 卡带窗口按产品主题出图(珊瑚种子 + 原型令牌预设 + 默认深色);出这块作用域整体还原拾光主题。
        using (new ProductThemeScope())
        {
            musicWindow.Show();
            await Task.Delay(800);
            foreach (var module in new[] { "music", "ai", "settings" })
            {
                await musicVm.NavigateToAsync(module);
                await SnapTasks.SettleAsync();
                clippedTotal += await SnapTasks.SnapAsync(musicWindow, $"cmusic-{module}-{width}x{height}", outDir, width, height, report);
            }
        }
    }

    await galleryVm.NavigateToAsync("gallery");
    await SnapTasks.SettleAsync();
    await galleryVm.OpenPeopleAsync();
    await SnapTasks.SettleAsync();
    clippedTotal += await SnapTasks.SnapAsync(galleryWindow, "gallery-people-1360x860", outDir, 1360, 860, report);
    galleryVm.ExitPeople();
    await galleryVm.OpenScenesAsync();
    await SnapTasks.SettleAsync();
    clippedTotal += await SnapTasks.SnapAsync(galleryWindow, "gallery-scenes-1360x860", outDir, 1360, 860, report);
    galleryVm.CloseScenes();

    // 深色外观各来一张主视图。
    // 注意:外观切换必须走 ArcThemeManager(ThemeSwitcher 的正路)——直接设 Application 的
    // RequestedThemeVariant 只会翻 x:ThemeDictionaries 字典,Arc 令牌不会重算,两半各亮各的。
    TKCode.Arc.ArcThemeManager.Current.Apply(t => t.Appearance(TKCode.Arc.ArcAppearance.Dark));    await SnapTasks.SettleAsync();
    foreach (var module in new[] { "gallery" })
    {
        await galleryVm.NavigateToAsync(module);
        await SnapTasks.SettleAsync();
        clippedTotal += await SnapTasks.SnapAsync(galleryWindow, $"{module}-dark-1360x860", outDir, 1360, 860, report);
    }

    galleryWindow.Hide();
    videoWindow.Show();
    await Task.Delay(800);
    foreach (var module in new[] { "cinema", "netcinema", "tv" })
    {
        await videoVm.NavigateToAsync(module);
        await SnapTasks.SettleAsync();
        clippedTotal += await SnapTasks.SnapAsync(videoWindow, $"cvideo-{module}-dark-1360x860", outDir, 1360, 860, report);
    }

    videoWindow.Hide();
    // 卡带默认就是深色(上面的 cmusic-* 快照),这里补它的浅色态。
    using (new ProductThemeScope(TKCode.Arc.ArcAppearance.Light))
    {
        musicWindow.Show();
        await Task.Delay(800);
        await musicVm.NavigateToAsync("music");
        await SnapTasks.SettleAsync();
        clippedTotal += await SnapTasks.SnapAsync(musicWindow, "cmusic-music-light-1360x860", outDir, 1360, 860, report);
    }

    TKCode.Arc.ArcThemeManager.Current.Apply(t => t.Appearance(TKCode.Arc.ArcAppearance.Light));
    await SnapTasks.SettleAsync();

    // 设置页暗色态:本地语言模型与 MCP 卡片的暗色可读性。
    await galleryVm.NavigateToAsync("settings");
    await SnapTasks.SettleAsync();
    TKCode.Arc.ArcThemeManager.Current.Apply(t => t.Appearance(TKCode.Arc.ArcAppearance.Dark));
    await SnapTasks.SettleAsync();
    clippedTotal += await SnapTasks.SnapAsync(galleryWindow, "settings-dark-1360x860", outDir, 1360, 860, report);
    TKCode.Arc.ArcThemeManager.Current.Apply(t => t.Appearance(TKCode.Arc.ArcAppearance.Light));
    await SnapTasks.SettleAsync();

    // —— UI 自动化点击:电视频道卡单击即播(无头鼠标事件走真实输入管线) ——
    var clickFailures = 0;
    videoWindow.Show();
    await Task.Delay(800);
    await videoVm.NavigateToAsync("tv");
    await SnapTasks.SettleAsync();
    // 频道卡异步装载(主题切换后首帧尤其慢):轮询至多 3s,找不到才算失败。
    TVChannelCardView? tvCard = null;
    for (var waited = 0; waited < 3000; waited += 200)
    {
        tvCard = videoWindow.GetVisualDescendants().OfType<TVChannelCardView>().FirstOrDefault();
        if (tvCard is not null)
        {
            break;
        }

        await Task.Delay(200);
    }
    var tvView = videoWindow.GetVisualDescendants().OfType<TVView>().FirstOrDefault();
    report.AppendLine($"## tv-diag: tvView={tvView is not null}, dc={tvView?.DataContext?.GetType().Name ?? "null"}, cards={videoWindow.GetVisualDescendants().OfType<TVChannelCardView>().Count()}");
    if (tvCard is null)
    {
        clickFailures++;
        report.AppendLine("## tv-click: 电视墙里找不到频道卡");
    }
    else
    {
        var matrix = tvCard.TransformToVisual(videoWindow) ?? Avalonia.Matrix.Identity;
        var clickPoint = new Point(tvCard.Bounds.Width / 2, tvCard.Bounds.Height / 2).Transform(matrix);
        videoWindow.MouseMove(clickPoint);
        videoWindow.MouseDown(clickPoint, MouseButton.Left);
        videoWindow.MouseUp(clickPoint, MouseButton.Left);
        await SnapTasks.SettleAsync();
        var tv = videoVm.TvModule!;
        var clickedName = tv.SelectedItem?.Name ?? string.Empty;
        var playOk = tv.IsPlaying && tv.PlayingTitle == clickedName;
        if (!playOk)
        {
            clickFailures++;
        }

        report.AppendLine(playOk
            ? $"## tv-click: 单击即播 ✓ ({clickedName})"
            : $"## tv-click: 单击后未进入播放态(selected={clickedName}, playing={tv.IsPlaying})");
    }

    await SnapTasks.SettleAsync();

    // —— 交互自动化:音乐(真实点击芯片/播放/下一首,VM 状态断言)——场景本体在 MusicScenario ——
    videoWindow.Hide();
    int musicFailures;
    using (new ProductThemeScope())
    {
        musicWindow.Show();
        await Task.Delay(800);
        await musicVm.NavigateToAsync("music");
        await SnapTasks.SettleAsync();

        var musicScenario = new SnapContext(musicWindow, report, outDir);
        musicFailures = await MusicScenario.RunAsync(musicScenario, musicVm, musicRoot);
        clippedTotal += musicScenario.Clipped;
    }

    // —— 交互自动化:图库(搜索筛选/回收站往返,走真实命令管线) ——
    var galleryFailures = 0;
    musicWindow.Hide();
    galleryWindow.Show();
    await Task.Delay(800);

    void GalleryCheck(bool ok, string name)
    {
        if (!ok)
        {
            galleryFailures++;
        }

        report.AppendLine(ok ? $"## gallery-ui: {name} ✓" : $"## gallery-ui: {name} ✗");
    }

    galleryVm.Keyword = "0";
    await galleryVm.ApplyFiltersCommand.ExecuteAsync(null);
    var filtered = galleryVm.Rows.SelectMany(r => r.Cells).Count(c => c is not null);
    GalleryCheck(filtered > 0, $"关键词筛选命中 {filtered} 张");

    galleryVm.Keyword = string.Empty;
    await galleryVm.ApplyFiltersCommand.ExecuteAsync(null);
    galleryVm.SelectAll();
    var selected = galleryVm.Rows.SelectMany(r => r.Cells).Count(c => c?.IsSelected == true);
    GalleryCheck(selected == filtered, $"Ctrl+A 全选 {selected} 张");

    await galleryVm.DeleteSelectedAsync();
    GalleryCheck(galleryVm.StatusLine.Contains("回收站"), "删除进回收站");
    await galleryVm.SetFilterAsync(null, null, trash: true);
    galleryVm.SelectAll();
    await galleryVm.RestoreSelectedAsync();
    // 恢复成功后 Reload 会把状态行刷成「当前 回收站 0 张」(清空即成功信号)。
    var restored = galleryVm.StatusLine.Contains("已恢复") || galleryVm.StatusLine.Contains("回收站 0 张");
    GalleryCheck(restored, $"回收站恢复(status={galleryVm.StatusLine})");
    await galleryVm.SetFilterAsync(null, null, trash: false);

    // —— 语言切换端到端:VM 标签与导航即时重译,切回恢复 ——
    await galleryVm.ApplyLanguage("en-US");
    var navEn = galleryVm.NavItems.FirstOrDefault(i => i.Module == "gallery")?.Label;
    var sortEn = galleryVm.SortLabel;
    var filterEn = galleryVm.FilterLabel;
    GalleryCheck(navEn == "Gallery" && sortEn == "Sort: captured ↓" && filterEn == "Filter: all",
        $"语言切换 en-US(nav={navEn}, sort={sortEn}, filter={filterEn})");
    await galleryVm.ApplyLanguage("zh-CN");
    var navZh = galleryVm.NavItems.FirstOrDefault(i => i.Module == "gallery")?.Label;
    GalleryCheck(navZh == "图库" && galleryVm.SortLabel == "排序:拍摄时间 ↓",
        $"切回 zh-CN(nav={navZh}, sort={galleryVm.SortLabel})");

    // —— 查重保留建议端到端(M39d):体检 → 重复组 → 一键保留推荐 → 撤销找回 ——
    await galleryVm.RunHealthScanCommand.ExecuteAsync(null);
    var duplicateGroup = galleryVm.HealthGroups.FirstOrDefault(g => g.Kind == "duplicate");
    GalleryCheck(duplicateGroup is { KeepId: not null },
        $"体检发现重复组且带保留建议(组={duplicateGroup?.Title ?? "无"})");
    if (duplicateGroup is { KeepId: not null })
    {
        var beforeCount = galleryVm.Session!.Store.CountVisibleAssets();
        await galleryVm.OpenHealthGroupAsync(duplicateGroup);
        GalleryCheck(galleryVm.CanKeepHealthRecommended, "重复组进入浏览且可一键保留");
        await galleryVm.KeepHealthRecommendedCommand.ExecuteAsync(null);
        var afterCount = galleryVm.Session!.Store.CountVisibleAssets();
        GalleryCheck(afterCount == beforeCount - 1, $"保留推荐删冗余(副本 {beforeCount}→{afterCount})");
        GalleryCheck(galleryVm.CanUndo, "保留推荐入撤销栈");
        await galleryVm.UndoCommand.ExecuteAsync(null);
        GalleryCheck(galleryVm.Session!.Store.CountVisibleAssets() == beforeCount, "撤销找回冗余副本");
        await galleryVm.OpenHealthGroupAsync(null); // 退出体检浏览回常规视图
    }

    // —— 隐藏资产端到端(M39e):选 1 张 → 隐藏 → 已隐藏筛选找回 → 取消隐藏 → 撤销链 ——
    var firstCell = galleryVm.Rows.SelectMany(r => r.Cells).FirstOrDefault(c => c is not null);
    if (firstCell is not null)
    {
        firstCell.IsSelected = true;
        var beforeHide = galleryVm.Session!.Store.CountVisibleAssets();
        await galleryVm.HideSelectedAsync();
        GalleryCheck(galleryVm.Session!.Store.CountVisibleAssets() == beforeHide - 1,
            $"隐藏所选退出默认浏览({beforeHide}→{galleryVm.Session!.Store.CountVisibleAssets()})");

        await galleryVm.SetFilterAsync(null, null, trash: false, hidden: true);
        GalleryCheck(galleryVm.IsHiddenMode && galleryVm.Session!.Store.QueryPage(
                new CView.Infrastructure.Data.AssetQuery(0, 500, Hidden: true)).Count == 1,
            "已隐藏筛选可见隐藏张");
        // 隐藏命令清了选中;在隐藏视图里重新选中有隐藏张再取消隐藏。
        var hiddenCell = galleryVm.Rows.SelectMany(r => r.Cells).FirstOrDefault(c => c is not null);
        if (hiddenCell is not null)
        {
            hiddenCell.IsSelected = true;
        }

        await galleryVm.UnhideSelectedAsync();
        GalleryCheck(galleryVm.Session!.Store.CountVisibleAssets() == beforeHide, "取消隐藏恢复默认可见");
        await galleryVm.SetFilterAsync(null, null, trash: false);
    }

    // —— 时间轴端到端(M39f):年层 → 月层 → 日层 → 点日进入当天浏览 ——
    await galleryVm.EnterTimelineCommand.ExecuteAsync(null);
    GalleryCheck(galleryVm.IsTimelineMode && galleryVm.TimelineCards.Count == 2,
        $"时间轴年层卡片({galleryVm.TimelineCards.Count} 年)");
    var year2024 = galleryVm.TimelineCards.FirstOrDefault(c => c.Key == "2024");
    if (year2024 is not null)
    {
        await galleryVm.OpenTimelineCardAsync(year2024.TapKey);
        GalleryCheck(galleryVm.TimelineYear == "2024" && galleryVm.TimelineCards.Count >= 1,
            $"2024 年月层卡片({galleryVm.TimelineCards.Count} 月)");
        var firstMonth = galleryVm.TimelineCards.FirstOrDefault();
        if (firstMonth is not null)
        {
            await galleryVm.OpenTimelineCardAsync(firstMonth.TapKey);
            GalleryCheck(galleryVm.TimelineMonth is not null && galleryVm.TimelineCards.Count >= 1,
                $"月层日卡({galleryVm.TimelineCards.Count} 天)");
            var firstDay = galleryVm.TimelineCards.FirstOrDefault();
            if (firstDay is not null)
            {
                var dayCount = firstDay.Count;
                await galleryVm.OpenTimelineCardAsync(firstDay.TapKey);
                var dayStored = galleryVm.Session!.Store.QueryPage(
                    new CView.Infrastructure.Data.AssetQuery(0, 500, Day: firstDay.Key)).Count;
                GalleryCheck(!galleryVm.IsTimelineMode && dayStored == dayCount,
                    $"点日进入当天浏览({firstDay.Key} 库存 {dayStored} 张)");
            }
        }
    }
    await galleryVm.CloseTimelineCommand.ExecuteAsync(null);

    // —— 自然语言日期搜索(M40):「2024」转时间筛选;非日期回落关键词;清空回全量 ——
    await galleryVm.RouteSearchAsync("2024");
    var dateParsed = CView.Core.Media.SearchDateParser.TryParse("2024",
        DateTimeOffset.Now, out var range2024);
    var expected2024 = dateParsed
        ? galleryVm.Session!.Store.QueryPage(
            new CView.Infrastructure.Data.AssetQuery(0, 500,
                CapturedFrom: range2024.FromUnix, CapturedTo: range2024.ToUnix)).Count
        : 0;
    GalleryCheck(dateParsed && expected2024 > 0 && galleryVm.FilterLabel.Contains("2024"),
        $"日期搜索转时间筛选(2024 年库存 {expected2024} 张)");
    await galleryVm.RouteSearchAsync("海边拉");
    await galleryVm.RouteSearchAsync(string.Empty);
    GalleryCheck(galleryVm.Session!.Store.CountVisibleAssets() == 85, "清空搜索回全量(85)");

    // —— 交互自动化:影视(设置页保存真实落盘) ——
    var videoFailures = 0;
    galleryWindow.Hide();
    videoWindow.Show();
    await Task.Delay(800);
    await videoVm.NavigateToAsync("settings");
    await SnapTasks.SettleAsync();
    var saveButton = HeadlessClick.ArcButtonWithText(videoWindow, "保存设置");
    if (saveButton is null)
    {
        videoFailures++;
        report.AppendLine("## video-ui: 找不到保存按钮 ✗");
    }
    else
    {
        await HeadlessClick.ClickAsync(videoWindow, saveButton);
        var settingsFile = Path.Combine(dataRoot, "settings.cvideo.json");
        var saved = File.Exists(settingsFile);
        if (!saved)
        {
            videoFailures++;
        }

        report.AppendLine(saved ? "## video-ui: 保存设置落盘 ✓" : "## video-ui: 保存设置未落盘 ✗");
    }

    var viewerFailures = 0;
    var interactionTotal = musicFailures + galleryFailures + videoFailures + viewerFailures;

    // 独立窗口:欢迎页、查看器、编辑器、MCP 写操作确认弹窗。
    var welcome = new WelcomeWindow { DataContext = galleryVm };
    welcome.Show();
    await SnapTasks.SettleAsync();
    clippedTotal += await SnapTasks.SnapAsync(welcome, "welcome-1360x860", outDir, 1360, 860, report);
    clippedTotal += await SnapTasks.SnapAsync(welcome, "welcome-980x680", outDir, 980, 680, report);
    welcome.Close();

    var viewerVm = new ViewerViewModel(galleryVm.Session!, 0);
    var viewer = new ViewerWindow(viewerVm);
    viewer.Show();
    await SnapTasks.SettleAsync();
    clippedTotal += await SnapTasks.SnapAsync(viewer, "viewer-1360x860", outDir, 1360, 860, report);

    // —— 交互自动化:查看器信息面板(ℹ 开关 / 评分与收藏就地写库) ——

    void ViewerCheck(bool ok, string name)
    {
        if (!ok)
        {
            viewerFailures++;
        }

        report.AppendLine(ok ? $"## viewer-ui: {name} ✓" : $"## viewer-ui: {name} ✗");
    }

    async Task ClickInViewer(Visual control)
    {
        var m = control.TransformToVisual(viewer) ?? Matrix.Identity;
        var c = new Point(control.Bounds.Width / 2, control.Bounds.Height / 2).Transform(m);
        viewer.MouseMove(c);
        viewer.MouseDown(c, MouseButton.Left);
        viewer.MouseUp(c, MouseButton.Left);
        await SnapTasks.SettleAsync();
    }

    var infoButton = viewer.GetVisualDescendants().OfType<TKCode.Arc.Button>()
        .FirstOrDefault(b => b.Command == viewerVm.ToggleInfoCommand && b.IsEffectivelyVisible);
    if (infoButton is not null)
    {
        await ClickInViewer(infoButton);
    }

    var infoPanel = viewer.GetVisualDescendants().OfType<Border>()
        .FirstOrDefault(b => (string?)b.Tag == "InfoPanel");
    ViewerCheck(viewerVm.IsInfoOpen && infoPanel is { IsEffectivelyVisible: true }, "信息面板 ℹ 开关展开");
    ViewerCheck(!string.IsNullOrEmpty(viewerVm.InfoDimensions) && !string.IsNullOrEmpty(viewerVm.InfoFileSize),
        "尺寸/大小信息行填充");

    var star3 = infoPanel?.GetVisualDescendants().OfType<TKCode.Arc.Button>()
        .FirstOrDefault(b => b.CommandParameter as string == "3" && b.IsEffectivelyVisible);
    if (star3 is not null)
    {
        await ClickInViewer(star3);
    }

    var stored = galleryVm.Session!.Store.QueryPage(0, 1).FirstOrDefault();
    ViewerCheck(viewerVm.Current?.Rating == 3 && stored?.Rating == 3, "评分 ★3 就地写库回读");

    viewerVm.ToggleFavoriteCommand.Execute(null);
    await SnapTasks.SettleAsync();
    var storedFavorite = galleryVm.Session!.Store.QueryPage(0, 1).FirstOrDefault();
    ViewerCheck(storedFavorite?.Favorite == true, "收藏切换写库回读");

    // 胶片条(M39b):构建数量对账 + 点击跳转 + 高亮同步。
    ViewerCheck(viewerVm.HasFilmstrip && viewerVm.Filmstrip.Count == galleryVm.Session!.Store.CountVisibleAssets(),
        $"胶片条构建对账({viewerVm.Filmstrip.Count} 项)");
    var filmItem7 = viewer.GetVisualDescendants().OfType<Border>()
        .FirstOrDefault(b => b.Classes.Contains("filmitem") && b.Tag as int? == 7 && b.IsEffectivelyVisible);
    if (filmItem7 is not null)
    {
        await ClickInViewer(filmItem7);
    }

    ViewerCheck(viewerVm.Index == 7 && viewerVm.Filmstrip.Count > 7 && viewerVm.Filmstrip[7].IsCurrent,
        "胶片条点击跳转 index=7 + 高亮同步");

    viewerVm.ToggleInfoCommand.Execute(null); // 收面板再关窗
    viewer.Close();

    galleryWindow.Hide();
    var editorVm = new EditorViewModel(photos[0]);
    var editor = new EditorWindow(editorVm);
    editor.Show();
    await SnapTasks.SettleAsync();

    // —— 交互自动化:编辑器(HSL 芯片点击/滑杆赋值/裁剪拖拽) ——
    var editorFailures = 0;

    void EditorCheck(bool ok, string name)
    {
        if (!ok)
        {
            editorFailures++;
        }

        report.AppendLine(ok ? $"## editor-ui: {name} ✓" : $"## editor-ui: {name} ✗");
    }

    var greenChip = editor.GetVisualDescendants().OfType<TKCode.Arc.Button>()
        .FirstOrDefault(b => b.Content as string == "绿" && b.IsEffectivelyVisible);
    if (greenChip is not null)
    {
        var m = greenChip.TransformToVisual(editor) ?? Avalonia.Matrix.Identity;
        var c = new Point(greenChip.Bounds.Width / 2, greenChip.Bounds.Height / 2).Transform(m);
        editor.MouseMove(c);
        editor.MouseDown(c, MouseButton.Left);
        editor.MouseUp(c, MouseButton.Left);
        await SnapTasks.SettleAsync();
    }

    EditorCheck(editorVm.HslChannelIndex == 3, $"HSL 芯片「绿」点击切通道(chip={greenChip is not null}, idx={editorVm.HslChannelIndex})");

    editorVm.HslSat = 0.4f;
    await SnapTasks.SettleAsync();
    EditorCheck(editorVm.HslLabel.Contains("绿"), $"滑杆赋值入 HSL 标签({editorVm.HslLabel})");

    // 裁剪拖拽:预览区中段按下 → 斜拖 → 松手;断言归一化矩形落位。
    var preview = editor.GetVisualDescendants().OfType<Border>()
        .FirstOrDefault(b => b.Name == "PreviewHost");
    if (preview is not null)
    {
        var m = preview.TransformToVisual(editor) ?? Avalonia.Matrix.Identity;
        var topLeft = new Point(0, 0).Transform(m);
        var size = preview.Bounds;
        var start = new Point(topLeft.X + size.Width * 0.25, topLeft.Y + size.Height * 0.25);
        var end = new Point(topLeft.X + size.Width * 0.75, topLeft.Y + size.Height * 0.75);
        editor.MouseMove(start);
        editor.MouseDown(start, MouseButton.Left);
        for (var step = 1; step <= 4; step++)
        {
            var mid = new Point(start.X + (end.X - start.X) * step / 4,
                start.Y + (end.Y - start.Y) * step / 4);
            editor.MouseMove(mid);
            await SnapTasks.SettleAsync();
        }

        editor.MouseUp(end, MouseButton.Left);
        await SnapTasks.SettleAsync();
        EditorCheck(editorVm.HasCrop
            && MathF.Abs(editorVm.CropW - 0.5f) < 0.02f
            && MathF.Abs(editorVm.CropH - 0.5f) < 0.02f,
            $"预览拖拽裁剪落位({editorVm.CropW * 100:F0}% × {editorVm.CropH * 100:F0}%)");
    }
    else
    {
        editorFailures++;
        report.AppendLine("## editor-ui: 找不到预览宿主 ✗");
    }

    interactionTotal += editorFailures;

    clippedTotal += await SnapTasks.SnapAsync(editor, "editor-crop-1100x700", outDir, 1100, 700, report);
    editor.Close();

    // MCP 写操作确认弹窗(预填示例工具与目标,验证真实文案下布局不越界)。
    var mcpConfirm = new McpConfirmationWindow();
    mcpConfirm.ToolText.Text = "工具:create_album";
    mcpConfirm.TargetText.Text = "目标:外部相簿(来自 Claude Desktop)";
    mcpConfirm.Show();
    await SnapTasks.SettleAsync();
    clippedTotal += await SnapTasks.SnapAsync(mcpConfirm, "mcp-confirm-460xauto", outDir, 460, 320, report);
    mcpConfirm.Close();

    var boundaryFailures = RunBoundaryChecks(report);
    File.WriteAllText(Path.Combine(outDir, "report.txt"), report.ToString());
    Console.WriteLine(report.ToString());
    return clickFailures + interactionTotal + boundaryFailures;
}

static List<string> GeneratePhotos(string root)
{
    var files = new List<string>();
    var random = new Random(20241126);
    var dates = new[]
    {
        new DateTime(2023, 3, 12, 10, 30, 0, DateTimeKind.Utc),
        new DateTime(2023, 7, 4, 16, 5, 0, DateTimeKind.Utc),
        new DateTime(2023, 11, 20, 9, 45, 0, DateTimeKind.Utc),
        new DateTime(2024, 1, 1, 0, 10, 0, DateTimeKind.Utc),
        new DateTime(2024, 5, 18, 14, 20, 0, DateTimeKind.Utc),
        new DateTime(2024, 9, 30, 18, 0, 0, DateTimeKind.Utc),
    };

    for (var i = 0; i < 84; i++)
    {
        var date = dates[i % dates.Length].AddMinutes(i * 3);
        var folder = Path.Combine(root, date.Year.ToString(), date.Month.ToString("D2"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"IMG_{date:yyyyMMdd}_{i:D4}.jpg");
        var portrait = i % 3 == 0;
        using var bitmap = new SKBitmap(portrait ? 900 : 1600, portrait ? 1350 : 1000);
        using var canvas = new SKCanvas(bitmap);
        using var shader = SKShader.CreateLinearGradient(
            new SKPoint(0, 0), new SKPoint(bitmap.Width, bitmap.Height),
            [new SKColor((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256)),
             new SKColor((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256))],
            SKShaderTileMode.Clamp);
        using var paint = new SKPaint { Shader = shader };
        canvas.DrawRect(0, 0, bitmap.Width, bitmap.Height, paint);
        using var shape = new SKPaint { Color = SKColors.White.WithAlpha(150) };
        canvas.DrawCircle(bitmap.Width * (float)random.NextDouble(), bitmap.Height * (float)random.Next(),
            120, shape);
        canvas.DrawRect(bitmap.Width * 0.2f, bitmap.Height * 0.6f, bitmap.Width * 0.4f, 30, shape);

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 86);
        File.WriteAllBytes(path, data.ToArray());
        File.SetLastWriteTimeUtc(path, date);
        files.Add(path);
    }

    return files;
}

static void GenerateMovies(string root)
{
    Directory.CreateDirectory(root);
    foreach (var name in new[]
    {
        "Inception.2010.1080p.BluRay.mkv",
        "The Adam Project (2022).mp4",
        "Dune Part Two 2024.mkv",
        "Breaking Bad S01E01.mkv",
        "Breaking Bad S01E02.mkv",
        "The Bear S02E01.mkv",
    })
    {
        File.WriteAllBytes(Path.Combine(root, name), new byte[64]);
    }
}

static void SeedTv(CView.Infrastructure.TV.TVDatabase db, string root)
{
    var groups = new[] { "香港", "台湾", "美国", "日本", "韩国", "英国", "法国", "德国", "意大利", "新加坡" };
    var lines = new List<string> { "#EXTM3U" };
    var index = 1;
    foreach (var group in groups)
    {
        for (var i = 0; i < 6; i++)
        {
            lines.Add($"#EXTINF:-1 tvg-id=\"ch{index}\" tvg-name=\"频道 {index}\" group-title=\"{group}\",频道 {group} {i + 1}");
            lines.Add($"http://127.0.0.1:9/{index}.m3u8");
            index++;
        }
    }

    db.ImportPlaylist("演示源", Path.Combine(root, "demo.m3u"), string.Join("\n", lines));
}


static void GenerateMusic(string root)
{
    // 几首不同"文件名歌名"的最小 WAV(0.5 秒 440Hz),首扫入库后专辑/歌手墙有内容。
    var names = new[] { "夜车", "海边的散步", "清晨咖啡馆", "雨天窗户" };
    var artists = new[] { "林晚", "林晚", "陈路", "陈路" };
    var sampleRate = 8000;
    var samples = sampleRate / 2;
    for (var i = 0; i < names.Length; i++)
    {
        var path = Path.Combine(root, $"{names[i]} - {artists[i]}.wav");
        using var wav = File.Create(path);
        using var writer = new BinaryWriter(wav);
        writer.Write("RIFF"u8);
        writer.Write(36 + samples * 2);
        writer.Write("WAVE"u8);
        writer.Write("fmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(sampleRate);
        writer.Write(sampleRate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(samples * 2);
        for (var j = 0; j < samples; j++)
        {
            writer.Write((short)(short.MaxValue * Math.Sin(2 * Math.PI * 440 * j / sampleRate)));
        }
    }
}


static int RunBoundaryChecks(StringBuilder report)
{
    // 能力边界 + ask_user 目录断言(复用已构建的三产品依赖,不需要模型与 Key)。
    var failures = 0;

    void Check(bool ok, string name)
    {
        if (!ok)
        {
            failures++;
        }

        report.AppendLine(ok ? $"## boundary: {name} ✓" : $"## boundary: {name} ✗");
    }

    var names = AiToolCatalog.Build().Select(t => t.Def.Name).ToList();
    Check(names.Contains("ask_user"), "ask_user 已进目录");

    var dir = Path.Combine(Path.GetTempPath(), "cview-boundary-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(dir);
    var settings = new SettingsStore(Path.Combine(dir, "settings.json"));
    var aiTools = new AiTools(new MetadataStore(new GalleryDatabase(dir)), dir);

    var all = new HashSet<AiToolModule> { AiToolModule.Gallery, AiToolModule.Cinema, AiToolModule.Resource, AiToolModule.Tv };
    var vm = new AiViewModel(aiTools, settings, all);
    var full = vm.CandidateSpecs("deep", all).Select(t => t.Def.Name).ToList();
    Check(full.Contains("ask_user") && full.Contains("search_movies"), "全模块集候选含 ask_user 与影院工具");

    var galleryOnly = new HashSet<AiToolModule> { AiToolModule.Gallery };
    var narrow = vm.CandidateSpecs("deep", galleryOnly).Select(t => t.Def.Name).ToList();
    Check(narrow.Contains("ask_user") && narrow.Contains("search_photos") && !narrow.Contains("search_movies"),
        "能力边界收窄到图库+ask_user");
    Check(narrow.Count == 37, $"图库 36 + ask_user = 37(实际 {narrow.Count})");

    vm.ApplyRuntimeModules(galleryOnly);
    var prompt = vm.CurrentSystemPrompt();
    Check(prompt.Contains("已开启模块:图库"), "提示词能力边界只列已开启模块");

    vm.ApplyRuntimeModules(all);
    settings.Save(settings.Load() with { AiRolePrompt = "你是细致的影像管家;先汇报再行动。" });
    Check(vm.CurrentSystemPrompt().StartsWith("你是细致的影像管家"), "角色提示词组装在前");

    var miss = aiTools.DispatchAsync("ask_user", "{}").GetAwaiter().GetResult();
    Check(miss.Contains("question 不能为空"), "ask_user 坏参数可读报错");
    var hitAsk = aiTools.DispatchAsync("ask_user",
        "{\"question\":\"删哪些?\",\"options\":[\"全部\",\"仅重复\"] }").GetAwaiter().GetResult();
    Check(hitAsk.Contains("删哪些?") && hitAsk.Contains("仅重复"), "ask_user 直通回执");

    Console.WriteLine($"## boundary: 能力边界/ask_user 断言完成,失败 {failures}");
    return failures;
}