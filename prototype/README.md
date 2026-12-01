# Dynamic Player — M0 可运行原型（WinForms）

> **最终路线（2026-11-30 调整）**：本轮交付改为 **C# WinForms 便携版 + GitHub Releases**，不再本地安装 Tauri / Visual Studio Build Tools，也不做开始菜单和安装器。Tauri 仅作为未来可选，建议在 CI/远程 Windows 构建。SMTC 数据层、四态、动效方向与任务书一致。

## 运行

- **推荐先试**：直接双击 `DynamicPlayer.exe`（已是窗口程序，不会弹控制台）。顶部中央应出现一枚黑色胶囊。
- 如果没看到胶囊：查看同目录的 `prototype.log`；详细日志会记录视图切换和封面加载。

> **本机注意**：项目目录带有 Low 完整性标签（沙箱环境遗留），Windows 不会为这个目录下的程序保存托盘设置。本机请用 `tools\deploy-runtime.cmd` 把 `DynamicPlayer.exe` 和 `Windows.dll` 部署到同级的 `DynamicPlayerRuntime` 目录，根目录的 `Dynamic Player.lnk` 已指向那里。
- 退出：托盘菜单 → **退出**。

> 原型窗口是置顶、无边框、不抢焦点的；点击胶囊不会把你正在用的窗口切走。

## 操作

| 操作 | 效果 |
|---|---|
| 左键胶囊 | 展开 / 收起控制台 |
| 右键胶囊 | 预览“切歌翻牌”卡片（调试用；真实切歌也会自动触发） |
| 控制台按钮 | 上一首 / 播放暂停 / 下一首；播放/暂停带 Uiverse 切换动画 |
| 点控制台外 | 收起控制台（透明全屏捕获层；已验证窗口消息） |
| 托盘 | 右键：设置… / 退出；双击：显示 / 隐藏 |
| 托盘图标 | 右下角通知区；可能被折叠到 `^` 里。黑底白波形图标，右键设置，双击显示/隐藏 |

> 托盘图标找不到时：点任务栏右下角的 **^**（显示隐藏的图标），找黑底白波形图标；右键 → **设置…**。Windows 11 可在「任务栏设置 → 其他系统托盘图标」里把它固定。也可以直接运行 `DynamicPlayer.exe --settings` 或双击 `settings.cmd`。

## 已实现

- 读取 Windows SMTC：标题、歌手、封面、播放状态、时间轴。
- 四态：Idle 72×24 / Compact 200×32（隐藏进度条时 72×32）/ Expanded 300×150 / TrackChange 236×270。
- 封面取主色、5 根 WASAPI 回环实时频谱（分频段自动增益；回环不可用时退回会话峰值/程序化动画；暂停时缓缓落平）、进度/时间、切歌翻牌、展开/收起动画；黑白/低饱和/纯黑封面的波形回灰白 `#DEDEE4`。
- 置顶、不抢焦点、任务栏隐藏、托盘。
- 控制台展开时显示透明捕获层（只盖工作区，不含任务栏；延迟 300ms 显示、再 300ms 武装），点岛外自动收起。
- 托盘 Settings… 打开设置窗口：切歌卡片、深色背景描边、小条隐藏进度条、开机自启；设置写入 HKCU，开机自启写 Startup 文件夹（`DynamicPlayer.vbs`，不写 Run 键）。托盘图标改为黑底白波形，并在启动时弹一次提示。托盘菜单只保留设置 / 退出。
- 单实例 Mutex：二次启动不会双开；无歌手时标题/文字自动居中。
- 真实浏览器会话（B 站等）有封面/时长/进度；网易云当前不返回时间轴，进度会降级为占位/`--:--`。

### v0.2 验收反馈调整

- 整体缩小：紧凑态面积约原来一半，展开态更扁，卡片更小。
- 切歌翻牌改为**左右翻**（`scaleX`），不再是上下翻。
- 波形缩到 20×14、2px 柱，和进度条之间留出 8px 间距。
- 深色背景下自适应一圈 1px 淡灰描边；浅色背景只保留极淡边线。
- 控制台按钮命中区 44px；播放 28×22、暂停 24×22、上一首/下一首 24×18（三角形 R2.2 圆角，比暂停小）；展开时三键在固定位置淡入，不再随窗口高度下移；播放/暂停用 Uiverse 的 checkbox 切换动画（MIT，credit 见设计台代码）。
- 控制页曲名/歌手同为 15px 两行、行距 6px，文字块和右侧波形都与封面中线对齐；单行超宽时自动横向滚动（停留 1.2s，30px/s）。时间 11px，已播/剩余和进度条同一条中线。卡片标题 19px、歌手 13.5px 并下移。
- 控制页不再放设置齿轮；设置入口统一到托盘菜单（或 `--settings` / `settings.cmd`）。
- 控制页切歌会先放大成翻牌卡片，再缩回控制页；不再掉回紧凑态。
- 控制页/翻牌页切回紧凑态：360ms ease-in-out，内容先淡出成黑条、黑条收缩、紧凑内容再淡入；圆角同步插值，surface 固定尺寸不再逐帧重建。
- 窗口改为分层窗口（per-pixel alpha），圆角/描边/文字不再被 Region 硬裁出毛边。
- 卡片内边距从 20px 收到 14px，黑边更窄。
- 已安装 `motion-web` 技能（本地精简版；完整 references 待网络恢复后补全），动效按它的 token/手感原则调。

## 截图

- [Compact](screenshots/winforms-compact.png)
- [Expanded](screenshots/winforms-expanded.png)
- [TrackChange](screenshots/winforms-trackchange.png)
- [Settings](screenshots/settings-window.png)

截图是实际屏幕捕获，背景是当前桌面；不是设计稿合成。

## 已知限制（M0）

- 单实例二次启动目前静默退出，不唤起已有岛；`--settings` 独立打开设置时，正在运行的岛需重启才读到新设置。
- 托盘图标依赖 Explorer；找不到时用 `--settings` 或 `settings.cmd` 验收设置。
- 没有拖动、多屏/DPI 适配、完整设置页（目前是托盘设置窗口）；透明捕获层会吃掉展开后的第一次外部点击。
- 设置窗口也可用 `DynamicPlayer.exe --settings` 单独打开；开机自启写入 Startup 文件夹，不依赖 Run 键。
- 窗口尺寸变化是窗口级动画，不是容器形变；Tauri 不再作为本轮交付。
- 只覆盖注册了 SMTC 的应用；VLC / PotPlayer 等不会显示。
- 未签名；仅本机原型，不是安装包。

## 构建

- `build-app.cmd`：用系统自带 `csc.exe` 以 `/target:winexe` 编译 `DynamicPlayer.exe`（无控制台窗口），并嵌入 `assets\app.ico` 图标。
- `Windows.dll` 是 WinRT 元数据的 facade，必须和 `DynamicPlayer.exe` 放在同一目录；`build-app.cmd` 在缺失时会自动从 `WindowsFacade.cs` 重建。
- 主源码：`DynamicPlayerWinForms.cs`。

## 下一步

1. 把 `dist/DynamicPlayer-v0.1.0-win-x64.zip` 上传到 GitHub Release；根目录 README / LICENSE / 截图 / 图标已准备好。
2. 可选：拖动/多屏 DPI、NSIS/Inno 安装器（不加开始菜单）、Tauri 走 CI 构建，均不属于本轮交付。
