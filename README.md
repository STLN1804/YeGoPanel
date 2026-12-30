# YeGoPanel

YeGoPanel 把常用应用、网页和全屏时钟放进 Windows 桌面组件。上课时可以一键打开时钟，按 `L` 收起工具栏，按 `Esc` 逐层返回桌面。

![YeGoPanel 液态玻璃时钟，极光主题](docs/clock.png)

## 开始使用

1. 在 [Releases](https://github.com/STLN1804/YeGoPanel/releases) 下载 Windows x64 压缩包，解压到固定目录。
2. 打开 `YeGoPanel.exe`。首次启动会在桌面显示快捷组件，托盘里也会出现图标。
3. 单击组件的「全屏时钟」或双击托盘图标。在时钟中按 `S`，选择主题、显示器、时间格式及是否显示秒数、农历和今日进度。
4. 右键托盘图标可以新建组件、切换主题或退出整个程序。删除最后一个组件后，也能从这里重新添加。

支持 Windows 10 / 11。程序使用 Windows 自带字体。若开启了开机启动，移动程序目录后请在设置里重新开启该选项。

## 桌面组件

拖动标题栏或空白处移动组件。点加号添加应用、网页或时钟，右键按钮可以删除它。右键组件空白处可以切换置顶状态。

最多可创建 12 个组件，每个组件最多放 8 个按钮。全屏时钟下方的快捷栏独立管理，最多放 10 个入口。

## 时钟快捷键

| 按键 | 操作 |
| --- | --- |
| `1` / `2` / `3` | 切换待机、翻页、液态玻璃时钟 |
| `T` | 循环切换极光、暮光、深海、鎏金、石墨主题 |
| `S` | 打开设置 |
| `F11` | 切换全屏和窗口模式 |
| `L` | 进入纯净模式，隐藏工具栏和闲置光标 |
| `Esc` | 关闭当前弹窗或设置，退出纯净模式，再按可收起时钟 |

纯净模式用于展示，任何人都可以按 `Esc` 退出。

## 命令行

在解压目录打开 PowerShell。以下命令也可以写入 Windows 快捷方式的目标栏。

```powershell
.\YeGoPanel.exe --clock
.\YeGoPanel.exe --style glass --theme ocean --windowed
.\YeGoPanel.exe --style flip --lock
.\YeGoPanel.exe --settings
```

`--style` 支持 `standby`、`flip` 和 `glass`。`--theme` 支持 `aurora`、`sunset`、`ocean`、`amber` 和 `graphite`。程序已在托盘运行时，再次启动会把参数传给现有实例。

## 数据和隐私

默认数据目录为 `%LOCALAPPDATA%\YeGoPanel`，也可在「设置 → 关于」中打开。可用环境变量 `YEGOPANEL_DATA_DIR` 指定其他目录。

- `settings.json` 保存组件位置、入口和显示偏好。升级时先退出旧版本，备份原数据目录，再把旧版的设置和 `icons` 复制到新目录。已有新配置时请先备份。旧版若开启了开机启动，请先在旧版中关闭。
- `icons` 缓存应用和网站图标。添加网址或首次加载未缓存的网站时，程序会访问站点首页及其图标链接。
- `log/error.log` 可能包含本机路径或网址。提交问题前请检查日志中的个人信息。
- 恢复默认设置会清除自定义组件和快捷入口。遇到损坏的 JSON，程序会尝试把原文件备份为 `settings.corrupt-*.json`。

## 液态玻璃效果

桌面组件依据窗口所在的物理坐标截取系统壁纸对应区域，支持填充、适应、拉伸、居中、平铺和跨屏。全屏时钟从当前主题背景取样。着色器在圆角边缘加入折射、色散和两侧高光，面板中央保留背景原有位置。

组件只读取系统壁纸文件，不截取其他窗口内容。动态壁纸、每台显示器单独设置不同壁纸等情况下，背景可能无法完全对应。读取失败时使用主题渐变。时钟的动态背景采用快照，玻璃中的光晕不会逐帧跟随。

## 从源码构建

在 Windows 安装 [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)，然后在仓库根目录执行以下命令。

```powershell
dotnet build YeGoPanel.csproj -c Release
dotnet run --project YeGoPanel.csproj -- --windowed --style glass
```

着色器字节码已包含在源码里。修改 `Shaders/LiquidGlass.hlsl` 后，先使用 Windows 自带的 D3DCompiler 重新编译，再构建应用。

```powershell
.\Shaders\Compile.ps1
dotnet build YeGoPanel.csproj -c Release
```

运行测试时会创建独立的临时配置。第二条命令需要交互式桌面，会短暂显示组件和全屏窗口。

```powershell
dotnet run --project tests -c Release
dotnet run --project tests -c Release -- --windows
```

生成包含运行时的 Windows x64 版本。

```powershell
dotnet publish YeGoPanel.csproj -c Release -r win-x64 --self-contained true -o publish
```

## 作者与贡献者

| [<img src="https://github.com/STLN1804.png?size=128" width="64" alt="STLN1804">](https://github.com/STLN1804) | [<img src="https://github.com/RoyGQQ.png?size=128" width="64" alt="RoyGQQ">](https://github.com/RoyGQQ) |
| :---: | :---: |
| [STLN1804](https://github.com/STLN1804) | [RoyGQQ](https://github.com/RoyGQQ) |

## 许可与反馈

项目采用 [MIT 许可证](LICENSE)。

欢迎在 [Issues](https://github.com/STLN1804/YeGoPanel/issues) 报告问题。显示异常时请附上 Windows 版本、显示器分辨率、缩放比例、壁纸显示方式和复现步骤。
