# TEngine-Godot 移植方案

本文保留初始设计和版本规划。当前能力、实测范围和发布条件以[验收记录](Readiness.md)为准。

设计基线 · 2026-12-28 · 目标行为与实际进度分开记录，当前可用范围见 [README](../README.md)

**目标是让熟悉 TEngine 的开发者，在 Godot 里沿用原来的 C# 开发习惯。** 开发者仍从 `GameModule` 取模块，用 `GameEvent` 通知界面，用 `UIWindow` 写窗口逻辑。设计师在 Godot 里调整场景和控件，框架负责把它们与 C# 连接起来。

| 决策 | 方案 |
| --- | --- |
| 已确认 | Godot .NET，全部脚本用 C#，优先还原 TEngine 写法，先验证 Windows |
| 开发基线 | [Godot 4.7.2 stable .NET x86_64][godot]、同版本 .NET 导出模板，开发目标为 `net10.0`。版本选择依据见第 4 节 |
| 首版交付 | 一个能直接打开的示例工程，内含可复制的 `addons/tengine` 与 `addons/yooasset`、接入说明和 Windows x64 导出包 |
| 首版通过条件 | 编辑器和离线 Windows 导出包都能启动、操作窗口、切换场景并完整清理。另用一个空白 C# 工程验证框架可独立接入 |

## 1. 先看首版要做出来的效果

以原版入口实际打开的 `BattleMainUI` 为起点。使用新建的 Godot 控件和简单图形，增加一个设置弹窗、一个计数器和一个练习场景，专门验证框架。原版示例没有这些交互。

| 操作 | 应看到的结果 | 验证的能力 |
| --- | --- | --- |
| 断网启动 | 启动画面显示当前步骤，预载完成后进入主界面 | 流程、资源定位、异步加载 |
| 点一次「采集能量」 | 按 `TbStation` 的数值增加能量，星港默认加 1，训练场默认加 3。主界面和子控件各刷新一次 | Luban 读表、模型更新、事件分发、`UIWidget` 绑定 |
| 连点「设置」，隐藏后马上重开 | 始终只有一个弹窗，未提交的选项仍在，旧的关闭计时失效 | 窗口复用、层级、计时器 |
| 关闭设置再打开 | 上一次编辑状态已销毁，显示模型中的已保存值 | 关闭与隐藏的区别、订阅清理 |
| 进入练习场再返回 | 场景和局部 UI 被替换，计数保留，按钮仍只响应一次 | 常驻服务、场景所有权、重复进入 |
| 故意移除首窗资源映射 | 启动画面能报出缺失的逻辑名和失败步骤，可重试或退出 | 启动错误可诊断，错误界面不依赖故障资源 |

**独立接入验收**　把框架复制到另一个空白 Godot .NET 工程，只注册入口、资源表和一个新窗口，就能运行。整个过程无需复制示例的 `GameApp`、战斗场景或项目专用配置。

## 2. 按上游源码确定还原范围

参照 [Alex-Rachel/TEngine 的 main 快照 `656daac`][upstream]，提交日期为 2026-11-18。后续升级先比对公开接口和行为测试。下表列出影响设计的源码事实。

| 源码依据 | Godot 版处理 |
| --- | --- |
| [GameEntry][entry] 启动模块和流程，[ModuleSystem][modules] 负责按接口取模块、优先级轮询及反向关闭 | 保留取用方式和执行顺序。用单个常驻节点驱动，内置模块显式注册工厂，首次取用时初始化 |
| [GameModule][facade] 通过接口获取多数服务，UI 单独取单例。[GameApp][app] 进入业务后打开首窗 | 保留 `GameModule.UI` 等属性。UI 内部也交给模块系统管理，统一退出顺序 |
| [ProcedureInitResources][initres] 内部请求版本和清单，按运行模式分流。[ProcedureLoadAssembly][loadapp] 完成后切到启动状态并调用入口 | 保留流程状态与入口职责。首版直连已经编译的业务入口，省去 Unity 的程序集加载 |
| [UIModule][ui] 与 [UIWindow][window] 位于 `HotFix/GameLogic`，有窗口栈、延时关闭和子控件销毁逻辑 | 抽出通用 UI 到框架，具体窗口留在游戏。按调用效果验收，避免把业务目录当成可整包复用的库 |
| [Luban 生成脚本][luban] 输出 C# 与二进制数据，[配置模板][config] 依赖 Unity 的 `TextAsset` | 保留 `cs-bin`、`bin` 和 `ConfigSystem.Instance.Tables`。用 Godot `FileAccess` 读取 PCK 内的本地配置，示例已验证整数、字符串和嵌套列表。向量类型按后续表结构适配 |
| [网络章节][network] 仍为待补充，当前 [运行时模块目录][runtime] 未列出通用网络模块 | 资源下载与游戏联网分开规划。首版不绑定服务器或自行定义战斗协议 |

**兼容边界**　优先保留命名空间 `TEngine`、类名、常用调用、回调顺序和资源逻辑名。依赖 `MonoBehaviour`、`GameObject`、UGUI 或 Unity 异步类型的代码需要迁移。Prefab、Unity 场景、AssetBundle 和现成 Unity DLL 均不作为 Godot 版输入格式。

上游采用 [MIT 许可][license]。若移植时复制或改编上游代码，随相应源码和分发物保留其版权及许可文本。第三方库、编辑器扩展和美术资源逐项核对来源与许可。

## 3. 全 C# 工程如何组织

**运行时、示例、编辑器插件、生成器和测试都用 C#，无需 GDScript。** `.tscn` 存放场景和界面布局，`.tres` 存放资源数据，`project.godot` 和 `plugin.cfg` 保存设置。动态控件可直接用 C# 创建。保留这些文件，方便在编辑器里预览和调整布局。[Godot C# 支持范围][csharp]、[节点与场景实例][nodes]、[C# 编辑器插件][plugins]。

### 目录草案

| 规划路径 | 职责 |
| --- | --- |
| `GodotProject/addons/tengine/Core/` | 纯 C# 模块、事件、状态机、计时与接口，核心文件不引用 Godot 或示例类型 |
| `GodotProject/addons/tengine/Runtime/` | 常驻节点、资源、场景、UI、音频等 Godot 适配 |
| `GodotProject/addons/tengine/Editor/` | 可选 C# 编辑器插件，仅编辑器构建参与编译 |
| `GodotProject/Game/` | 项目入口、流程配置、模型、窗口、场景及生成文件。示例属于这一层 |
| `Configs/`、`Tools/`、`Tests/` | 表定义、.NET 工具和测试，放在 Godot 工程外，避免误打进客户端 |

依赖方向为「游戏 → 框架运行时 → 核心」。启动时由游戏注册自己的入口和资源表，框架没有指向 `BattleMainUI` 的引用。首版以源码目录交付，模板预设 Autoload。接入已有项目时手动注册一次即可，运行游戏无需启用编辑器插件。

### 谁负责启动和释放

1. **常驻层**　通过 [Autoload][autoload] 创建一个 `TEngineRoot`。它挂载框架驱动和 UI 层。游戏的启动场景 `GameEntry` 负责注入项目设置并启动流程。第二次注册相同根节点应明确报错。
2. **模块层**　`GetModule<T>()` 首次取用时调用已注册工厂，检测循环依赖和缺失接口。仅轮询实现 `IUpdateModule` 的模块，按优先级从高到低执行，同级保持注册顺序。本帧新注册模块从下一帧开始轮询。
3. **时间与线程**　`_Process` 提供逻辑时间，单调时钟提供真实间隔。暂停时常驻驱动继续运行，游戏计时停下，指定为不受缩放影响的计时继续。后台只负责加载或计算，节点创建、挂接和 UI 回调统一回到[主线程][threads]。
4. **场景层**　`GameEntry` 保留世界容器。场景模块先准备新场景，成功后再交接旧场景。场景加载失败保留原场景。首版由 `GameApp` 明确关闭旧窗口，业务负责取消自己的任务，框架释放窗口绑定。后续再增加自动关联场景的生命周期管理。
5. **退出**　先停止接收新任务并取消等待，再按轮询顺序反向关闭模块，清空静态入口和事件。框架统一释放窗口及场景节点，常驻根节点由引擎结束时回收。

### 离线启动顺序

> GameEntry → Launch → Splash → InitPackage → InitResources → LoadConfig → Preload → StartGame → GameApp.Entrance → BattleMainUI

首版中 `InitPackage` 注册本地资源，`InitResources` 检查窗口映射，`LoadConfig` 读取 [Luban 配置](../README.md#luban-配置)并检查必要的场景记录和资源，`Preload` 准备首屏。启动画面和重试按钮随基础包提供，首窗完成首次刷新后才撤下。新一轮流程取消前一次的令牌，旧流程完成当前步骤后不能继续下一步。


## 4. LeanCLR 发布和业务代码更新

**开发和调试继续使用官方 .NET，Windows 发布可选 LeanCLR 解释器。** 适配版本对应 [leanclr-godot `525d29f`][lean] 和它[固定的运行时 `7d98994`][lock]。本项目已完成 Windows 导出器、解释器模板和脚本注册构建。[实验构建说明](../Tools/LeanClr/README.md) 记录了适配步骤。

**本项目实测范围**　上游 [ManagedInfo][inspector] 识别了 `TEngineRoot`、`GameEntry`、`OrbitScene`、`PackageInspector`。项目适配器递归收集嵌套源文件，启动时加载真实的 `Gameplay.dll`、Luban 表与场景。上游的静态检查接受实验发布，运行结果单独记录。

| 需要的能力 | 核对结果与工程影响 |
| --- | --- |
| 编辑、调试、运行 C# | 日常使用官方 4.7.2 .NET。LeanCLR 在发布时用专用导出器、适配版 GodotSharp 和模板重新编译同一份源码。由[发布工具][sdk]决定后端，游戏启动时无法通过切换一个模块换掉 CLR |
| 复用原版加载流程 | Unity 版在[首次进入业务前][loadapp]取回 DLL 字节，调用 `Assembly.Load`，按需补充 IL2CPP 元数据。[Godot 发布检查][guard]会拒绝业务引用 `Assembly.Load` 和 `System.Runtime.Loader`，`--experimental` 也不会放行。原样复制会在发布时失败 |
| 从内存载入程序集 | [LeanCLR 底层测试][stream]覆盖默认上下文首次流加载，同名不同定义冲突，不支持可回收上下文。上层 SDK 仍有上述限制。[技术方案][design]明确未实现进程内卸载、VM 重启及热更新 |
| 更新已发布的程序 | [原生宿主][host]在 C# 业务前读取 `res://.leanclr/manifest.json`，检查模板与运行时版本，读取 DLL 时校验内容。仅替换一个 `.dll.bytes` 会与清单冲突。游戏内 C# Autoload 执行时宿主已经启动 |
| 项目结构与线程 | [源码适配器][adapter]当前从样例根目录收集脚本并固定引用 DemoLogic，[导出暂存][staging]同样假定扁平目录。需验证嵌套目录、生成代码、依赖和脚本路径。宿主仅允许启动线程调用 VM，避免 `Task.Run`、线程池和动态生成代码 |
| 平台与性能 | [上游验收][m5]覆盖 Win64、HTML5 和 MuMu Android x64 的指定样例。混合 AOT 仅包含两个演示方法，变更对应程序集需重建模板。不能推断本项目的帧率、完整 Web 兼容性或 ARM64 真机支持 |

**版本选择**　为降低后续对接成本，先对齐 4.7.2。上游样例开发目标为 `net8.0`。其发布链另需 .NET 10 SDK、10.0.8 基础类库、MSVC 2022、CMake、Python 与 SCons。框架和游戏仍写 C#，上游原生构建工具独立管理。可选的上游发布菜单使用 GDScript，本工程无需安装。

### LeanCLR 验证流程

1. 在隔离目录固定依赖。先重现上游 Win64 解释版样例，留存发布与兼容报告，确认游戏进程实际使用 LeanCLR。
2. 适配项目源文件、资源清单和静态脚本工厂，覆盖多级目录、Autoload、泛型事件、延时任务、场景绑定与 `Control`。使用同一份源码跑第 1 节，与官方 .NET 逐项比较。未知配置保持实验标记，保留依赖检查。
3. 在启动器中验证独立签名的业务代码包。引擎与基础 PCK 保持不变，开始业务前加载新逻辑。整包、表数据和业务代码分开验收。

**验收口径**　原版的关键需求是首次进入业务前拿到新逻辑，无须先解决游戏运行中卸载程序集。完成整包升级只能说明更新器可用。只有保持原程序不变、可独立更新逻辑包、断网和损坏包均可恢复，才能标记为代码热更新可用。见 [LeanCLR 更新流程](../Tools/LeanClr/CodeUpdates.md)。

## 5. 资源更新与模块路线

Godot 的 [PCK 挂载][pack] 可以扩展资源。首版先用本地资源表，把逻辑名映射到 `res://`。按[后台加载协议][loader]发起请求、轮询、完成后取值，合并同路径等待。调用方取消时不影响其他等待者。区分场景资源与场景实例，释放实例后还要取消订阅并解除持有的引用。

0.2 已使用 [Yooasset-Godot](Content-Updates.md) 完成 Windows 文件级增量更新。客户端检查清单签名、包名、平台、版本和文件内容，重启后启用覆盖层。首窗成功后确认。资源损坏或首次启动未确认时回退。更新渠道按客户端兼容范围隔离，已增加 Range 续传、保护活动版本的缓存清理、空间预留、双站重试、标签下载和独立整包启动器。

| 阶段 | 范围 | 通过标准 |
| --- | --- | --- |
| 0.1 可运行示例 | 模块、流程、基础 FSM、事件、计时、资源、窗口、场景、Luban 导表与读取 | 第 1 节、空项目接入、Windows 离线运行。连续开关窗口 100 次，无残留订阅和重复回调。导出包能读二进制配置并定位坏表 |
| 0.2 常用模块 | 内存池与节点池、音效、设置、本地化、UI 节点绑定、F3 面板、资源包与更新 | Windows x64 实测通过。详见 [验证记录](Content-Updates.md) |
| 0.3 开发工具 | 扩展 UI 生成器、接口事件、资源检查 | 重复生成只改生成文件，缺失绑定和重复地址在导出前定位，关闭插件也能运行 |
| 0.4 更新能力 | 资源更新、整包升级与 LeanCLR 启动前代码更新分开验收 | Windows x64 实验版已用真实导出包完成升级、离线启动、失败隔离及恢复，见[验收记录](Readiness.md) |

网络、代码混淆、移动端、Web、缓存算法和性能指标按实际项目补测，不继承 Unity 版的平台或性能承诺。

[godot]: https://godotengine.org/download/archive/4.7.2-stable/
[upstream]: https://github.com/Alex-Rachel/TEngine/tree/656daac76a44c5a9f78059f4d14fb27dc50b1316
[entry]: https://github.com/Alex-Rachel/TEngine/blob/656daac76a44c5a9f78059f4d14fb27dc50b1316/UnityProject/Assets/GameScripts/GameEntry.cs
[modules]: https://github.com/Alex-Rachel/TEngine/blob/656daac76a44c5a9f78059f4d14fb27dc50b1316/UnityProject/Assets/TEngine/Runtime/Core/ModuleSystem.cs
[facade]: https://github.com/Alex-Rachel/TEngine/blob/656daac76a44c5a9f78059f4d14fb27dc50b1316/UnityProject/Assets/GameScripts/HotFix/GameLogic/GameModule.cs
[app]: https://github.com/Alex-Rachel/TEngine/blob/656daac76a44c5a9f78059f4d14fb27dc50b1316/UnityProject/Assets/GameScripts/HotFix/GameLogic/GameApp.cs
[initres]: https://github.com/Alex-Rachel/TEngine/blob/656daac76a44c5a9f78059f4d14fb27dc50b1316/UnityProject/Assets/GameScripts/Procedure/ProcedureInitResources.cs
[loadapp]: https://github.com/Alex-Rachel/TEngine/blob/656daac76a44c5a9f78059f4d14fb27dc50b1316/UnityProject/Assets/GameScripts/Procedure/ProcedureLoadAssembly.cs
[ui]: https://github.com/Alex-Rachel/TEngine/blob/656daac76a44c5a9f78059f4d14fb27dc50b1316/UnityProject/Assets/GameScripts/HotFix/GameLogic/Module/UIModule/UIModule.cs
[window]: https://github.com/Alex-Rachel/TEngine/blob/656daac76a44c5a9f78059f4d14fb27dc50b1316/UnityProject/Assets/GameScripts/HotFix/GameLogic/Module/UIModule/UIWindow.cs
[luban]: https://github.com/Alex-Rachel/TEngine/blob/656daac76a44c5a9f78059f4d14fb27dc50b1316/Configs/GameConfig/gen_code_bin_to_project.bat
[config]: https://github.com/Alex-Rachel/TEngine/blob/656daac76a44c5a9f78059f4d14fb27dc50b1316/Configs/GameConfig/CustomTemplate/ConfigSystem.cs
[network]: https://github.com/Alex-Rachel/TEngine/blob/656daac76a44c5a9f78059f4d14fb27dc50b1316/Books/3-8-网络模块.md
[runtime]: https://github.com/Alex-Rachel/TEngine/tree/656daac76a44c5a9f78059f4d14fb27dc50b1316/UnityProject/Assets/TEngine/Runtime/Module
[license]: https://github.com/Alex-Rachel/TEngine/blob/656daac76a44c5a9f78059f4d14fb27dc50b1316/LICENSE
[csharp]: https://docs.godotengine.org/en/4.7/tutorials/scripting/c_sharp/c_sharp_basics.html
[nodes]: https://docs.godotengine.org/en/4.7/tutorials/scripting/nodes_and_scene_instances.html
[plugins]: https://docs.godotengine.org/en/4.7/tutorials/plugins/editor/making_plugins.html
[autoload]: https://docs.godotengine.org/en/4.7/tutorials/scripting/singletons_autoload.html
[threads]: https://docs.godotengine.org/en/4.7/tutorials/performance/thread_safe_apis.html
[loader]: https://docs.godotengine.org/en/4.7/tutorials/io/background_loading.html
[pack]: https://docs.godotengine.org/en/4.7/tutorials/export/exporting_pcks.html
[lean]: https://github.com/focus-creative-games/leanclr-godot/blob/525d29f9a08a4ff10a3a90351c2aaaf81b70dfa9/README.md
[inspector]: https://github.com/focus-creative-games/leanclr-godot/blob/525d29f9a08a4ff10a3a90351c2aaaf81b70dfa9/tools/managed-info/Program.cs
[lock]: https://github.com/focus-creative-games/leanclr-godot/blob/525d29f9a08a4ff10a3a90351c2aaaf81b70dfa9/dependencies.json
[sdk]: https://github.com/focus-creative-games/leanclr-godot/blob/525d29f9a08a4ff10a3a90351c2aaaf81b70dfa9/docs/publication-sdk.md
[guard]: https://github.com/focus-creative-games/leanclr-godot/blob/525d29f9a08a4ff10a3a90351c2aaaf81b70dfa9/tools/check-publication.py#L23-L32
[stream]: https://github.com/focus-creative-games/leanclr/blob/7d98994f7954ed637d7a47e9c851170239643353/src/tests/assembly-stream/README.md
[design]: https://github.com/focus-creative-games/leanclr-godot/blob/525d29f9a08a4ff10a3a90351c2aaaf81b70dfa9/docs/dotnet-development-leanclr-publishing.md#L22
[host]: https://github.com/focus-creative-games/leanclr-godot/blob/525d29f9a08a4ff10a3a90351c2aaaf81b70dfa9/godot_patches/m1/leanclr_backend.cpp#L41-L131
[adapter]: https://github.com/focus-creative-games/leanclr-godot/blob/525d29f9a08a4ff10a3a90351c2aaaf81b70dfa9/tools/prepare_m1_managed.py#L135-L180
[staging]: https://github.com/focus-creative-games/leanclr-godot/blob/525d29f9a08a4ff10a3a90351c2aaaf81b70dfa9/tools/publish-m1.py#L24-L78
[m5]: https://github.com/focus-creative-games/leanclr-godot/blob/525d29f9a08a4ff10a3a90351c2aaaf81b70dfa9/docs/m5-validation.md
