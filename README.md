# TEngine-Godot

用 C# 开发 Godot 游戏的客户端框架。一个可直接运行的星港示例串起了启动流程、场景切换、窗口、事件、Luban 配置和资源更新。熟悉 [Unity 版 TEngine](https://github.com/Alex-Rachel/TEngine) 的开发者可以从 `GameModule`、`UIWindow` 和 `GameEvent` 入手。

**0.4.0-rc1 · Godot 4.7.2 .NET · .NET 10 LTS · 已验证 Windows x64**

[快速开始](#快速开始) · [实现状态](#实现状态) · [未完成与限制](#未完成与限制) · [项目结构](#项目结构) · [更新方式](#更新方式) · [Luban 配置](#luban-配置) · [接入已有项目](#接入已有项目) · [验证与导出](#验证与导出) · [常见问题](#常见问题)

![星港示例的 Windows 导出包，主界面显示能量、采集按钮和场景入口](docs/harbor.png)

> 当前版本适合在 Windows 项目中试接和回归测试。默认使用官方 .NET 运行时，示例离线运行。LeanCLR 使用单独的实验构建。正式发行前请先看[商用上线评估](docs/Commercial-Readiness.md)。只需要资源管理、PCK 分包或下载器时，可单独使用 [Yooasset-Godot](https://github.com/Dazzling-Horizon/Yooasset-Godot)。

## 快速开始

安装 [Godot 4.7.2 的 .NET 版](https://godotengine.org/download/archive/4.7.2-stable/) 和 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)。源码已经包含生成的配置表、UI 绑定和资源运行库。运行示例无需 Unity、GDScript、Excel 或单独下载 Luban。首次还原 NuGet 依赖可能需要联网。

```powershell
git clone https://github.com/Dazzling-Horizon/TEngine-Godot.git
Set-Location TEngine-Godot
dotnet build GodotProject/TEngineGodot.sln
```

在 Godot 项目管理器中导入 [GodotProject/project.godot](GodotProject/project.godot)，等待导入完成后按 **F5**。也可以用 PowerShell 从仓库根目录执行下面的命令。将 `$godot` 换成本机 .NET 版控制台程序的完整路径，后文一直使用这个变量。

```powershell
$godot = 'C:\Godot\Godot_v4.7.2-stable_mono_win64_console.exe'
& $godot --headless --path GodotProject --import
& $godot --path GodotProject
```

### 第一次运行可以这样试

1. 点击「采集能量」，状态栏和能量计通过同一个事件更新。
2. 进入[游戏设置](docs/settings.png)，切换轨道线后点「暂时隐藏」。10 秒内重开会保留草稿，点右上角关闭会丢弃草稿。轨道线、音量和[中英文界面](docs/english.png)会保存到 `user://settings.json`，下次启动仍然有效。
3. 进入[训练场](docs/range.png)继续采集，再返回星港。两个场景各采集一次，默认会看到 `004`，星港贡献 1 点，训练场贡献 3 点。
4. 按 F3 打开[运行时面板](docs/debug.png)，再次按 F3 隐藏。面板每秒更新四次，不拦截鼠标操作。按 F4 依次查看日志、资源引用并关闭面板。

## 实现状态

下表的“已验证”指当前 Windows 样例或自动化测试已覆盖相应路径。功能范围以源码和[验收记录](docs/Readiness.md)为准。

| 模块 | 已有行为 | 入口或复验方法 |
| --- | --- | --- |
| 模块、流程、状态机 | 注册与依赖检查、优先级更新、反向退出、可取消启动步骤、失败重试、泛型 FSM | [核心模块](GodotProject/addons/tengine/Core) · [启动流程](GodotProject/Game/GameEntry.cs) |
| 事件和计时器 | 字符串与整数事件、接口事件代码生成、订阅释放、一次和循环计时、暂停与恢复 | [GameEvent](GodotProject/addons/tengine/Core/GameEvent.cs) · [示例事件](GodotProject/Game/Events) |
| 资源与场景 | 多包、标签、请求合并、单独取消、句柄、主场景与叠加场景、延迟激活 | [资源适配](GodotProject/addons/tengine/Runtime/ResourceModule.cs) · [场景模块](GodotProject/addons/tengine/Runtime/SceneModule.cs) |
| UI | 分层、全屏遮挡、重复打开合并、窗口与子控件、过渡动画、虚拟列表、事件清理 | [窗口示例](GodotProject/Game/UI/Hud.cs) · [虚拟列表](GodotProject/addons/tengine/Runtime/VirtualList.cs) |
| 池与生命周期 | 托管对象池、节点池、预热、容量、重复归还检查、空闲回收 | [MemoryPool](GodotProject/addons/tengine/Core/MemoryPool.cs) · [ObjectPool](GodotProject/addons/tengine/Runtime/ObjectPoolModule.cs) |
| 音频、偏好和本地化 | 分组播放、音量渐变、设置持久化、语言、字体与图标切换 | [设置窗口](GodotProject/Game/UI/SettingsUI.cs) · [应用层](GodotProject/Game/GameApp.cs) |
| Luban | 强类型 C# 和二进制表、嵌套列表、字段校验、缺表报错、兼容数据覆盖 | [表定义和数据](Configs/GameConfig) · [读取与校验](GodotProject/Game/Config/ConfigSystem.cs) |
| 网络与调试 | HTTP JSON、WebSocket 分片、主线程派发、日志轮转、F3 性能面板、F4 资源与日志 | [网络模块](GodotProject/addons/tengine/Core/NetworkModule.cs) · [面板](docs/debug.png) |
| 开发工具 | 空工程生成、UI 绑定、事件生成、导表、图集、Windows 构建和包检查 | [工具](Tools) · [编辑器插件](GodotProject/addons/tengine_editor) |
| 内容与代码发布 | 签名资源更新、限定接口的 .NET 业务插件、Windows 整包回退已验证。LeanCLR 启动前代码更新处于实验阶段 | [更新方式](#更新方式) · [验收脚本](Tools/LeanClr/TestCodeUpdates.ps1) |

## 未完成与限制

| 范围 | 当前边界 | 还要做什么 |
| --- | --- | --- |
| Unity 项目迁移 | 借鉴接口和使用流程。Godot 使用自己的节点、场景、资源和生命周期 | 尚未逐项覆盖上游 API 与编辑器扩展。Unity 场景、预制体、AssetBundle、依赖 Unity 运行时的 DLL 需要重新适配 |
| 平台与渲染 | 已验证 Windows x64 的 2D 示例 | Android、iOS、Web、Linux、macOS 和完整 3D 项目尚未完成同等级验证。当前 LeanCLR 模板不含 3D 物理 |
| 代码热更新 | LeanCLR 只在启动前使用兼容的 Gameplay 和 SDK 清单，需重新启动游戏 | 暂无进程内 VM 卸载和热替换。运行库、桥接、脚本绑定变化需要新基础包。仍需验证产品 API、GC 和首次更新等待时间 |
| 游戏业务 | 演示保存用户设置，退出后能量清零。网络层提供传输能力 | 未提供账号后台、云存档、存档迁移与冲突处理、权威游戏服务器或支付系统 |
| 线上运营 | 回环服务验证了增量下载和回退，日志和调试信息保存在本机 | 未附生产 CDN、灰度后台、远程崩溃收集、集中告警或正式密钥。需实测弱网、断电、长时间运行和密钥轮换 |
| Windows 发行 | 脚本支持分离 PDB、检查运行库与签名、导出 ZIP | 当前样例未做发行者签名，未提供正式安装器。仍需验证干净机器上的安装、升级、卸载和数据保留 |

以上是当前功能边界，不代表已排期的版本承诺。详细风险、测试口径和工具命令见[上线评估](docs/Commercial-Readiness.md)和[移植方案](docs/TEngine-Godot-Plan.md)。

## 项目结构

| 目录 | 适合从这里开始的工作 |
| --- | --- |
| [GodotProject/Game](GodotProject/Game) | 游戏逻辑、UI、场景、语言包、配置消费和集成测试 |
| [addons/tengine](GodotProject/addons/tengine) | 复用框架核心、模块入口与运行时 |
| [addons/yooasset](GodotProject/addons/yooasset) | 使用随仓库提供的资源运行库。独立的 PCK 收集插件和 YooPack 发布工具位于[资源仓库](https://github.com/Dazzling-Horizon/Yooasset-Godot) |
| [addons/tengine_luban](GodotProject/addons/tengine_luban) · [Configs](Configs) | 配置读取器、源表、结构和导表入口 |
| [Tools](Tools) · [Tests](Tests) | 生成器、发布脚本、启动器、核心测试和故障夹具 |
| [docs](docs) · [Notices](Notices) | 架构、更新协议、截图、验收和第三方声明 |

[TEngineRoot](GodotProject/addons/tengine/Runtime/TEngineRoot.cs) 以 Autoload 方式注册模块。[GameEntry](GodotProject/Game/GameEntry.cs) 组织启动步骤。[GameApp](GodotProject/Game/GameApp.cs) 负责场景交接和业务状态。排查启动失败时，先找日志中最后一条 `[Procedure]`，再查看对应步骤。

```text
Launch → Splash → InitPackage → UpdateContent → UpdateRules
       → InitResources → LoadConfig → Preload → StartGame
```

## 更新方式

| 需要发布的内容 | 使用入口 | 生效条件 |
| --- | --- | --- |
| Luban 表、语言包、支持的图片和音频 | [Yooasset 文件更新](docs/Content-Updates.md) | 校验签名和摘要，下次启动试用，首窗成功后确认 |
| 采集规则插件 | [官方 .NET Windows 示例](Tools/RulesSample) | 只支持约定的 `StationRules.Reward` 接口，需在构建时配置独立公钥 |
| 完整 Windows 客户端 | [WindowsLauncher](Tools/WindowsLauncher) | 下载已签名清单对应的 ZIP，验证、解压并执行健康检查，失败回退 |
| 兼容的 C# 游戏逻辑 | [LeanCLR 构建](Tools/LeanClr/README.md) · [代码更新](Tools/LeanClr/CodeUpdates.md) | 实验性 Win64 通道，下载 `Gameplay.dll.bytes` 和 `manifest.json`，保持基础 EXE 与 PCK 不变 |

示例默认没有生产更新源。各通道使用独立密钥和发布目录，私钥只保存在受控发布端。官方 .NET 业务插件与 LeanCLR 发布目标互斥。开启更新前先阅读[签名、发布和故障回退说明](docs/Content-Updates.md)。

### 在代码中加载资源

已接入独立的 [Yooasset-Godot](https://github.com/Dazzling-Horizon/Yooasset-Godot/tree/dfef4a3a51e75e1a9e8f1820953f4fed6c2f6ef5) 运行库。保留 TEngine 常用的 C# 加载入口，底层使用 Godot 资源。Unity 的 AssetBundle、清单和 DLL 不能直接使用。

```csharp
var resources = GameModule.Resource;
resources.Register("Lobby", "res://Game/World/Harbor.tscn", "world");
using var handle = await resources.LoadAssetAsyncHandle<PackedScene>("Lobby");
AddChild(handle.AssetObject.Instantiate());
```

需要多包时使用 `GameModule.Resource.InitPackage("DLC")`，对返回的包单独注册地址、查询标签和加载。打开的窗口和活动场景持有各自的句柄。关闭时释放，切换场景后清理无引用的缓存。资源下载按内容摘要增量复用，下次启动生效。在 TEngine 内由资源模块驱动所拥有的包，避免再手动调用 `YooAssets.Update()`。

## 新建项目和生成代码

```powershell
./Tools/NewProject.ps1 -Name Orion -Destination ../Orion -Godot $godot
dotnet run --project Tools/EventGenerator -- --check
```

新建脚本也可以交互输入，目标目录必须尚不存在。新工程包含框架核心、资源库、Luban 运行库、入口场景和 Windows 导出预设。调用方可在自己的工程逐步接入示例中的导表和代码生成工具。

编辑器菜单提供 UI 绑定、Luban 导表、接口事件生成和图集构建。选中 PNG、WebP 或 JPG 文件，点击「TEngine / 打包选中图片为图集」生成共享纹理和独立的 AtlasTexture。输出放在 Game/Atlases 中的新目录，图集上限 4096 × 4096。给普通 C# 接口标注 `[EventInterface("Pilot")]`，再运行事件生成器，去掉 `--check` 可写入生成文件。每个事件方法返回 void，至多接受 16 个参数。示例的 `IPilotEvents.ListenArrived` 返回订阅句柄，释放句柄即取消订阅。

## UI 生成

构建 C# 工程后，在「项目设置 → 插件」启用 `TEngine UI`。打开并保存一个以 Control 为根的 .tscn 场景，选择「项目 → 工具 → TEngine / 生成当前 UI 绑定」。重建工程后即可使用同目录下的 `*Bindings.g.cs`。生成器读取保存的节点名、路径和类型，保留手写文件。[设置窗口](GodotProject/Game/UI/SettingsUI.cs) 是完整用例。

示例工程也提供 `--generate-ui` 和 `--check-ui` 两个开发参数，分别生成和检查 Hud、SettingsUI 的绑定。

## Luban 配置

[多语言配置](Configs/GameConfig/Datas/Locale.json) 使用 [嵌套列表结构](Configs/GameConfig/Defines/Locale.xml)。每个语言可配置字体、图标以及多条译文。运行时优先采用独立 JSON 语言表，缺少的键从 Luban 补足。

工程已包含生成好的 C# 和二进制配置，直接运行无需安装 Luban、Excel 或 7-Zip。游戏启动到 `LoadConfig` 时，通过 Godot 的 `FileAccess` 从 `res://Game/Config/Data` 读取配置。Windows 导出包从 PCK 读取同一份数据。

### 修改采集数值

1. 打开 [Station.xlsx](Configs/GameConfig/Datas/Station.xlsx) 的「场景配置」工作表。把星港的 `G3` 从 1 改为 7，保存并关闭。训练场的数值在 `G4`，两格都接受 1 到 99 的整数。
2. 双击 [gen_code_bin_to_project.bat](Configs/GameConfig/gen_code_bin_to_project.bat)。导表工具需要 .NET 10 SDK。首次运行会从 GitHub 下载 [Luban 5.3.0](https://github.com/focus-creative-games/luban/releases/tag/v5.3.0)，核对 SHA-256，再调用 7-Zip 解压到 `Tools/.cache/5.3.0/`。后续复用本地缓存。离线环境可将官方 `Luban.7z` 放入该目录，或手动解压到 `Tools/.cache/5.3.0/Luban/Luban.dll` 所在的位置并保留其依赖。
3. 看到 `Luban 5.3.0 OK` 后重新运行游戏。星港按钮会显示「采集能量 +7」，点击后能量变为 `007`。训练场仍为 +3。默认离线包需要重新导出。已配置更新源时可以只发布兼容的二进制数据。

在仓库根目录也可使用命令行。第二条命令适合持续集成，只比对生成物，发现差异会返回非零退出码。

```powershell
dotnet run --project Tools/ConfigExporter
dotnet run --project Tools/ConfigExporter -- --check
```

[导表工具](Tools/ConfigExporter/Program.cs) 使用 `--strict -t client -c cs-bin -d bin`，先在临时目录生成。重复主键、数值越界等校验失败时保留上次的代码与数据。运行时发现缺表、截断或残留字节时，启动页会显示步骤和表路径，修复后可点「重试」。

### 在 C# 中读表

```csharp
var station = ConfigSystem.Instance.Tables.TbStation.Get(1001);
int gain = station.EnergyPerClick;
```

[ConfigSystem](GodotProject/Game/Config/ConfigSystem.cs) 位于 `GameLogic` 命名空间，启动时检查场景 ID 和资源映射并缓存整组表。已知必有的主键可用 `Get`，可选主键用 `GetOrDefault`，遍历用 `DataList`。示例使用 1001 和 1002，`scene` 对应 [GameEntry](GodotProject/Game/GameEntry.cs) 注册的资源名。

| 路径 | 用途 |
| --- | --- |
| [luban.conf](Configs/GameConfig/luban.conf) | 定义客户端目标、`GameConfig` 命名空间和 `Tables` 入口 |
| [Defines](Configs/GameConfig/Defines/Station.xml)、[Datas](Configs/GameConfig/Datas) | 表结构、校验规则和 Excel 数据。新增表时在这两个目录各放一份对应文件 |
| [Generated](GodotProject/Game/Config/Generated)、[Data](GodotProject/Game/Config/Data) | 导表工具维护的 C# 和 `.bytes` 专用目录。随源表一起提交，手写代码放在目录外 |
| [tengine_luban](GodotProject/addons/tengine_luban) | 可独立复用的读取器和 [官方 C# 运行库](https://github.com/focus-creative-games/luban_examples/tree/1814b31ebf389453ba736a42c6cbaa98ea96af63/Projects/Csharp_DotNet_bin/LubanLib) |

接入其他工程时，使用 Luban 的项目需复制 `tengine_luban`、生成代码和数据，按需编写自己的 `ConfigSystem`。参考 [项目设置](GodotProject/TEngineGodot.csproj) 为官方 `ByteBuf` 启用 `AllowUnsafeBlocks`，在[导出预设](GodotProject/export_presets.cfg)中包含 `Game/Config/Data/*.bytes`。只用框架核心时可以跳过这一步。

## 接入已有项目

1. 把 [tengine](GodotProject/addons/tengine) 和 [yooasset](GodotProject/addons/yooasset) 两个目录一起复制到项目的 `res://addons/`，然后构建一次。
2. 在项目设置的「全局 → 自动加载」添加 `res://addons/tengine/Runtime/TEngineRoot.cs`，名称填 `TEngineRoot`。示例工程已经配好，避免重复添加。
3. 新建以 `Control` 为根的场景，保存到 `res://First.tscn`。加一个名为 `Message` 的 `Label`。把下列 `Start.cs` 挂在主场景的 `Node` 上，运行主场景。

```csharp
using Godot;
using TEngine;

public partial class Start : Node
{
    public override void _Ready()
    {
        GameModule.Resource.Register(nameof(MyWindow), "res://First.tscn");
        GameModule.UI.ShowUIAsync<MyWindow>();
    }
}

[Window(UILayer.UI)]
public sealed class MyWindow : UIWindow
{
    protected override void OnCreate()
    {
        FindChildComponent<Label>("Message").Text = "Hello, TEngine!";
    }
}
```

`UIWindow` 是普通 C# 控制器。将它与场景通过资源名关联，场景根节点无需挂同名脚本。首次创建会依次绑定成员、注册事件、执行 `OnCreate` 和 `OnRefresh`，再次打开只刷新现有窗口。需要等待创建完成时使用 `await GameModule.UI.ShowUIAsyncAwait<MyWindow>()`。调用入口和操作节点都应在 Godot 主线程执行。

| 入口 | 0.4 候选版可用能力 |
| --- | --- |
| `ModuleSystem` | 工厂注册、按接口获取、循环依赖检测、按优先级更新、反向退出 |
| `GameModule.Procedure`、`GameModule.Fsm` | 可取消的顺序启动流程，按拥有者类型与名称区分的泛型状态机 |
| `GameEvent`、`GameModule.Timer` | 字符串或整数事件，0 到 2 个参数。一次或循环计时，暂停、恢复、重启和真实时间 |
| `GameModule.Resource` | 逻辑地址、同步和异步加载、共享请求、单独取消等待 |
| `GameModule.UI` | 五层窗口、全屏遮挡、合并重复打开、延时关闭、子控件、开关动画、虚拟列表和事件清理 |
| `GameModule.Scene` | `SetRoot` 指定容器，`LoadSceneAsync` 交接主场景，`LoadAdditiveAsync`、`ActivateScene`、`Unload` 分别负责叠加、延迟激活及卸载。窗口切换由 [GameApp](GodotProject/Game/GameApp.cs) 负责 |
| `MemoryPool`、`GameModule.ObjectPool` | 托管对象复用、预热、重复归还检测、按名字管理节点池、容量和空闲过期 |
| `GameModule.Audio`、`GameModule.Setting`、`GameModule.Localization` | 音乐、语音和音效三组总线，循环、渐变和并发限制，跨启动设置，语言、字体和图标切换 |
| `GameModule.Logger`、`GameModule.Network` | 日志级别、滚动文件和异常记录，HTTP JSON、WebSocket 分片接收及主线程派发 |
| `GameModule.Debugger` | F3 显示帧率、内存、窗口、定时器、事件、播放器和资源状态 |
| `ConfigSystem.Instance.Tables` | 示例工程通过 Luban 读取强类型配置。通用加载入口是 `TEngine.LubanReader.Load` |

节点从 `GameModule.ObjectPool.Spawn` 借出，使用后调用 `Unspawn`。需要清空节点自身状态时实现 `IPooledNode`。计时器使用 `MemoryPool.Acquire<T>()`、`Release` 复用条目，示例中的音效播放器复用节点，两个行星纹理按场景缓存。

## 验证与导出

在 PowerShell 7.2 或更高版本中令 `$godot` 指向 4.7.2 .NET 的控制台程序，预装同版本的 Windows x64 .NET 模板。默认构建独立离线游戏，包含生成物检查、核心测试、集成测试、实际导出、启动和压缩包逐文件复核。修改源码后可以先执行前两条快速检查。

```powershell
dotnet run --project Tests/CoreTests.csproj
& $godot --headless --path GodotProject --quit-after 2000 -- --smoke-test

# 生成离线客户端，并额外执行带截图的渲染检查
./Tools/Release.ps1 -Godot $godot -Capture
# 完整联调另需 Python 3 和独立资源库，可用 -YooRoot 指定位置
./Tools/Release.ps1 -Godot $godot -Full -Capture
```

完整流程还会生成全新项目，验证双签名更新、整包回退、独立 PCK 构建以及离线重启。输出收录在 `artifacts/release-*`。`TE_RELEASE_PASS` 表示本机测试完成。正式发行还需独立验证发行签名、真实网络与目标设备。各轮测试分别保留日志。生成器和项目在首次还原时需要网络。

核心测试成功时输出 `TENGINE_CORE_PASS`。集成测试成功时输出 `TENGINE_SMOKE_PASS` 和清理后的计数。`--missing-ui` 仅在第一次启动时模拟丢失首窗映射，配合 `--smoke-test` 会自动点击重试。需要保存五张运行截图时，去掉 `--headless`，在 `--smoke-test` 后追加 `--capture`。截图路径由日志给出。

**本次验证**　Windows 上 30 项纯 C# 检查、150 项无窗口检查。导出包实际渲染并保存五张截图时共 155 项。独立资源库另有 38 项更新检查、15 项传输检查和 Windows 分包集成测试。

## 常见问题

**只运行示例，需要同时克隆两个仓库吗？**

不需要。资源运行库随源码提供。运行 `-Full` 联调、独立 PCK 构建和 YooPack 发布时才需要 [Yooasset-Godot](https://github.com/Dazzling-Horizon/Yooasset-Godot)。默认目录布局如下，也可以给脚本传入 `-YooRoot`。

```text
workspace/
├── TEngine-Godot/
└── Yooasset-Godot/
```

**为什么在 Godot 里找不到 C# 构建按钮或工具菜单？**

确认安装的是 .NET 版 Godot，并在终端执行 `dotnet --list-sdks` 检查 10.x SDK。先构建解决方案，再导入 `GodotProject`，随后启用 `TEngine UI` 插件。

**点击采集得到的数值和配置表不同，怎么定位？**

对比启动日志中的 `[Luban]` 和 `[Rules]`。前者是表数据，后者是业务规则计算后的值。使用独立更新器时，再检查当前版本和是否发生回退。可以用 `TEngineLauncher.exe --verify --require-version 1` 验证目标版本，实际运行版本不匹配时退出码为 3。

**可以从 GitHub 直接下载带生产签名的客户端吗？**

当前仓库提供源码和构建脚本。验证包与生产签名、CDN 和正式密钥分开管理。自行导出后完整解压生成的 ZIP，保留 `win64` 下的 EXE、PCK 和 `data_TEngineGodot_windows_x86_64` 目录。

## 反馈与贡献

请在 [Issues](https://github.com/Dazzling-Horizon/TEngine-Godot/issues) 附上 Godot 版本、`dotnet --info` 中的 SDK 版本、运行后端、最小复现步骤和脱敏后的日志。资源库本身可独立复现的问题请提交到 [Yooasset-Godot](https://github.com/Dazzling-Horizon/Yooasset-Godot/issues)。请勿附私钥、访问令牌、生产配置或用户存档。

修改生成代码前先更新源表、接口或场景。提交 PR 时注明运行过的检查、是否改变序列化格式或更新兼容性。修改打包和更新逻辑时，请包含一次正常升级和一次失败恢复的证据。

## 许可与致谢

本仓库自有代码采用 [MIT License](LICENSE)，Copyright (c) 2026 Dazzling-Horizon。允许商用、修改和再分发。分发软件副本或实质性部分时，请保留版权声明和许可文本。第三方内容按各自许可使用。

| 来源 | 本仓库中的用途与声明 |
| --- | --- |
| [TEngine](https://github.com/Alex-Rachel/TEngine) | 模块与开发流程参考，保留 [原 MIT 许可](GodotProject/addons/tengine/LICENSE-TEngine.txt) |
| [Luban](https://github.com/focus-creative-games/luban) | 配置生成和 C# 运行库，保留 [原 MIT 许可](GodotProject/addons/tengine_luban/LICENSE-Luban.txt) |
| [Yooasset-Godot](https://github.com/Dazzling-Horizon/Yooasset-Godot) | Godot 原生资源运行库，与本框架一起使用或单独接入 |
| [Godot](https://godotengine.org/license/) 和 [.NET](https://github.com/dotnet/runtime) | 运行时许可与第三方声明收录在 [Notices](Notices) |
| [leanclr-godot](https://github.com/focus-creative-games/leanclr-godot) | 可选的外部构建工具链。实验版发布脚本随产物复制相应运行库和上游声明，详见[构建说明](Tools/LeanClr/README.md) |
