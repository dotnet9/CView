# 卡带(CMusic)剩余开发计划

> 2026-12-04 深夜快照(当晚已迭代至 M148;另有一批「原型自洽修复」只动 `design/`,见 §一末条)。基线:`main` @ M148(d6c0014)+ 原型自洽修复批(工作区,待提交)。
> 权威原型:`design/CMusic.html`(2026-12-04 自洽修复版)+ `design/CMusic.md`。
> 验收三件套:`dotnet test CView.slnx`(13 工程)+ `dotnet run --project tests/CView.Checks` + `dotnet run --project tests/CView.Snaps`。
> 每个里程碑:原型为准 → 细粒度提交 → 单测 + 无头界面自动化 → 全量回归 → commit+push。
> 原型自检:内联脚本过 `node --check` + 浏览器实测一轮;改到 `:root` / `body.light` 变量块时,`CMusic.App.Tests` 的 Prototype 契约测试必须同步。

## 一、已对齐(2026-12-04,全部已推送)

- M125–M138:设置页、曲目行/搜歌行、AI 浮窗与结果卡、toast 宿主、窄屏壳(三档 + 底部五 Tab)、播放条三档、曲目行窄列、AI 助手瘦身。
- 原型收尾验收(dbf6f86):交互闭环补齐 + 入口去重,浏览器全量点验通过。
- M139–M143(本批):队列管理(清空 + ↑↓ 移动,游标与随机序列随移)、键盘补齐(←→ 跳 5 秒,↑↓ 音量,播放页展开时接管)、播放页紧凑档(≤950 单列/版心 620/海报 300/面板 210)、扫描入口归一(设置页改「去扫描」)、添加到歌单去重反馈(重复明说「歌单里已有这首」)。
- M144(本批):AI 浮窗头小字显示「当前来源 + 模型」(未配置回落原说明文案;每轮对话开头与浮窗附树时刷新)。
- M145(本批):AI 配置表单「检测连接」——按表单草稿的地址真发 GET {地址}/models(3.5 秒超时、Bearer Key),空地址/HTTP 异常/非 2xx 如实回报进 toast;探针可注入(测试假探针)。
- M146(本批):队列拖动排序(原型 queue-item 原生形态;↑/↓ 键保留为按钮等价)——按住行竖向拖超 6px 进入拖拽,越行当场换位,拖完松手不触发跳播。
- M147(本批):播放失败行内标记——起播失败条目的队列行尾标「播放失败」,重试成功摘掉;失败跳曲管线不变。
- M148(本批):页面窄档收尾(原型 `.hero` 单列与 `.radio-toolbar` 折行)——首页 hero 窄档收单列、唱盘最小高 180;电台过滤条窄档收单列、搜索键垫底居左;两页档位沿 `MusicTiers` 级联。UiTests +1(PageNarrowUiTests)。
- **原型自洽修复批(2026-12-04,只动 `design/`,未提交)**:对原型做了一轮自洽性核查,在浏览器里逐条实测,结论是当时并不能自洽;已全部修复并回归。明细:
  - **启动即崩**:dbf6f86 把设置页扫描键改名 `gotoRescan` 后留下了 `$("#rescanLibrary").onclick=…`,脚本在这一行抛 TypeError,其后的初始化全部没跑(五个曲目列表空白、侧栏「收藏电台」不出现、设置页多颗键无响应、AI 结果卡点了没反应)。产品 M139–M148 是对着这份半残原型对齐的——视觉规则不受影响,但提交说明里的「浏览器全量点验通过」与落库状态对不上(应是验收后又改了原型没复验)。
  - **`hidden` 失效**:`.state-block` / `.skeleton` / `.lyrics-pane` 自带 `display`,压过了浏览器默认的 `[hidden]`——收藏空态与列表同屏、「还没有歌单」与歌单卡同屏、搜索骨架常驻、错误块清不掉、播放中心切到队列时歌词不隐藏(「问问 AI」被顶到视口外)。补全局 `[hidden]{display:none!important}`。
  - **用户拍板(2026-12-04)**:①播放条队列 / 播放中心改纯图标——「能用图标的地方就不用文字」;②侧栏状态行整条移除——当前曲目底栏常驻,设置类文案与「正在播放…」都是重复;③滚动条主题化——默认隐藏,滚动 / 悬停 / 聚焦时浮出细滑块;④浅色模式重新设计——不改契约令牌,补层次(卡片柔和投影)、暖意(页面珊瑚光晕)、主视觉(首页 / 播放中心换明亮珊瑚封套),并修掉首页封面标题深字压深图不可读。
  - **播放条**:收藏键原是浏览器默认白底、♥ 与底同色不可见(显示成一个白块);队列 / 播放中心在所有桌面宽度都被挤成一字一行,把播放条撑到 86–128px(内容区只留了 112px)。已修,播放条回到 76px。
  - **行为闭环**:失效曲目入队后按「下一首」永远落到它自己、连播卡死(提示语还让用户「跳下一首」)→ 入队列 + 行尾「播放失败」标记 + 连播 / 下一首自动跳过(对齐 M147;原型此前并没有 queue-item 错误态);M3U 导入按「曲名 - 歌手」解析,而原型导出与产品 `M3UWriter` 写的都是「歌手 - 曲名」→ 自己导出的文件导回来变成两首以歌手名命名的假曲目 → 改成同一惯例,并在「我的歌单」页新建歌单(对齐 M108);歌单卡首次打开显示的是固定 3 首、任意一次重渲染后才显示歌单内容;收藏页「播放全部」只播第一首不入队;收藏电台会被计进「已收藏 N 首歌曲」;一切换收藏,搜索过滤 / 曲库页签 / 最近排序就被冲掉(页签高亮停在「歌手」而内容已跳回「歌曲」);搜索「重试」= 清空关键词;推荐歌手四颗芯片全落空态;「下一首播放」菜单里没有提交说明承诺过的「新建歌单」;单曲循环下手动下一首不切歌;随机是纯随机抽取、会重复;「随机播放」只是随机播一首且不切随机模式;最近播放 / 最近在听 / 播放明细不随播放更新;歌词提示写着「随进度联动」但不动;Esc 不收 AI 浮窗;主题「记忆选择」只写不读、刷新还被覆写回深色。均已修。
  - **死点击**:侧栏「收藏电台」条目、曲库专辑卡与歌手格、最常听页签的 ▶、「为你精选 · 查看全部」「最近在听 · 完整曲目」两处链接,点了都没反应。均已接上。
  - **窄档**:工具区在 ≤1050px 整体隐藏,离开播放中心后再没有入口;≤700px 时侧栏 AI 入口也没了;从底部 Tab 进设置再「返回」落到来路不明的页面;`.feature-art` 180 / `.track` 8px 等窄档声明被后面的无条件规则覆盖(实际渲染 220 / 10px,M148 按原型意图实现的才是 180);窗口高度按 `-40px` 算而外边距是 24px,多出 8px 的外层滚动条。已修:迷你曲信息整块可点进播放中心、`showView` 统一记来路、窄档声明后置生效、窗口尺寸与外边距对齐。
  - **数据自洽**:五张「为你精选」打开的是同一份 4 首、其中两张封面与所播曲目不符;首页精选唱盘与播放页初始专辑名「Midnight Bloom」查无此物;「本地曲库」里混着 GD Music / Music API 的在线曲目;电台页「我的电台源」只列 Radio Browser 却有一个 M3U 电台在播、四张卡的状态位一张是状态三张是类型;M3U 里的曲名未转义就进 innerHTML。均已修(示例专辑改为五张各有自己的曲目与封面,精选唱盘标题 = 所示封面的专辑名)。
  - 验证:内联脚本 `node --check`;浏览器六批回归 + 全操作冒烟零异常;`CMusic.App.Tests` 的 Prototype 契约测试 9/9 通过(令牌未动)。
- **M149(本批):AI 审批档按产品风险分级 + 产品默认档由产品清单声明**(§四拍板落地)——产品默认档由 `brand/*/product.json` 的 `defaultAiApproval` 声明(卡带 = highrisk,另两产品未声明 = each),`AiPolicy.NormalizeApprovalMode` 增加 defaultMode;原型闸门按产品风险分级、写操作演示面补全。测试:Infrastructure +9、Shell +2、Music.Tests +1、CMusic.App.Tests +1、UiTests +2。
- **原型完善批(2026-12-05,只动 `design/`,承接同日「原型完善分析」九项,全部落地)**:①闸门 fail-closed(未登记 TOOL_RISK 的工具按高危问,新工具忘分级不静默放行);②`addAiSource` 收 URL(签名对齐产品 `add_radio_source(name,url)`,结果卡补 `data-ai-url`,落库行显示地址);③`remove_radio_source` 演示路径(设置页音源行「移除」→ 请求进 AI 助理审批闸门,批准后设置页与电台页两份列表一起摘,`removeAiSource` 按标题摘);④`toggle_favorite_music` 演示(搜索结果卡行加 ♡/♥ 键,「每次询问」出卡,批准后 favorites 真切换 + 键面随变);⑤`create_playlist` 演示(「帮我建一个歌单」问答分支 + 「创建」键,批准后歌单真进「我的歌单」网格);⑥审批卡档名随档位刷新(挂起卡不再定格出卡那一刻的档名);⑦桌面歌词窗版式(独立悬浮窗:拖动标题栏移动、localStorage 位置记忆、锁定不响应拖动、字号三档、歌词行随进度轮换);⑧MCP 服务卡与确认弹窗版式(启用/端口/写操作确认门/审计轨迹示例/模拟确认弹窗,对齐产品 McpViewModel 与 McpConfirmationWindow);⑨语言切换改真字典(chrome 级中英:data-i18n* 属性 + EN 字典,localStorage 记忆;示例数据与 JS 动态生成文案保留中文——拍板:英文以产品为准,原型补框架文案)。验证:`node --check` = SYNTAX OK;浏览器 42 项断言全过(闸门三分级 × 已/未登记、URL 落两份列表、移除演示全链路、收藏/歌单真切换、卡面档名刷新、歌词窗拖动/锁定/字号/位置落盘、MCP 弹窗开合与端口循环、中英切换与还原)。
- **M150(本批):起播失败即时 toast(对齐原型 tryPlay 的失败反馈)**——2026-12-05 用户实测:在线源(GD 音乐台公共 API)搜索成功但解析播放地址时上游 503,点播放静默停在原地;产品此前失败反馈只有队列行小字与播放中心 Hint,当前页(在线搜歌)得不到任何提示。现在 `HandleFailure` 经事件总线发 `MusicToastEvent`(复用 `Player.PlayFailedFormat`),与原型失败 toast 同语义。测试:Music.Tests +1(OpenFailure_PublishesToastForTheFailedTitle,自带独立事件总线,断言与发布侧同一 Tr 状态)。
- **搜索聚焦(2026-12-05 第二批,用户拍板,原型+产品同批)**——顶栏搜索框有词即收起搜索引导区(搜索历史/推荐歌手两块),结果列表成为重点;清空恢复开屏入口。信号用框文本而非 SearchQuery:进页推荐开屏是程序自动搜(框为空),引导区照常显示;点历史/推荐芯片会同步进框,同样收起。原型 `#searchAssist` 容器 + `applySearchFilter` 一行;产品 `MusicSearchViewModel.ShowSearchAssist`(框文本派生)+ 搜歌页两块 `IsVisible` 绑定。验证:原型 node --check + 浏览器 6 项断言(初始显示/输入收起/结果可见/清空恢复/再输收起/芯片路径收起);测试:Music.Tests +1(SearchAssist_VisibleOnlyWhileTheBoxIsEmpty),全量 605/605。
- **M152(本批):播放中心展开态下侧栏导航无响应修复**——2026-12-05 用户实测:在播放中心页点侧栏菜单全部没反应。根因:播放中心展开 = `NowPlaying.IsExpanded=true`,此时播放页**盖住内容区**(`ShowMusicPage = ShowMusic && !ShowPlayerPage`),侧栏导航只改 `Category`(在背后切换),**没有任何代码收起 IsExpanded**——切换发生在被盖住的图层里,看起来就是「点了没反应」。修复:门面 `MusicViewModel.OnPageChanged` 的分类切换必经点收起 `_nowPlaying.IsExpanded`(覆盖侧栏/设置返回/电台等全部切页路径;设置返回恢复展开态的对齐留待后续),壳层 `MusicAppViewModel.OnNavigateModuleAsync` 分类未变的边角兜底再收一次。测试:Music.Tests +1(CategoryChange_CollapsesTheExpandedPlayer),全量 606/606;UiTests Player 套件 22/22。
- **M153(本批):GD 源 503/429 短退避重试**——2026-12-05 用户实测点好几首全军覆没;诊断(仓库外临时控制台复刻产品播放栈 + curl 连发)定位:GD 公共实例在 Cloudflare 后面,**后端坏节点随机吐 503/429,同一请求时好时坏,单发命中率不低**——搜索/解析单发即可能全灭,跳曲管线连发请求又放大命中率。修复:`GdMusicProvider` 四类请求(search/url/lyric/pic)统一走 `GetStringWithRetryAsync`(503/429 短退避重试两次,其余状态码与网络异常照旧上抛);选路复核:http .mp3/.flac 直链路由均落 **Vlc**,无 Arc 回层问题;解析直链本体可直拉(206/200)。测试:GdStub 加 `FailFirst` 故障注入(先回 N 个 503 再正常),Music.Tests +1(Search503_RetriesWithinTheSameRequest_AndRecovers)。
- **M154(本批):播放缓存——在线歌边播边落盘,重播离线可播(用户拍板「按建议做」)**——`MusicPlaybackCache`(Infrastructure/Playback):缓存键 = kind|源入口|源ID|歌曲ID|音质的散列(与有时效的直链解耦);未命中 → 环回代理(127.0.0.1 随机端口)经 `NowPlayingItemOpener` 喂流,边播边写 `.part`,下载前沿推进即续喂,**播中途停止后台也补完**(补完改名 `.audio`,LRU 上限 2GB);已落盘前缀由代理服务,未落盘的 seek 从远端 Range 直拉;命中 `.audio` → 直接播本地文件,**不解析不联网,离线可播**。设置页「播放」卡加占用展示与「清空」(上限 2GB 固定,可调后续)。已实现的下载补完两个 Windows 坑:.part 文件流先开再发请求(代理泵秒读);文件流关闭后才改名(打开中 Move 必失败,泵仍握着时降级 Copy 补位 + .part 留给下次清理)。 Audius 接入曾同批实现,用户改主意「不做 Audius」,已完整撤销(零残留)。测试:Music.Tests +5(键稳定/边播边存字节一致/断上游可播/Range 切片/清空),全量 612/612;架构约束(每文件一类型)同步满足(CacheEntry/MusicPlaybackCache 分文件)。
- **原型定稿批(2026-12-06,只动 `design/`,commit 3283f2f)**:标题栏居中搜索(「电台/音乐」单选 + 200px 框 + 百度式联想层:曲库源 10 源行 + 最近 4 词 + 输入即联想,回车才切结果页)、GD 字样全站清除与 10 源枚举(默认 QQ 音乐)、列表来源列全局移除、侧栏精简(三入口删除、设置入侧栏、齿轮移除)、内容页眉题/标题/介绍段与若干按钮删除、设置页音乐库/在线音源/播放三卡删除与主题/语言单选、面包屑内容页隐藏。后续 M155 起按此落实现。
- **M155(本批):列表来源列移除(原型定稿:源在搜索前选定,列表只显示音乐内容)**——曲目行 7→6 列:`MusicTrackRow.axaml` 删来源列与第 4 列、窄档列定义同步(`NarrowColumns` 去 40 宽来源列,时长列归 0 收尾);`IMusicTrackRowModel.SourceText`、`SearchResultRowViewModel.SourceLabel/SourceText`(构造参数随之去掉)、`MusicTrackRowViewModel.SourceText` 全部移除,`SearchResultRows` 两处工厂调用同步;来源语义不丢——仍存于 `NowPlayingItem.OnlineSource`/`OnlineSong.SourceId`(音质徽标、缓存键、起播解析照旧)。测试:Music.Tests -1(SearchResultRowsTests 去来源断言、MusicSearchViewModelTests 去来源断言、MusicTrackRowViewModelTests 删 SourceColumn 用例),UiTests 5 个 7 列/来源列用例改 6 列语义(列数断言 7→6、来源 40px 断言删除、TrackRowUiTests 改「来源列已移除+专辑在副行」);**顺带修 3 个既有红**——SearchPageUiTests 的 HistoryChip/RecommendChip/HistoryAndRecommendTitles 三个用例还停在「搜索聚焦批」之前的旧语义(框里有词引导区应收起,旧用例搜索后仍断言芯片/清空键可见;基线对照证实与来源列无关),按新语义重写并给 `MusicUiWindow` 加 `ClearSearchBoxAsync`。
- **M156(本批):曲库源贯通——GD 聚合十源进搜索链路,默认 QQ 音乐(原型定稿)**——`GdMusicSourceCatalog`(Domain/Sources):十家目录(netease/tencent/kuwo/tidal/qobuz/joox/bilibili/apple/ytmusic/embeat,显示名走 i18n `Search.Gd*` 十键中英两份),`Default=tencent` 且占下拉首位;贯通链:`MusicSearchViewModel.GdSource`(ObservableProperty,默认 QQ 音乐,**换家即带词重搜**)→ `IMusicSearch.SearchAsync(keyword, scope, gdSource)` → `IOnlineSongSearch.SearchAsync(source, keyword, gdSource)` → `MusicSourceConfig with { SourceId = 覆盖 }`(gdmusic 检索/缓存键/落库歌曲 SourceId 按选中家走,起播解析同一 id 天然跟随);`MusicCacheKeys.Search` 加曲库源段(同词不同家不串缓存)。上游行为保持:歌曲归谁由响应行的 source 字段定(无字段回落所选家)。GdStub 加 `Paths` 请求路径记录。测试:Music.Tests +4(目录十源唯一/默认 QQ 音乐且占下拉首位、VM 默认值+请求带 source=tencent+换家 kuwo 重搜不串缓存、解析回退),Music.Tests 全量 615/615。i18n:en-US/zh-CN 各 +10 键,gen-loc-keys 再生成。
- **M157(本批):标题栏居中搜索上线(原型 .titlebar-search/.search-pop 落地)**——`TitleSearchViewModel`(Shell,新建):「电台/音乐」双档(默认音乐)+ 200px 输入框 + 联想层(曲库源行=音乐档、最近 4 词、输入即联想:音乐=上次搜索结果过滤前 6 行、电台=电台卡过滤);点最近词=填入即按档提交(音乐走壳层 `RouteSearchAsync` 落在线搜歌页,电台落电台页并把词填进站点筛选);点联想结果=直接播放/开播(整结果列入队、该行起播,与结果页点行同一语义;电台走 `PlayStationById`);词超 4 字截断「...」展示、ToolTip 显全词;音乐最近词接搜索历史(SQLite),电台最近词会话内(原型同款不落盘);弹层点外部/Esc 收起(输入框按下事件以 handledEventsToo 接——内层 TextBox 会吃掉按下)。`MainWindow` TitleBar 挂 `MusicTitleSearchView`(Arc TitleBar 的 **CenterContent** 槽居中;该槽为 Arc 1.3.3 新查证),占位随档切换。i18n:`Search.ScopeMusic/ScopeRadio/Titlebar*Placeholder/CatalogSource/Suggestions/NoSuggestion` 中英两份(gen-loc-keys 再生成)。内容顶栏搜索框保留,至 M159 内容精简批一并收口。测试:Music.Tests +10(TitleSearchViewModelTests:默认档与曲库源首项/双档提交路由/最近 4 词与超 4 字截断/音乐历史跟随/联想过滤/点行播放总线事件(整列入队该行起播)/弹层空态/切档换血),UiTests +3(标题栏簇:点输入框弹层含曲库源与最近词/输入联想并点行直接播放/切电台档收曲库源行+占位切换)。
- **M158(本批):侧栏精简与设置迁移(原型定稿:扁平四项)**——`MusicSidebarItems` 重构:组标签「音乐」「我的音乐」与本地曲库/我的歌单/在线电台三入口删除,侧栏只剩 首页/最近播放/我的收藏/**设置(⚙,文案复用 Shell `Nav.Settings`,标题栏齿轮并入)**,「收藏电台」动态区保留;曲库/歌单/电台页保留(入口=首页快捷卡+标题栏搜索),`CurrentAction` 映射不变(落在已撤入口的页面没有一行亮);`RunSidebarAction` 加 `shell:settings` 路由(`ShellNavigation` 剥 `action:` 前缀后为 `shell:settings`);`SyncSidebarHighlight` 设置页亮 ⚙ 行;`MainWindow` 标题栏齿轮删除。**Snaps 对齐新壳**:设置键断言改侧栏 ⚙ 行、电台/曲库入口断言改走导航语义(顺带修既有隐患:`RunSidebarAction` 收剥前缀键,旧断言传全键静默不路由)、异步落位改轮询等待。测试:MusicSidebarItemsTests 重写(扁平四项顺序/图标/设置文案用 Shell 资源/三入口断言已撤/CurrentAction 全表),UiTests +1(SidebarUiTests:产品壳侧栏四行标签与顺序、点 ⚙ 进设置页且设置行亮、回首页首页行亮——高亮断言按最终态 WaitUntil 轮询,规避异步高亮的即时读竞态)。
- **M159a(本批):内容页与搜索页精简 + 面包屑按页显隐 + 顶栏搜索框收口(原型定稿)**——六内容页:眉题/大标题/介绍段删除(首页另删 tagline 与「快速进入」标题,保留探索更多;最近播放删排序与播放明细键及明细块,列表恒按最近播放(`SortTracks` 固定时间降序,MusicRecentViewModelTests 收口为摘要+装载两用例);曲库删 Tab 行重扫键,统计卡与 Tab 保留;歌单删头三件保留导入 M3U;电台删眉题标题,介绍段保留);搜索页:头三件/来源芯片/搜索历史区/说明行删除,推荐歌手引导区保留,**assist 语义=标题栏框文本为空**(开屏自动搜不打扰,与 M155 同款;`TitleSearchViewModel.OnTextChanged` 同步 `Search.SearchBoxText`,assist 显隐与结果页逐字过滤与旧顶栏完全一致;空词回车=清空搜索回开屏),`MusicSearchViewModel` 补 `ShowSearchAssist` 通知(随 SearchQuery/框文本变化广播,修 UI 绑定停旧值的静默失联);面包屑:`MusicAppViewModel.ShowCrumb`(内容页与设置页不显示,详情页与播放中心保留)+`MusicTopBar` 收口为纯面包屑(搜索框/SearchWidth/回车处理删除,新增 ShowCrumb 属性)。测试:TopBarSearchUiTests 收口为标题栏提交语义(Enter 真搜+记历史;逐字过滤语义由标题栏联想层承接,删顶栏过滤用例),SearchPageUiTests 重写(推荐芯片点击换歌手、VM 态高亮、引导区随搜收起/清框恢复;来源/历史用例删除——语义由标题栏弹层承接),HomePageLayoutUiTests 去 tagline 断言,InputFrameUiTests 改指标题栏输入框(圆角 10),CardLayoutUiTests 电台工具条改与介绍段左对齐(页头三件套已删),NarrowShellUiTests 四用例去顶栏搜索框断言、面包屑断言改内容页不显示,MusicUiShell 加 `TitleSearch`+`ShowCrumb`,MusicUiWindow.SearchBox 迁标题栏输入框,MusicTestShell 挂标题栏搜索簇。
- **M159b(本批):设置页精简(原型定稿:页头三件删除,卡=外观单选/AI/关于 + 本机模型/MCP)**——`MusicSettingsView`:页头三件(SETTINGS/设置/简介)删除,只剩右上「← 返回」;音乐库/在线音源/播放三张随库卡整体删除(HasLibrary 门控与 AttachLibrary/DisposeLibraryCards 随之删除,`MusicAppViewModel.OnLibraryOpenedAsync` 不再挂卡);本机语言模型卡与 MCP 卡保留(共享层 LocalLlm/McpSection + 保存键);`AppearanceCard` 循环键改**单选 API**(`IsDarkTheme/IsLightTheme/IsChinese/IsEnglish` 键面 + `SetThemeCommand/SetLanguageCommand` 即点即效、同值空操作、Dispose 后不监听),`AppearanceCardView` 两行单选(SettingRow.Action 槽 + rowopt 样式:文字+左侧小圆点,选中染品牌色)。测试:MusicSettingsViewModelTests 收口(外壳级卡恒在+返回目标),AppearanceCardTests 重写为单选语义 9 用例,SettingsPageUiTests 重写(返回/主题单选跟随别的入口/语言单选交给外壳/五卡卡序与两列-单列/行高贴内容;播放模式与桌面歌词键面用例随卡删除),删 LibraryCardTests/SourcesCardTests/SourceAddFormTests/PlaybackCardTests/SourcesCardUiTests 五个随卡测试文件,Snaps 外观段改单选点击、在线音源卡段删除、AI 卡段补进设置页导航。全量:Music.Tests 587/587、UiTests 125/125(并行偶发 Search503 单跑复绿)、CMusic.App.Tests 13/13、Checks 全过、Snaps 退出 0、0 ✗。
- **M160(本批,定稿迁移收口):i18n 死键清理 + 98% 核对(逐条见下)+ 遗留小差异收口**——①i18n:删除 90 个死键(本轮删掉的 UI 所引用;en-US/zh-CN 同步,gen-loc-keys 再生成,I18nParity 平齐);②**98% 核对表**(原型定稿 3283f2f + 4fe0052 洗牌语义,逐条):标题栏居中搜索簇(双单选+200px 框+CenterContent 居中)✓ / 联想层(曲库源行+最近 4 词+截断 ToolTip+输入即联想)✓ / 点最近词填入即搜、点结果直接播放 ✓ / 曲库源十源默认 QQ 音乐、请求与起播同 id ✓ / 来源列全局移除(6 列)✓ / 侧栏扁平四项+收藏电台 ✓ / 六内容页标签与按钮清理 ✓ / 搜索页只剩推荐引导区与结果三态 ✓ / 设置页页头三件删除+五卡(外观单选/AI/关于/本机模型/MCP)✓ / 面包屑内容页与设置页隐藏、详情与播放中心保留 ✓ / 顶栏无搜索框 ✓ / **洗牌袋语义**(原型 4fe0052:队列替换与插播重置袋子、自动连播保留)= 产品 `PlaySequence` 既有语义(袋长锚定队列长度,任何队列变化即 Rebuild,连播不变长不重洗)✓ 无需改;③遗留小差异收口:侧栏状态行移除(P1 #3 ✓)、播放条队列/播放中心改纯图标(P1 #4 ✓,ToolTip 保留)、迷你曲信息点击展开播放中心核实为已有(P1 #12 ✓);Snaps 对齐(PlayerUiTests/Snaps 改按图标找纯图标工具键、Checks i18n 探针改用 Settings.AppearanceSection)。测试(蓝屏两次中断后改分工程串行跑,避开长时高并行负载):13 工程全绿(Music 587 / UiTests 125 / Shell 56 / Infrastructure 95 / Architecture 33 / CMusic.App 13 / Gallery 13 / 其余 41)+ Checks 全过 + Snaps 0 ✗。剩余已知差异(不属于本定稿):浅色模式视觉层(P3)、滚动条主题化(P1 #5)、本机模型为独立卡 vs 原型 AI 卡内一行(共享层组件形态,记 §四)。
- **M161(本批):侧栏对齐原型定稿 v2(用户重构版)+ 首页在线推荐**——用户在原型上重构侧栏:恢复「音乐空间 / 我的音乐」两分区(音乐空间=首页 / **发现音乐**(搜歌改名) / 在线电台;我的音乐=本地曲库 / 我的歌单 / 我的收藏 / 最近播放),⚙ 设置移到侧栏底部(AI 助理入口之下,nav-settings 分隔线);移动端 Tab 五枚改四枚(首页 / 曲库 / 电台 / 设置,搜歌 Tab 撤——搜索唯一入口在标题栏);`MusicSidebarItems.Build` 按新结构重建(SearchAction 文案改 `Sidebar.Discover`),`MusicSidebarView` side-bottom 加 nav-settings 设置行(Tag=`action:shell:settings`,走 ShellNavigation 同一管线,补 Click="OnNavClicked"),`MusicMobileTabs` 五改四(Search 移除,CategoryOf/CurrentKey 同步),`ProductShellView` Tab 条 UniformGrid 五列改四列;`MusicHomeViewModel` 落地用户拍板的**在线推荐**(方案 A + GD 曲库源):本地精选不足 5 时按当前曲库源检索默认推荐歌手歌曲,`OnlineRecs` 复用搜歌行(懒加载封面/在线起播/整列入队该卡起播),骨架态 + 失败静默回落空态提示行;并修 **Reload 跨线程集合变更 bug**(自动重扫在后台线程发布重载事件 → ItemsControl 重复实化,即用户截图快速卡双排的根因;按 `Application.Current` 判别运行时:真应用后台线程投递回 UI 线程,纯单测就地执行)。i18n:`Sidebar.MusicSpace/MyMusicSection/Discover`、`Home.OnlineRecs/RecsEmptyHint` 中英两份(gen-loc-keys 再生成)。测试:MusicSidebarItemsTests 重写(两分区顺序/发现音乐文案/CurrentAction 全表/设置行 Tag),MusicMobileTabsTests 与 MusicTabBarViewModelTests 改四枚(Search 移除、曲库页归曲库 Tab),MusicHomeRecommendTests +5(空库拉取默认 QQ 音乐/点卡整列入队该卡起播/本地足够不拉/无源与不可达回落空态),SidebarUiTests 重写(七行新顺序+⚙ 底部行进设置页+行高亮跟随)。全量:Music.Tests 592/592、UiTests 125/125、Checks 全过、Snaps 0 ✗。
- **M162(进行中,2026-12-06):视觉打磨层**——对齐原型 refinement CSS(263–380 行块)与 accessibility/warm-light 块(382–425 行块)。已提交三批:①曲目行定稿(MinHeight 58、内边距 10,12、缩略图 38×38 圆角 8)+ 侧栏导航激活态(左缘 2px 品牌色内嵌条 + 行选中底色)(e454551);②播放条封面 48×48 圆角 9 + 柔和投影;播放键投影因 Arc Button 无 BoxShadow 属性维持品牌色圆形主键观感(cf48531);③内容区双层径向环境光晕(CViewAmbientTopRight/BottomLeft,IsHitTestVisible=False),浅色画刷对齐原型 body.light window-frame(右上 #FFE6EC 62% 渐隐、左下 #E9EDF8),深色保持弱透明度(78579fb)。本批收口:浅色令牌暖调同步(发现:原型 body.light 双令牌块,产品停在 144 行废弃值,见 §四)+ 契约测试改合并读取、进度条悬停拇指、快捷卡/专辑卡悬停位移、滚动条主题化(P1 #5)。

## 二、产品待对齐原型(下一批里程碑,按优先级)

### P1 行为闭环(仅剩一项)
1. **滚动条**(P1 最后一项):原型默认隐藏、滚动 / 悬停 / 聚焦浮出细滑块(8px 圆角、无轨道底色,`.sb-show` 状态类由滚动/悬停/聚焦驱动,深色 `--player-line` 浅色 `--bar-track` 悬停加深);产品各处 ScrollViewer 的滚动条样式待核对统一(深浅两套都要跟主题)。

(2026-12-06 清理:已完成的 1–4 号——播放失败行内标记 M147、队列拖动 M146、侧栏状态行移除 M160、播放条纯图标 M160——条目删除,完成记录见 §一。)

### P3 视觉与版式
2. **浅色模式视觉层(M162,进行中)**:已落——环境光晕(窗口右上粉晕/左下冷调,78579fb)、曲目行定稿尺寸(MinHeight 58/缩略图 38 圆角 8,e454551)、侧栏导航激活态(左缘 2px 品牌色内嵌条,e454551)、播放条封面 48×48 圆角 9 + 投影(cf48531)。待落——
   - **浅色令牌暖调同步**:原型 `body.light` 现有两段令牌块(144 行旧冷调蓝灰、383 行新暖调绿灰,同特异性后者生效),产品 CMusicThemePreset 与 CViewPalette 浅色全停在 144 行废弃值上;契约测试 `VariablesOf` 只读第一块所以要同步改「按文档序合并所有块(后者逐键覆盖)」,再把两份浅色字典对齐 383 行。
   - 进度条悬停拇指(原型 `.bar i:after` 10px 圆点悬停浮出)、快捷卡/专辑卡悬停位移(-2px + 投影)、播放键/控制键悬停缩放(1.08)、设置卡浅色投影。

## 三、已知债与排查项

- **相纸胶片墙偶发 `ObjectDisposedException`**:启动首扫竞态,重跑即消;Snaps 首跑再现过两次(2026-12-04)。排查 `ThumbnailRenderer`/胶片墙初始化与窗口关闭的时序。
- **CI 不跑全量 `dotnet test`**:只构建 + Checks + Architecture.Tests。计划:CI 增加全量 `dotnet test CView.slnx`(约 6 分钟);三产品矩阵机时待评估。
- **Checks/Snaps 迁 xunit**:用户已拍板方向、等迁移时机;迁移前不再往 Checks/Snaps 添加新检查(2026-12-04 已发生两处 Snaps 陈旧断言漏改,起因即双轨)。
- **原型没有仓库内自动化**:`CMusic.md` 曾写「jsdom 无头冒烟 47 断言随原型维护」,脚本在仓库外临时目录,已无法复跑;本批查出的加载崩溃、`hidden` 失效等没有任何测试覆盖,产品契约测试只读原型的两个变量块。计划:入库一份最小冒烟(Node 内置 test runner + jsdom:加载无异常 + 关键渲染断言),并入 Checks。
- **移动端(Android/iOS)**:首次启动无欢迎页(加不了音乐文件夹);桌面歌词/浮窗在移动布局的形态未定义。专项待排期。
- **`AiViewModel` 862 行**(2026-12-06 复核,原 821):对话循环/审批/ask_user 已拆出三件;若继续膨胀,下一步拆「审批闸门」与「循环」。

## 四、原型↔产品差异清单(待拍板)

**原型没有、产品多出(默认保留)**:详情页「重命名歌单」、播放页「音效」键、侧栏次级行(添加本地音乐/在线源)、AI 整页面板、回复轨迹/重新生成/状态行、审批卡留痕(已批准/已拒绝)、结果卡 6 行上限、专辑/歌手/歌单/电台也出结果卡。
(2026-12-04 核对:此前列在这里的曲库页「最常听」Tab、「导入 M3U」、最近播放「明细」、桌面歌词锁定 / 字号、本机模型配置、AI 接口配置表单,原型里都有,已移出。)
(2026-12-05:「删除音源」与「MCP 卡」已补进原型——设置页音源行「移除」走 remove_radio_source 审批闸门;设置页新增 MCP 服务卡与确认弹窗版式。移出本清单。)

**待拍板(2026-12-04 新增)**:
- ~~**AI 审批档**~~:已拍板并落地(M149,2026-12-05)——产品默认档由产品清单声明(`brand/*/product.json` 的 `defaultAiApproval`,卡带 = highrisk,另两产品未声明 = each 不变),`play_music` 维持普通风险;原型闸门改按产品风险分级(「每次询问」全问、「高危询问」只问 add / remove_radio_source、「自动」不问),与产品 `AiPolicy.ShouldAsk` 同一规则,原型默认档保持「高危询问」。

(2026-12-06 核对清出两条已过时项:①「重新扫描的位置」——M159a/M159b 删产品 Tab 行与设置页重扫键、原型定稿批删曲库工具行,两侧现在都没有手动重扫入口(自动重扫同一语义);②「示例专辑命名」——只涉原型演示数据,产品精选本就来自本地曲库,不再是差异。)

**本轮核实「产品本就闭环、无需跟进」**:单曲循环播完重播(OneLoop 自然结束重播当前)、搜索历史闭环(去重置顶上限 10 + SQLite + 清空)、M3U 导入真解析(M108)、导出歌单真写 .m3u(M47 SaveFilePicker)、电台输入即筛(StationFilter 即时重载)、播放队列移除/下一首播放/清空语义(移除与下一首已有,清空本批补)、添加到歌单库级去重(ON CONFLICT DO NOTHING,本批补反馈文案)、搜索来源芯片(产品语义=查询范围选择,与原型「结果过滤」不同,判定保留产品语义)。

**原型有、产品待补**:见 §二;「检查更新」(缺更新源,暂只显版本)。

**浅色令牌双块(2026-12-06 发现,M162 收口)**:原型 `body.light` 有两段令牌块——144 行旧冷调蓝灰(基线)与 383 行新暖调绿灰(44a913f「warm light palette」追加,同特异性后者逐键生效)。产品 `CMusicThemePreset` 与 `CViewPalette` 浅色值全部对齐的是 144 行废弃值;契约测试 `PrototypeStyleSheet.VariablesOf` 只取第一个匹配块,所以一直绿但没有对上实际渲染。收口:读取改按文档序合并全部同名块(模拟 CSS 级联),两份浅色字典对齐 383 行。

**定稿迁移(M155–M161)遗留微差(2026-12-06 记)**:①本机大模型:原型并入 AI 卡一行,产品为独立卡(共享层 LocalLlmSection 组件形态,三产品共用)——观感等价,保留;②搜索页面包屑文案:原型 viewNames.search=「搜索」,产品沿用注册表名「在线搜歌」;③电台页介绍段:原型定稿保留(与多数内容页删介绍不同,系用户点名保留);④首页在线推荐卡:点卡 = 整列在线歌入队、该卡起播(与搜索结果行同语义),非单卡单播——原型点击行为按此对齐过。

**行为差异(有意为之)**:搜索结果仍来自演示集(原型)/真实源(产品);播放队列拖动=原型、↑↓ 键=产品(同一闭环);窗口键=真窗口(产品)/模拟(原型);「下一首播放」两边都不去重(产品 `InsertNext` 直接 Insert),一致。

## 五、节奏与验收

- 一个完整逻辑 + 单测 + 界面自动化(涉及交互时)即 commit+push,不等「继续」。
- UI 交互必须过无头 UIA(`CView.Modules.Music.UiTests`);视觉档位另截三档图人工核对。
- 原型改动只动 `design/`,产品跟进另起里程碑;两边行为差一版就记进 §四,收口时统一拍板。
- 原型每次改动后跑自检(内联脚本 `node --check` + 浏览器实测),改了视觉要深浅两套、三档宽度各看一眼;「点验通过」只对当时落库的那一版负责。
