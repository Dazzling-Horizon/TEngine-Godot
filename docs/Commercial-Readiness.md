# Windows 商用上线评估

2026-12-28，TEngine-Godot 0.4.0-rc1，Yooasset-Godot [dfef4a3](https://github.com/Dazzling-Horizon/Yooasset-Godot/commit/dfef4a3a51e75e1a9e8f1820953f4fed6c2f6ef5)。

**建议先进入 Windows 项目内测，暂缓对外发行。** 当前产物是框架样例。建议商业项目先使用官方 .NET 运行时，按需启用签名资源更新。LeanCLR 代码更新留在独立测试通道。若产品不需要下载业务代码，LeanCLR 的验收可以独立排期。

## 需要先解决的问题

下表给出本项目建议采用的验收条件。具体商店和产品可以有不同要求。

| 优先级和范围 | 已知现状 | 可以放行的证据 |
| --- | --- | --- |
| P0　发行身份与交付 | 两个演示程序的 Windows 签名状态均为 NotSigned。签名更新使用临时密钥。没有正式安装器 | 使用发行主体的证书完成签名与时间戳，核对程序、安装器、启动器的发布者。在干净的普通用户 Windows 环境复测安装、升级、卸载、权限受限目录和用户数据保留 |
| P0　启用在线更新的产品 | 测试为本机回环，主站模拟 404。尚无正式域名、CDN、权限分离与灰度证据 | 独立的资源、代码、整包密钥和发布权限。使用真实 HTTPS 主备站，验证缓存失效、Range、跨版本、低空间、代理、掉线、断电恢复、旧版拒绝、停更与回退。按小流量分批放量并演练密钥轮换 |
| P0　项目数据与故障恢复 | 已覆盖缓存损坏和本地设置，样例不含商业项目的存档或账号体系 | 用实际项目数据做旧存档迁移、异常退出、补丁回退和云端冲突测试。当前签名只确认证明来源的清单和内容，无法保证业务数据可逆 |
| P0　可观测性与稳定性 | 提供本地日志、健康检查和调试面板。暂无生产崩溃收集、报警与长期运行证据 | 保留每个构建的符号和版本号，验证一次实际崩溃的定位。按版本统计启动成功率、更新错误、回退和下载耗时。对低配置目标机建立首屏、帧耗时、内存和长时间运行预算，评审日志脱敏及隐私告知 |
| P0　仅限 LeanCLR 路线 | SDK 仍为 experimental-pending，固定 CoreLib 10.0.8。自有启动器已迁到 .NET 10.0.16，解释器内部仍使用上游锁定的基线。补丁首启会运行整套无窗口检查。每次补丁启动会生成一份临时客户端 | 对齐可维护的上游版本和运行库，复测目标 API、GC、退出、内存和首屏。在玩家端设计无副作用的快速首窗检查，保留完整的发布前测试。验证已签名宿主、补丁兼容和临时目录可执行限制。仅支持重新启动游戏应用更新 |
| 发行及开源准备 | 已附部分第三方声明。两个仓库的自有代码尚未确定开源许可 | 核对自有代码、引入源码、字体、美术、SDK 和插件的权利与声明。按发行渠道核对产品隐私和分发条款。确定开源范围及许可证后再公开仓库。参考 [Godot 许可说明](https://docs.godotengine.org/en/stable/about/complying_with_licenses.html) |
| 后续兼容范围 | 只验证 Win64 样例，未建立 Unity 全量 API 对照表。资源单文件限制 256 MiB，单清单最多 4096 项 | 按实际项目列出依赖的接口和插件，逐项移植并测试。按真实资源规模做容量验证。移动端、Web、3D 依业务另行验证 |

## 本轮验证

- 根据 [微软运行时支持表](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core)，.NET 8 已在 2026-11-10 停止支持。自有项目改为 net10.0，实际 Windows 导出包检查到 10.0.16。保留仍受支持的 [Godot 4.7 分支](https://docs.godotengine.org/en/stable/about/release_policy.html)。后续按补丁发布持续更新校验基线。
- 两套运行库逐文件核对通过，TEngine 通过 30 项核心、150 项无窗口、155 项渲染检查。Yooasset 独立通过 38 项更新和 15 项传输检查，以及真实分包、DLC 和离线启动。10 个项目的 NuGet 查询未报告已知漏洞。扫描不覆盖所有原生组件、手工引入代码或发布机。
- 签名清单在确认后记录最高版本及内容摘要。已损坏的缓存可以在本机降级，远端历史版本仍被拒绝。主状态损坏时读取恢复副本。两个副本均不可用时停止下载与清理，保留诊断数据。手动删除全部本地状态会失去历史版本信息。上线若要求强制最低版本，应配合服务端版本策略。
- LeanCLR 在两个新导出的 Win64 包上通过 16 个测试场景。实际补丁 264,109 字节，星港收益从 1 到 5，Luban 保持 1。签名有效但不兼容的 v2 被隔离，v3 可用，v4 主动恢复原逻辑。缓存连续损坏两次后仍拒绝从网络重放 v1。使用 `--verify --require-version 2` 时，回退至健康的 v1 返回退出码 3。
- 严格签名检查拒绝两个未签名样例。旧的 .NET 8 包因运行库和随附的 PDB 被拒绝。现有 PDB 保存在构建机的 symbols 目录中。签名选项只检查指定主程序，不能代替对其余文件和发行身份的审核。

## 可复测的性能基线

在同一台 Windows 机器上，分别直接运行基础客户端 5 次，从启动进程计到完成 150 项无窗口检查退出。约每 50 毫秒记录进程峰值工作集。机器负载和缓存可能不同。该指标包含反复开关窗口等测试，不能换算为玩家首屏、帧率或实际项目性能。

| 客户端 | 中位耗时 | 最慢一次 | 观察到的最大工作集 |
| --- | ---: | ---: | ---: |
| Godot 4.7.2 官方 .NET | 2.375 秒 | 2.510 秒 | 182.21 MiB |
| LeanCLR Win64 实验版 | 9.732 秒 | 10.737 秒 | 202.23 MiB |

## 复验入口

从 TEngine-Godot 根目录使用 PowerShell 7.2 以上。将路径变量替换为本机真实导出目录，输出路径使用新目录。完整导出另需相邻的独立资源库。使用 [LeanCLR 构建说明](../Tools/LeanClr/README.md) 准备基础包和候选包。需要正式签名时参考 [SignTool 文档](https://learn.microsoft.com/en-us/windows/win32/seccrypto/signtool)。

```powershell
./Tools/Release.ps1 -Godot $godot -Full -Capture
./Tools/LeanClr/TestCodeUpdates.ps1 -BaseClient $baseClient -Candidate $candidate -SelfContained
./Tools/MeasureWindows.ps1 -Client $win64 -Output ./artifacts/measure-game -Runs 5
./Tools/MeasureWindows.ps1 -Client $baseClient -Output ./artifacts/measure-lean -Backend LeanCLR -Runs 5
./Tools/CheckWindows.ps1 -Client $win64 -Name TEngineGodot -Report ./artifacts/signature.json -RequireSigned
```

`MeasureWindows.ps1` 的 `-MaxRunMs` 和 `-MaxWorkingSetMiB` 可设置项目预算。默认只记录，设置后任一次超出预算即返回失败。签名检查命令需要已签名的正式客户端，未签名演示包预期失败。交付目录 Checks 中保留本轮原始结果。
