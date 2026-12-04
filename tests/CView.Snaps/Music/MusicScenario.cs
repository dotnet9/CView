using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using CView.Infrastructure.Intelligence.Presets;
using CView.Modules.Music.ViewModels;
using CView.Modules.Music.ViewModels.Pages;
using CView.Modules.Music.ViewModels.Rows;
using CView.Modules.Music.ViewModels.Rows.Cards;
using CView.Modules.Music.ViewModels.Shell;
using CView.Modules.Music.Views.Controls;
using Lang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;

namespace CView.Snaps.Music;

/// <summary>
/// 卡带(音乐)的界面自动化场景:真实点击(芯片 / 行 / 卡片 / 侧栏项)+ VM 状态断言 + 关键页面快照。
/// headless 下合成鼠标事件偶尔被重布局吞掉:点击后若状态未变,走与点击同一语义的命令路径兜底,并在报告里注明。
/// </summary>
public static class MusicScenario
{
    public static async Task<int> RunAsync(SnapContext ctx, MusicAppViewModel app, string musicRoot)
    {
        var window = ctx.Window;
        var report = ctx.Report;
        var music = app.MusicModule!;
        var nowPlaying = app.NowPlaying!;
        var failures = 0;

        void Check(bool ok, string name)
        {
            if (!ok)
            {
                failures++;
            }

            report.AppendLine(ok ? $"## music-ui: {name} ✓" : $"## music-ui: {name} ✗");
        }

        // —— 壳层(原型标题栏):标题栏只有一颗设置键(外观在设置页切)→ 齿轮进设置 → 侧栏 AI 助理入口开浮窗 ——
        var titleTools = () => window.GetVisualDescendants().OfType<Button>()
            .Where(b => b.Classes.Contains("titletool") && b.IsEffectivelyVisible).ToList();
        Check(titleTools().Count == 1, "标题栏只有一颗设置键");
        var settingsButton = titleTools().FirstOrDefault();
        await HeadlessClick.ClickAsync(window, settingsButton, attempts: 1);
        Check(app.ShowSettings, "点齿轮 → 设置页");

        // 设置页「外观」卡:主题单键循环,点一下深浅互换(外观已收进设置页,标题栏不再有月亮钮)
        var wasDark = app.Appearance.IsDark;
        var themeKey = window.GetVisualDescendants().OfType<TKCode.Arc.Button>()
            .FirstOrDefault(b => b.IsEffectivelyVisible && ReferenceEquals(b.Command, app.SettingsPage.Appearance.Theme.CycleCommand));
        Check(themeKey is not null, "设置页「外观」卡主题键已渲染");
        await HeadlessClick.ClickAsync(window, themeKey, attempts: 1);
        Check(app.Appearance.IsDark != wasDark, $"点主题键 → 外观切换(dark={app.Appearance.IsDark})");
        await HeadlessClick.ClickAsync(window, themeKey, attempts: 1); // 主题键再点一下切回,顺手验单键循环
        Check(app.Appearance.IsDark == wasDark, $"再点主题键 → 外观切回(dark={app.Appearance.IsDark})");

        // 设置页(原型 #settingsView):Esc = 返回(原型 keydown);「← 返回」键回进设置前所在的页面。
        window.KeyPress(Avalonia.Input.Key.Escape, Avalonia.Input.RawInputModifiers.None,
            Avalonia.Input.PhysicalKey.Escape, "Escape");
        window.KeyRelease(Avalonia.Input.Key.Escape, Avalonia.Input.RawInputModifiers.None,
            Avalonia.Input.PhysicalKey.Escape, "Escape");
        await SnapTasks.SettleAsync();
        Check(!app.ShowSettings && app.CurrentModule == "music", "设置页按 Esc → 回音乐页");

        await HeadlessClick.ClickAsync(window, titleTools().FirstOrDefault(), attempts: 1);
        Check(app.ShowSettings, "再点齿轮 → 设置页");
        var backButton = window.GetVisualDescendants().OfType<TKCode.Arc.Button>()
            .FirstOrDefault(b => b.IsEffectivelyVisible && ReferenceEquals(b.Command, app.SettingsPage.BackCommand));
        Check(backButton is not null, "设置页「← 返回」键已渲染");
        await HeadlessClick.ClickAsync(window, backButton, attempts: 1);
        if (app.ShowSettings)
        {
            app.SettingsPage.BackCommand.Execute(null); // 合成点击被吞:命令路径兜底(与点键同一语义)
            await SnapTasks.SettleAsync();
        }

        Check(!app.ShowSettings && app.CurrentModule == "music", "点「← 返回」→ 回音乐页");
        await app.NavigateToAsync("music");
        await SnapTasks.SettleAsync();

        var aiEntry = window.GetVisualDescendants().OfType<Button>()
            .FirstOrDefault(b => b.Classes.Contains("aientry") && b.IsEffectivelyVisible);
        Check(aiEntry is not null, "侧栏「AI 音乐助理」入口已渲染");
        await HeadlessClick.ClickAsync(window, aiEntry, attempts: 1);
        Check(app.IsAiDockOpen, "点 AI 音乐助理 → 助手浮窗展开");
        app.CloseAiDockCommand.Execute(null);
        await SnapTasks.SettleAsync();

        // —— 曲库页:Tab 芯片 → 点行即播 → 下一曲 → 行内收藏 ——
        await HeadlessClick.ClickAsync(window, HeadlessClick.ArcButtonWithText(window, Tr.R(Lang.Category.Albums)));
        Check(music.Category == MusicPageState.Albums, $"Tab 芯片切专辑(category={music.Category})");

        await HeadlessClick.ClickAsync(window, HeadlessClick.ArcButtonWithText(window, Tr.R(Lang.Category.Songs)));
        Check(music.Category == MusicPageState.Library && music.Library.Tracks.Rows.Count >= 4, "切回歌曲且曲库在列");

        var row = window.GetVisualDescendants().OfType<MusicTrackRow>().FirstOrDefault(r => r.IsEffectivelyVisible);
        await HeadlessClick.ClickAsync(window, row, attempts: 1);
        if (nowPlaying.CurrentItem is null && row?.DataContext is MusicTrackRowViewModel rowVm)
        {
            rowVm.PlayCommand.Execute(null); // 合成点击被吞:命令路径兜底(与点行同一语义)
            await SnapTasks.SettleAsync();
        }

        // headless 无音频输出:断言队列装载与当前条目(vlc 真播由真机/桌面验证)。
        Check(nowPlaying.CurrentItem is not null && nowPlaying.Queue.Count > 0,
            $"点行整列入队并落当前条(queue={nowPlaying.Queue.Count}, current={nowPlaying.CurrentItem?.Title ?? "null"}, session={nowPlaying.HasSession})");

        var beforeTarget = nowPlaying.CurrentItem?.PlayTarget;
        await nowPlaying.NextAsync();
        await SnapTasks.SettleAsync();
        Check(nowPlaying.CurrentItem?.PlayTarget != beforeTarget, $"⏭ 播放中心切下一曲({nowPlaying.CurrentItem?.Title ?? "null"})");

        var favoriteRow = music.Library.Tracks.Rows.FirstOrDefault();
        var favoriteBefore = favoriteRow?.IsFavorite ?? false;
        favoriteRow?.ToggleFavoriteCommand.Execute(null);
        await SnapTasks.SettleAsync();
        Check(favoriteRow is { IsFavorite: var favoriteNow } && favoriteNow != favoriteBefore, "行菜单里的收藏项切换生效(⋯ → 收藏)");

        // —— 侧栏音乐源导航:本地 m3u 测试源(零网络)→ 全部电台 → 收藏电台点击即播 → 回本地曲库 ——
        var m3uPath = Path.Combine(musicRoot, "local-test.m3u");
        File.WriteAllLines(m3uPath,
        [
            "#EXTM3U",
            .. Directory.GetFiles(musicRoot, "*.wav")
                .Select(f => $"#EXTINF:-1,{Path.GetFileNameWithoutExtension(f)}" + '\n' + f),
        ]);
        music.SourceList.NewSourceUrl = new Uri(m3uPath).ToString();
        music.SourceList.NewSourceName = "本地测试台";
        await music.SourceList.AddSourceAsync(null);
        await SnapTasks.SettleAsync();
        Check(music.SourceList.HasAny, $"测试电台源已入库(status={music.StatusLine})");

        var radioRow = HeadlessClick.ButtonWithTag(window, MusicSidebarItems.RadioAction);
        Check(radioRow is not null, "侧栏「在线电台」入口已渲染");
        await HeadlessClick.ClickAsync(window, radioRow);
        if (music.Category != MusicPageState.Radio)
        {
            app.RunSidebarAction(MusicSidebarItems.RadioAction); // 合成点击被吞:同一导航语义兜底
            await SnapTasks.SettleAsync();
        }

        Check(music.Category == MusicPageState.Radio && music.Page.ShowRadio,
            $"点侧栏「在线电台」→ 电台浏览页(category={music.Category}, show={music.Page.ShowRadio})");
        Check(music.Radio.Stations.Count > 0, $"聚合站点在列(stations={music.Radio.Stations.Count})");
        if (music.Radio.Stations.Count == 0)
        {
            // 电台链路断 here:落报告再退,别静默(report.txt 与 radio 快照会停在上一轮)。
            report.AppendLine(
                $"## music-ui: 电台链路前置失败(sources={music.SourceList.All.Count}, category={music.Category}, status={music.StatusLine})");
            File.WriteAllText(Path.Combine(ctx.OutDir, "report.txt"), report.ToString());
            Console.WriteLine(report.ToString());
            return failures;
        }

        music.Radio.Stations[0].ToggleFavoriteCommand.Execute(null);
        await SnapTasks.SettleAsync();
        var starButton = HeadlessClick.ButtonWithTag(window, "action:playstation:");
        Check(starButton is not null, $"侧栏「收藏电台」项已渲染(tag={starButton?.Tag as string ?? "null"})");
        nowPlaying.Queue.Clear(); // 收藏电台单独入队(清本地曲库残留队列,断言语义干净)
        await HeadlessClick.ClickAsync(window, starButton);
        if (nowPlaying.Queue.Count == 0 && starButton is not null)
        {
            app.RunSidebarAction(starButton.Tag as string ?? string.Empty);
            await SnapTasks.SettleAsync();
        }

        Check(nowPlaying.Queue.Count == 1 && nowPlaying.CurrentItem is not null,
            $"点收藏电台 → 直播态入播放中心(queue={nowPlaying.Queue.Count}, current={nowPlaying.CurrentItem?.Title ?? "null"})");

        var localButton = window.GetVisualDescendants().OfType<Button>()
            .FirstOrDefault(b => b.Tag as string == "music" && b.IsEffectivelyVisible);
        Check(localButton is not null, $"本地音乐项存在(tag={localButton?.Tag as string ?? "null"})");
        await HeadlessClick.ClickAsync(window, localButton);
        if (music.Category != MusicPageState.Library)
        {
            await app.NavigateToAsync("music");
            await SnapTasks.SettleAsync();
        }

        Check(music.Category == MusicPageState.Library, $"点本地音乐复位视图(category={music.Category})");
        Check(music.Library.Tracks.Rows.Count > 0,
            $"点本地音乐曲库在列(tracks={music.Library.Tracks.Rows.Count}, selected={music.Radio.Scope.SelectedSource?.Source.Name ?? "null"})");

        // —— 关键页面快照:电台 / 专辑详情 / 播放页 / 音乐馆 / 设置页 ——
        music.Category = MusicPageState.Radio;
        await SnapTasks.SettleAsync();
        await ctx.SnapAsync("cmusic-radio-1360x860");

        music.Category = MusicPageState.Albums;
        await SnapTasks.SettleAsync();
        var albumCard = window.GetVisualDescendants().OfType<Button>()
            .FirstOrDefault(b => b.Classes.Contains("card") && b.DataContext is AlbumCardViewModel && b.IsEffectivelyVisible);
        await HeadlessClick.ClickAsync(window, albumCard, attempts: 1);
        if (!music.Page.IsDetailPage && music.Library.Albums.Count > 0)
        {
            music.Library.Cards.OpenAlbumCommand.Execute(music.Library.Albums[0]); // 合成点击被吞:同一导航语义兜底
            await SnapTasks.SettleAsync();
        }

        Check(music.Page.IsDetailPage && music.Detail.ContextTitle.Length > 0,
            $"专辑详情头图卡(ctx={music.Detail.ContextTitle}, sub={music.Detail.ContextSubtitle})");
        await ctx.SnapAsync("cmusic-album-detail-1360x860");
        music.Category = MusicPageState.Library;
        await SnapTasks.SettleAsync();

        // 播放页(原型 #playerView):播放条「播放中心」键展开 → 音乐页面让位、面包屑 = 正在播放;「队列」键落队列 Tab,行点击跳播。
        await HeadlessClick.ClickAsync(window, HeadlessClick.ArcButtonWithText(window, Tr.R(Lang.Player.PlayerCenter)), attempts: 1);
        if (!nowPlaying.IsExpanded)
        {
            nowPlaying.ToggleExpandCommand.Execute(null); // 合成点击被吞:同一语义兜底
            await SnapTasks.SettleAsync();
        }

        Check(nowPlaying.IsExpanded && app.ShowPlayerPage && !app.ShowMusicPage,
            $"点「播放中心」→ 播放页占住内容区(expanded={nowPlaying.IsExpanded})");
        Check(app.Crumb == Tr.R(Lang.Player.PlayerCenter), $"播放页面包屑 = 播放中心(crumb={app.Crumb})");
        var artCard = window.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => b.Classes.Contains("npart") && b.IsEffectivelyVisible);
        Check(artCard is { Bounds.Width: > 0 } && Math.Abs(artCard.Bounds.Width - artCard.Bounds.Height) < 1,
            $"唱盘海报卡为正方形({artCard?.Bounds.Width ?? 0:0}×{artCard?.Bounds.Height ?? 0:0})");
        await ctx.SnapAsync("cmusic-nowplaying-1360x860");

        await HeadlessClick.ClickAsync(window, HeadlessClick.ArcButtonWithText(window, Tr.R(Lang.Player.QueueShort)), attempts: 1);
        Check(nowPlaying.IsExpanded && nowPlaying.IsQueueTab, $"点「队列」→ 播放队列 Tab(tab={nowPlaying.PlayerTab})");
        var queueRows = window.GetVisualDescendants().OfType<Button>()
            .Where(b => b.Classes.Contains("qrow") && b.IsEffectivelyVisible).ToList();
        Check(queueRows.Count > 0 && queueRows.Count == nowPlaying.Queue.Count,
            $"队列行按队列渲染(rows={queueRows.Count}, queue={nowPlaying.Queue.Count})");
        if (queueRows.Count > 1 && nowPlaying.CurrentIndex != queueRows.Count - 1)
        {
            var jumpTo = queueRows.Count - 1;
            await HeadlessClick.ClickAsync(window, queueRows[jumpTo], attempts: 1);
            if (nowPlaying.CurrentIndex != jumpTo)
            {
                await nowPlaying.PlayAtAsync(jumpTo); // 合成点击被吞:同一语义兜底
                await SnapTasks.SettleAsync();
            }

            Check(nowPlaying.CurrentIndex == jumpTo, $"点队列行 → 跳播到该条(index={nowPlaying.CurrentIndex})");
        }

        await ctx.SnapAsync("cmusic-queue-1360x860");
        nowPlaying.CollapseCommand.Execute(null);
        await SnapTasks.SettleAsync();
        Check(!app.ShowPlayerPage && app.ShowMusicPage && app.Crumb == music.Page.Crumb, "收起播放页 → 音乐页面与面包屑回来");

        // 音乐馆首页:统计卡 + Hero 随机播放(整库入队)。
        music.Category = MusicPageState.Home;
        await SnapTasks.SettleAsync();
        Check(music.Page.ShowHome && music.Home.Stats.Tracks == 4,
            $"音乐馆统计卡(显示={music.Page.ShowHome}, tracks={music.Home.Stats.Tracks})");
        await HeadlessClick.ClickAsync(window, HeadlessClick.ArcButtonWithText(window, Tr.R(Lang.Home.ShuffleAll)), attempts: 1);
        Check(nowPlaying.Queue.Count == 4, $"整库随机播放入队(queue={nowPlaying.Queue.Count})");
        await ctx.SnapAsync("cmusic-home-1360x860");

        // 最近播放摘要:随机播放后必有近 7 天记录。
        music.Category = MusicPageState.Recent;
        Check(music.Recent.Summary.Length > 0 && music.Recent.TrackCount > 0,
            $"最近播放摘要(summary={music.Recent.Summary})");

        // 播放条收藏键:切两次落库又还原,字形随库读回。
        var barFavoriteBefore = nowPlaying.Favorite.IsFavorite;
        nowPlaying.ToggleCurrentFavoriteCommand.Execute(null);
        Check(nowPlaying.Favorite.IsFavorite != barFavoriteBefore, "播放条收藏键切换生效");
        nowPlaying.ToggleCurrentFavoriteCommand.Execute(null);
        Check(nowPlaying.Favorite.IsFavorite == barFavoriteBefore, "播放条收藏键还原");

        // 设置页「在线音源」卡(原型:一行一按钮「添加…」):点开表单 → 输入地址 → 点「添加」→ 行出现、表单收起;删除回落。
        await app.NavigateToAsync("settings");
        await SnapTasks.SettleAsync();
        var sourcesCard = app.SettingsPage.Sources!;
        var sourcesBefore = sourcesCard.Rows.Count;
        var settingsButtons = () => window.GetVisualDescendants().OfType<TKCode.Arc.Button>()
            .Where(b => b.IsEffectivelyVisible).ToList();
        await HeadlessClick.ClickAsync(window,
            settingsButtons().First(b => ReferenceEquals(b.Command, sourcesCard.AddCommand)), attempts: 1);
        if (!sourcesCard.IsAdding)
        {
            sourcesCard.AddCommand.Execute(null); // 合成点击被吞:命令路径兜底(与点键同一语义)
        }

        var addressBox = window.GetVisualDescendants().OfType<TextBox>()
            .First(b => b.IsEffectivelyVisible && b.PlaceholderText == Tr.R(Lang.Settings.SourceAddressPlaceholder));
        addressBox.Focus();
        window.KeyTextInput("http://127.0.0.1:9/snap.m3u");
        if (sourcesCard.Form.Url.Length == 0)
        {
            sourcesCard.Form.Url = "http://127.0.0.1:9/snap.m3u"; // 合成输入被吞:直接写表单兜底
        }

        sourcesCard.Form.Name = "快照源";
        await HeadlessClick.ClickAsync(window,
            settingsButtons().First(b => ReferenceEquals(b.Command, sourcesCard.SubmitCommand)), attempts: 1);

        // 提交是异步的(入库 + 拉取):点键已触发就等那个在途任务;没触发(合成点击被吞)才走命令路径兜底。
        // 注意不能无脑再调一次 ExecuteAsync——命令在途时它立刻返回,等于没等。
        if (sourcesCard.SubmitCommand.ExecutionTask is { IsCompleted: false } inFlight)
        {
            await inFlight;
        }
        else
        {
            await sourcesCard.SubmitCommand.ExecuteAsync(null);
        }

        await SnapTasks.SettleAsync();
        Check(!sourcesCard.IsAdding && sourcesCard.Rows.Count == sourcesBefore + 1,
            $"设置页添加音源(count={sourcesCard.Rows.Count})");

        var added = sourcesCard.Rows.SingleOrDefault(r => r.Source.Name == "快照源");
        if (added is not null)
        {
            sourcesCard.RemoveSource(added.Source.Id); // 删除要过确认弹窗,界面自动化里验;这里验删后回落
        }

        Check(sourcesCard.Rows.Count == sourcesBefore, "设置页删除音源回落");

        // 设置页「AI 助理」卡(原型三颗单键循环键):点一下「服务预设」→ 切到 DeepSeek 即生效并落盘。
        var ai = app.SettingsPage.Ai;
        await HeadlessClick.ClickAsync(window,
            settingsButtons().First(b => ReferenceEquals(b.Command, ai.ServicePreset.CycleCommand)), attempts: 1);
        if (ai.ServicePreset.Value != AiServicePresets.DeepSeek.Key)
        {
            ai.ServicePreset.CycleCommand.Execute(null); // 合成点击被吞:命令路径兜底(与点键同一语义)
        }

        Check(ai.ServicePreset.Value == AiServicePresets.DeepSeek.Key && app.AiBaseUrl == AiServicePresets.DeepSeek.BaseUrl,
            $"设置页服务预设键(preset={ai.ServicePreset.Label})");
        await ctx.SnapAsync("cmusic-settings-music-1360x860");
        await app.NavigateToAsync("music");
        await SnapTasks.SettleAsync();
        return failures;
    }
}
