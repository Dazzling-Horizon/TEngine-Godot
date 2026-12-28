# TEngine-Godot

面向 **Godot 4.7.2 .NET / Windows x64** 的全 C# 客户端框架。0.4.0-rc1 保留 [TEngine](https://github.com/Alex-Rachel/TEngine) 的模块入口、事件、窗口和子控件写法。工程无需 Unity 或 GDScript。

[移植方案与 LeanCLR 调研](docs/TEngine-Godot-Plan.md) · [框架源码](GodotProject/addons/tengine) · [游戏入口](GodotProject/Game/GameEntry.cs) · [窗口示例](GodotProject/Game/UI/Hud.cs) · [Luban 配置](#luban-配置)

[商用上线评估](docs/Commercial-Readiness.md) · [验收记录和限制](docs/Readiness.md) · [更新、整包和回退](docs/Content-Updates.md) · [LeanCLR 实验构建](Tools/LeanClr/README.md) · [LeanCLR 代码热更新](Tools/LeanClr/CodeUpdates.md)

![在 Windows 导出包中运行的星港控制台](docs/harbor.png)

## 运行示例

**运行包**　完整解压 Windows x64 包，运行 `TEngineGodot.exe`。同目录下的 `.pck` 和 `data_TEngineGodot_windows_x86_64` 必须一起保留。

**源码工程**　安装 [Godot 4.7.2 .NET 编辑器](https://godotengine.org/download/archive/4.7.2-stable/) 和支持 `net10.0` 的 .NET SDK。导入 [GodotProject/project.godot](GodotProject/project.godot)，首次构建完成后按 F5。首次还原 NuGet 依赖可能需要网络，游戏默认离线启动。

1. 点击「采集能量」，状态栏和能量计通过同一个事件更新。
2. 进入[游戏设置](docs/settings.png)，切换轨道线后点「暂时隐藏」。10 秒内重开会保留草稿，点右上角关闭会丢弃草稿。轨道线、音量和[中英文界面](docs/english.png)会保存到 `user://settings.json`，下次启动仍然有效。
3. 进入[训练场](docs/range.png)继续采集，再返回星港。两个场景各采集一次，默认会看到 `004`，星港贡献 1 点，训练场贡献 3 点。

4. 按 F3 打开[运行时面板](docs/debug.png)，再次按 F3 隐藏。面板每秒更新四次，不拦截鼠标操作。按 F4 依次查看日志、资源引用并关闭面板。

## 资源与更新

已接入独立的 [Yooasset-Godot](https://github.com/Dazzling-Horizon/Yooasset-Godot/tree/dfef4a3a51e75e1a9e8f1820953f4fed6c2f6ef5) 运行库。保留 TEngine 常用的 C# 加载入口，底层使用 Godot 资源。Unity 的 AssetBundle、清单和 DLL 不能直接使用。

```csharp
var resources = GameModule.Resource;
resources.Register("Lobby", "res://Game/World/Harbor.tscn", "world");
using var handle = await resources.LoadAssetAsyncHandle<PackedScene>("Lobby");
AddChild(handle.AssetObject.Instantiate());
```

需要多包时使用 `GameModule.Resource.InitPackage("DLC")`，对返回的包单独注册地址、查询标签和加载。打开的窗口和活动场景持有各自的句柄。关闭时释放，切换场景后清理无引用的缓存。资源下载按内容摘要增量复用，下次启动生效。当前示例没有连接生产服务器。[签名、发布和故障回退说明](docs/Content-Updates.md)。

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

## 在自己的 C# 工程中接入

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

在 PowerShell 7 中令 `$godot` 指向 4.7.2 .NET 的控制台程序，预装同版本的 Windows x64 .NET 模板。默认构建独立离线游戏，包含生成物检查、核心测试、集成测试、实际导出、启动和压缩包逐文件复核。

```powershell
./Tools/Release.ps1 -Godot $godot -Capture
# 完整联调另需 Python 3 和独立资源库，可用 -YooRoot 指定位置
./Tools/Release.ps1 -Godot $godot -Full -Capture
```

完整流程还会生成全新项目，验证双签名更新、整包回退、独立 PCK 构建以及离线重启。输出收录在 `artifacts/release-*`。正式交付须确认最后打印 `TE_RELEASE_PASS`。各轮测试分别保留日志。生成器和项目在首次还原时需要网络。

核心测试成功时输出 `TENGINE_CORE_PASS`。集成测试成功时输出 `TENGINE_SMOKE_PASS` 和清理后的计数。`--missing-ui` 仅在第一次启动时模拟丢失首窗映射，配合 `--smoke-test` 会自动点击重试。需要保存五张运行截图时，去掉 `--headless`，在 `--smoke-test` 后追加 `--capture`。截图路径由日志给出。

**本次验证**　Windows 上 30 项纯 C# 检查、150 项无窗口检查。导出包实际渲染并保存五张截图时共 155 项。独立资源库另有 38 项更新检查、15 项传输检查和 Windows 分包集成测试。

## 范围与来源

默认使用官方 .NET 运行时。可选的 Windows 业务插件与整包启动器使用各自的发布密钥。[LeanCLR 代码热更新](Tools/LeanClr/CodeUpdates.md) 已在 Windows x64 实验版跑通。启动器只下载签名的 Gameplay 程序集和配套清单，启动游戏前完成校验和试运行。支持离线启动、失败隔离与主动回退。兼容范围见[验收记录](docs/Readiness.md)。本项目按功能迁移，Unity 专有资源、编辑器和 DLL 接口需要适配。

工程保留 [TEngine 的 MIT 许可](GodotProject/addons/tengine/LICENSE-TEngine.txt) 和 [Luban 的 MIT 许可](GodotProject/addons/tengine_luban/LICENSE-Luban.txt)。分发时请一并附上 [Godot 许可及第三方声明](https://godotengine.org/license/) 和所用 .NET 运行时的许可文件。
