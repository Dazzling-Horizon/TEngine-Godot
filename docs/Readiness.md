# TEngine-Godot 与 Yooasset-Godot 验收记录

2026-12-28 · Windows x64 · Godot 4.7.2 .NET · C# · 发布候选版本 0.4.0-rc1

**交付范围**　TEngine-Godot 是 C# 客户端工程。[Yooasset-Godot](https://github.com/Dazzling-Horizon/Yooasset-Godot) 可单独使用。本轮同步了 [dfef4a3](https://github.com/Dazzling-Horizon/Yooasset-Godot/tree/dfef4a3a51e75e1a9e8f1820953f4fed6c2f6ef5) 的运行库。完整构建会统一文本换行符后逐文件核对两个目录的 SHA-256。两个仓库均以 MIT 许可开放自有代码。生产私钥及正式发行版不包含在源码中。

## 功能与验证入口

| 需求 | 当前实现 | 验收方式 |
| --- | --- | --- |
| 框架启动与关闭 | 模块注册、依赖检查、流程、FSM、计时器、事件、取消、重试 | Tests/CoreTests.csproj 和 --missing-ui |
| 资源生命周期 | 多包、标签、地址、原始文件分帧读取、请求合并、引用计数、预载、场景句柄 | 独立库 Demo/Main.cs，销毁包后旧句柄失效 |
| 资源构建 | Godot 编辑器插件，依赖扫描、共享 PCK、版本报告、地址冲突检测 | DemoContent 两个场景共享 Caption，导出的基础包排除 DLC |
| 资源运营 | 签名、摘要、版本不可变、标签、并发、主备站、重试、续传、低磁盘预检、清理、隔离和回退 | 独立库 38 项更新、15 项传输检查，实际 Windows 客户端三次启动 |
| 场景与 UI | 主场景、叠加场景、延迟激活、窗口和子控件、层级、过渡、虚拟列表、控件绑定 | 100 次弹窗循环，10,000 项列表，卸载后引用与订阅归零 |
| 内存和性能 | 托管池、节点池、预热、空闲回收、内存告警下释放空闲对象，场景句柄继续可用 | 核心池测试、低内存模拟和应用重启测试 |
| 声音与偏好 | 分组总线、循环、淡入淡出、音量、设置落盘、语言切换和本地化字体图标 | 可听点击、静音测试片段、效果音复用、设置重读、中英文切换 |
| Luban | 官方导表工具、强类型 C#、二进制读取、嵌套列表、必填检查 | --check，缺表、残留字节、更新覆盖和损坏回退 |
| 编辑器与工具 | 新建工程、UI 绑定、接口事件、图集、Luban 导出、构建和 ZIP 校验 | 新建项目实际启动，UI 绑定和图集自检，生成物一致性 |
| 网络与诊断 | HTTP JSON、WebSocket、消息分片、主线程派发、文件轮转、异常日志、F3 与 F4 | 回环服务器和示例中的资源诊断 |
| Windows 官方 .NET 业务插件 | 独立签名的 C# 采集规则，下一次启动启用，失败自动隔离 | TestUpdates.ps1，表数据加业务规则后结果为 11 |
| Windows LeanCLR 代码更新 | 独立签名的 Gameplay 和清单，原版宿主启动前拼装，试运行、隔离与回退 | [TestCodeUpdates.ps1](../Tools/LeanClr/TestCodeUpdates.ps1) 通过 16 个场景，星港收益从 1 到 5，再主动恢复为 1 |
| Windows 整包 | 专用启动器、签名 ZIP、独立目录、健康检查、失败回退 | TestLauncher.ps1，正常 v1、损坏 v2、断网使用 v1 |

详见[更新验证](Content-Updates.md)。所有下载测试使用本机回环服务和临时密钥。脚本退出会移除它们自己创建的签名私钥。完整日志和输出位于各自的 artifacts 目录，临时联调服务器目录记录在测试输出中。

## 本机验收结果

官方 Godot .NET 的 Windows 发布包通过 30 项核心检查、150 项无窗口检查和 155 项带截图检查。Yooasset-Godot 的 53 项纯 C# 测试和实际 Windows 分包验证通过。官方包的整包启动器测试通过。单独的更新客户端在资源管理修正后连续 12 次通过启动退出测试。上述检查有交集，不能相加作为独立功能数。

本次 LeanCLR 实验版用固定 SDK、2D 模板重新导出基础包和候选包，均通过 150 项无窗口检查。上一轮曾完成缺失 UI 重试与 155 项带截图检查，本次 LeanCLR 不沿用其图形测试结论。[代码更新](../Tools/LeanClr/CodeUpdates.md) 另用回环主备地址测试。原版 EXE 和 PCK 摘要未变，首个补丁合计 264,109 字节。错误签名被拒绝，签名有效但不兼容的 v2 被隔离并回到 v1。v3 可正常接续，v4 恢复基础逻辑并拒绝旧版。两次破坏缓存后先回退至 v3，再回到内置版。真实 CDN、3D 物理和其他游戏程序集的运行兼容性仍需另测。

## 尚未通过的发布条件

按产品范围划分的上线阻塞项、指标与复验命令见[商用上线评估](Commercial-Readiness.md)。

- **接口一致性**　以 Godot 的场景、资源和生命周期实现对应功能。不能导入 Unity AssetBundle、Unity 场景和依赖 Unity 运行时的程序集。尚未对 Unity 原版的每个 API、编辑器扩展和边界行为建立一一对应的自动化测试。
- **LeanCLR**　[实验构建](../Tools/LeanClr/README.md) 使用固定 SDK 和单线程加载。SDK 发布检查仍标记 experimental-pending。SDK 不支持运行中的 VM 卸载或原地替换程序集。官方 .NET 的插件通道只覆盖采集规则接口，LeanCLR 的更新在进程启动前执行。
- **平台**　只验证 Windows x64。当前主机只有 Windows 模板，未装 .NET 移动工作负载，Android 无可用测试设备。iOS 导出需要 [macOS 和 Xcode](https://docs.godotengine.org/en/stable/tutorials/export/exporting_for_ios.html)。[官方 .NET 的 Web 导出限制](https://docs.godotengine.org/en/stable/tutorials/scripting/c_sharp/index.html) 仍需另选可验证的发布链。
- **线上验证**　需在目标产品的实际资源规模、弱网、代理、磁盘紧张、多次升级和崩溃条件下长时间测试，记录启动、峰值内存、帧时间和回退耗时。当前未建立生产 CDN、灰度、告警和证书轮换的运维证据。
- **发行**　ZIP 提供摘要校验，未做 Windows 发行者签名。自有代码采用 [MIT 许可](../LICENSE)，第三方声明随项目保留。发布前需要确认项目权属、上游授权及通知、产品隐私需求和商店政策。NuGet 扫描只覆盖可识别依赖，无法替代源代码审计。

## 重复验收

用 PowerShell 7 执行 `./Tools/Release.ps1 -Godot $godot -Full -Capture`。要求 Windows x64、.NET SDK、Python 3、官方 Godot .NET 控制台程序、匹配的导出模板和独立资源仓库。最终的 TE_RELEASE_PASS 表示这组本机测试通过。正式环境需要另外记录上面各项结论。
