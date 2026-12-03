# CMusic 桌面体验重设计原型

独立静态交互原型，用于确认 CMusic 桌面端的信息架构和视觉方向，不依赖 Avalonia 运行时，也不修改现有业务代码。

## 预览
直接打开同目录的 `index.html`，使用桌面浏览器查看。原型按桌面软件窗口设计：完整窗体边框、应用标题栏、菜单、系统窗口控制按钮、内部导航与内容区域，以及窗口内的常驻播放控制条。

## 页面与模块
- 音乐馆：首页精选、快速入口、最近播放
- 在线搜歌：统一搜索入口、来源区分
- 播放中心：沉浸式唱片视觉、歌词/队列切换入口
- 底部播放条：播放控制、收藏、队列与播放中心入口
- AI 音乐助理：对话浮窗与现有音乐工具能力说明

## 交互边界
歌曲、封面和搜索结果为演示数据；播放、搜索与 AI 回复为交互模拟，不连接真实音乐源或模型。AI 能力文案以当前代码中的音乐工具为依据：`search_music`、`list_radio_stations`、`music_stats`、`music_albums`、`music_artists`、`list_favorite_tracks`、`play_music`、`toggle_favorite_music`、`add_radio_source`、`remove_radio_source`。

确认视觉方向后，再映射到 Avalonia 正式界面。
