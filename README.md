<div align="center">

# 桌面管家 · Desktop Butler

**超级人性化的 Windows 桌面小工具：底部 Dock、毛玻璃收纳挂件、桌面文件整理，加一套自己画的界面。**

不用装、不用配环境、没有广告、没有弹窗推广。单个 exe，双击就跑。

![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-1677FF?style=flat-square)
![.NET Framework](https://img.shields.io/badge/.NET%20Framework-4.x-512BD4?style=flat-square)
![Dependencies](https://img.shields.io/badge/dependencies-0-00B42A?style=flat-square)
![License](https://img.shields.io/badge/license-MIT-FF9A2E?style=flat-square)

[下载 exe](../../releases/latest) · [使用说明](使用说明.md) · [从源码编译](#从源码编译)

</div>

## 它解决什么问题

Windows 只有一条任务栏，图标一多就摊成一片；常用的十几个程序和临时下载的文件混在一起，找东西全靠眼扫。

这个工具把"常用程序"和"桌面文件"拆成两条独立的路：**常用程序进底部 Dock**，鼠标一划就到，不占桌面；**桌面文件进右侧挂件**，按类型丢进格子，桌面自然干净。

下面每个功能都配了实机截图，看一遍就知道它长什么样。

## 功能

### 1 · 控制面板：一个开关管三个模块

双击 exe 或者托盘图标打开。三个模块各有一张卡片和一个开关，开关是"当前是否在跑"的实时状态；外观一行是 6 套配色，点一下整套换（面板、Dock、挂件一起变）。

<p align="center"><img src="screenshots/panel.png" width="380" alt="控制面板"></p>

- 「全部启动 / 全部停止」一次带走三个模块，右下角「请我喝一杯」是捐赠入口，不点也不影响任何功能
- 面板右上角关掉只是收进托盘，程序继续跑；要彻底退出用「退出」
- 托盘右键也能单独开关：桌面文件整理 / 右侧整理挂件 / 底部 Dock
- 可以设成开机自动启动（写 HKCU 的 Run 项，不装服务、不需要管理员）

### 2 · 底部 Dock：左边常驻，右边候选

左半边是手动挑出来的常驻程序，右半边自动收拢桌面上剩下的快捷方式。分区不是摆设：把候选区的图标往左拖，它就变成常驻；往 Dock 外拖，直接移除。

<p align="center"><img src="screenshots/dock.png" width="720" alt="底部 Dock"></p>

- 悬停 0.24 秒在图标正上方弹出名牌，底色跟当前主题一套配色（深色主题是深色玻璃，浅色是白色玻璃），鼠标穿透不挡点击
- 快捷方式的目标被卸载了，下次启动自动清理这条死链，不会点出一个报错框
- 图标太多时自动进入滚动，滚轮一格滑一个位置，不会把 Dock 撑到屏幕外
- 可以设成贴边自动隐藏：鼠标离开 2.5 秒沉到屏幕下方只留一条 7px 边，碰到屏幕底边立刻升起
- 有窗口压住它超过 45% 时也会自己沉下去，不挡你干活

右键菜单把所有常用操作都摆出来了，包括"被窗口遮挡时自动隐藏""不用时自动沉下去""开机自动启动"这几个开关：

<p align="center"><img src="screenshots/dock-menu.jpg" width="760" alt="Dock 右键菜单"></p>

名牌长这样，同一软件的不同版本靠它分辨：

<p align="center"><img src="screenshots/nametag.png" width="520" alt="悬停名牌"></p>

### 3 · 右侧挂件：把文件拖进格子

贴屏幕右缘的一条收纳栏，展开后是毛玻璃面板，按"项目文档 / 图片 / 压缩包 / 视频素材 / 设计稿"分好格子。把桌面上的文件直接拖进去，它就归到对应位置；面板底部「一键整理」把剩下的全部归位，「撤销」退回上一步。

<p align="center"><img src="screenshots/widget.jpg" width="320" alt="右侧收纳挂件"></p>

- 毛玻璃是用当前桌面背景实时抓屏 + 模糊做出来的，不是贴图，换壁纸它也换
- 面板宽高可以拖边调整，记住上次的尺寸
- 被别的窗口压住时不会硬弹出来抢焦点，会让开再展开
- 支持滚轮浏览，「最近一周」会把新文件单独列出来

<sub>这张是演示数据（文件夹名已改成通用名），界面本身和实际运行完全一致。</sub>

### 4 · 桌面文件整理：按类型归档，能撤回

按扩展名归类、按日期归档。整理完会写一份记录到 `logs\`，最多能往回退 5 步 —— 手滑点错不用去回收站里翻。

<p align="center"><img src="screenshots/organize.png" width="680" alt="桌面整理"></p>

- 「撤销整理」一步一退，退完的步骤会改名成 `_已撤销.log`，不会被重复撤回
- 整理前可以先看「布局方案」，决定按类型还是按时间分文件夹
- 「回桌面」直接从整理窗口跳回桌面，不用最小化一堆窗口
- 只动桌面上的文件，不递归、不碰别的目录

### 5 · 捐赠窗口（可选）

工具一直免费。要是它帮你省了点时间，弹窗里有两张收款码，扫不扫随意。

<p align="center"><img src="screenshots/donate.png" width="440" alt="捐赠窗口"></p>

> 仓库里的 `src/qr-alipay.png`、`src/qr-wechat.png` 是作者的收款码。你要编译自己的版本，换成自己的图重编即可；不想显示这个入口，删掉 `src/Suite.cs` 里 `PillButton donate = ...` 那一段就行。

## 下载

1. 打开 [Releases](../../releases/latest)
2. 下载 `桌面管家.exe`
3. 双击运行。第一次会在系统托盘出现图标，右键可以打开控制面板

系统要求：Windows 10 / 11（x64），.NET Framework 4.x —— 系统自带，不用额外装。

程序把配置写在 `%LOCALAPPDATA%\DeskTidy\`（Dock 列表、主题、是否开机自启等），删掉这个文件夹就是恢复出厂。

## 从源码编译

不需要 Visual Studio，用 Windows 自带的 `csc.exe` 就够：

```powershell
# 在仓库根目录
.\build.ps1
```

脚本会自动找 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`，产出 `桌面管家.exe`。

手工编译对照：

```powershell
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 `
  /main:DeskSuite.Program `
  /win32icon:src\app.ico /win32manifest:src\app.manifest `
  /resource:src\app.ico,DeskSuite.AppIcon.ico `
  /resource:src\qr-alipay.png,DeskSuite.QrAlipay `
  /resource:src\qr-wechat.png,DeskSuite.QrWechat `
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
  /out:桌面管家.exe `
  src\Program.cs src\Widget.cs src\Dock.cs src\Suite.cs src\FlatDialog.cs src\Donate.cs
```

## 目录结构

```
desktop-butler/
├─ src/
│  ├─ Program.cs      桌面文件整理主窗口（按类型归档、撤回、回桌面）
│  ├─ Widget.cs       右侧毛玻璃收纳挂件
│  ├─ Dock.cs         底部 Dock（常驻/候选分区、拖拽换区、悬停名牌）
│  ├─ Suite.cs        控制面板、托盘、主题、开机自启
│  ├─ FlatDialog.cs   自绘扁平提示框（四态、投影、键盘操作）
│  ├─ Donate.cs       捐赠窗口（双收款码卡片）
│  ├─ app.ico         图标
│  └─ app.manifest    DPI 感知声明
├─ screenshots/       README 里的截图
├─ build.ps1          一键编译
└─ 使用说明.md         完整功能说明
```

## 已知限制

- 只在 Windows 10 22H2 / Windows 11 上验证过
- 多显示器、各屏缩放比例不同时，Dock 的贴边位置可能偏几十像素
- 没有代码签名，首次运行 SmartScreen 会提示"未知发布者"，点"更多信息 → 仍要运行"
- Dock 的图标是从快捷方式里提取的，个别 UWP 应用可能取不到图标

## 反馈

有 bug 或者想要的功能，开个 [Issue](../../issues) 就行。用着顺手的话，点个 Star ⭐ 是对这个项目最直接的鼓励。

## License

[MIT](LICENSE) © 2026
