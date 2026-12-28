# LeanCLR 代码热更新 · Windows x64

启动入口为 `TEngineLauncher.exe`。启动器先取得独立签名的业务代码，验证通过才启动 LeanCLR。正在运行的游戏需要退出并重新通过启动器进入。直接运行 `win64/TEngineGodot.exe` 始终进入原版。[固定版本的上游 SDK](https://github.com/focus-creative-games/leanclr-godot/blob/525d29f9a08a4ff10a3a90351c2aaaf81b70dfa9/docs/dotnet-development-leanclr-publishing.md#L22) 仍未提供进程内 VM 重载。

## 更新范围

| 改动 | 发布方式 |
| --- | --- |
| 现有 Gameplay 内的纯 C# 逻辑，沿用原脚本绑定与依赖 | 使用本文的代码更新。每个版本签发完整的 Gameplay 程序集和配套 SDK 清单，可跨版本安装 |
| Luban 数据、图片、语言包等 | 使用独立的[资源更新](../../docs/Content-Updates.md)。代码补丁不包含候选工程的资源变更 |
| 原生模板、桥接、BCL、脚本路径或绑定类型、依赖集合、基础场景 | 重新导出基础客户端并创建新通道。整包和代码更新不能共用签名密钥或目录 |

仅支持本项目固定的 Godot 4.7.2 独立、未加密的 v4 PCK 与 Win64 解释器。支持的改动还要经过发布预检和目标游戏的实机测试。SDK 对本工程仍标记为 `experimental-pending`。

## 准备两个发布目录

先按照[构建说明](README.md)生成基础包。保留 `TE_LEANCLR_WINDOWS_PASS` 后面的整个目录，包括 `compatibility.json` 和 `publication.json`。将路径赋给 `$baseClient`。之后修改 C#，用同一版本的模板和工具链重新构建。若 M0 导出器位于另一个工作副本，给 PublishWindows.ps1 追加 `-ExporterRoot`。

```powershell
./Tools/LeanClr/PrepareManaged.ps1 -SdkRoot $sdk -GodotMono $editor
./Tools/LeanClr/PublishWindows.ps1 -SdkRoot $sdk -Bcl $bcl -Run
```

把第二次输出目录赋给 `$candidate`。候选包仅供发布机使用。上线基准始终使用首次随启动器交付的那个基础包，即使同一份源码再次导出，PCK 的摘要也可能变化。

## 本机验证

使用 Windows x64、PowerShell 7.2 以上、.NET SDK、Python 3 和相邻目录的 Yooasset-Godot。默认的星港测试在候选工程副本的 `Game/BusinessRules.cs` 中，在计算 value 后、范围检查前加入下行。不要改动 Luban 表。

```csharp
if (row.Id == ConfigSystem.HarborId) value = Math.Min(99, value + 4);
```

在 TEngine-Godot 根目录执行下列命令。若独立库不在相邻目录，使用 `-YooRoot` 指定它。

```powershell
./Tools/LeanClr/TestCodeUpdates.ps1 -BaseClient $baseClient -Candidate $candidate -SelfContained
```

成功标记为 `TE_LEAN_CODE_PASS`。脚本用临时密钥和本机 HTTP 服务，主动让主站返回 404 来验证备站。星港收益由 1 变为 5，训练场保持 3，Luban 的星港值保持 1。本次构建的两个补丁文件分别为 248,832 和 15,277 字节，合计 264,109 字节，不含 HTTP 开销及签名外层清单。相同版本再次检查只请求清单。临时测试目录保留日志，私钥在脚本退出时删除。

## 自建发布通道

1. 在受控发布机准备**仅用于 LeanCLR 代码的独立密钥**。`$keys` 指向已存在的私有目录，放在仓库、客户端和服务器目录之外。`$release` 为本地发布工作目录。示例地址必须换成实际的 HTTPS 目录，以斜杠结尾。HTTP 只用于回环测试。

```powershell
$tool = '../Yooasset-Godot/Tools/YooPack'
dotnet run --project $tool -- keygen "$keys/code-private.pem" "$keys/code-public.pem"
$product = 'OrbitWin'
./Tools/LeanClr/NewCodeLauncher.ps1 -BaseClient $baseClient -Product $product -PublicKey "$keys/code-public.pem" -Url 'https://cdn.example.com/orbit/win-base1/' -Fallback 'https://backup.example.com/orbit/win-base1/' -Output "$release/client" -SelfContained
```

2. 交付整个 `client` 目录，保留授权说明。公钥、主备站、原始 EXE 和 PCK 的 SHA-256 绑定在编译出的启动器中。产品名限 1 至 30 个英文字母、数字、连字符或下划线。每个基础包单独使用一个 feed 目录，保留其最新签名清单。省略 `-SelfContained` 时 Windows 启动器依赖本机 .NET 10 LTS。

3. 仅在可信构建环境运行发布工具，它会实际执行候选代码。工具检查 SDK 报告、程序集名称与引用、Godot 脚本绑定、运行时清单及原生宿主，随后用原版程序和拼装后的 PCK 执行无窗口自检。自检失败时不会签发更新。

```powershell
./Tools/LeanClr/PublishCode.ps1 -BaseClient $baseClient -Candidate $candidate -Product $product -Version 1 -PrivateKey "$keys/code-private.pem" -Feed "$release/feed"
```

4. 看到 `LEAN_CODE_PUBLISHED` 后，先将 `feed/blobs/` 的新增内容同步到两站，最后更新 `latest.json`。只上传 feed 内容。不要将签名私钥、构建工作目录或完整候选客户端放到资源站。每次修改使用更高版本号。同一通道应串行发布。

5. 已确认的业务版本需要主动恢复原版逻辑时，使用新的更高版本号重新签发基础逻辑。下面假设上一个发布版本为 1。若要恢复其他历史业务版本，用归档的对应候选包和更高版本号执行第 3 步。

```powershell
./Tools/LeanClr/PublishCode.ps1 -BaseClient $baseClient -RestoreBase -Product $product -Version 2 -PrivateKey "$keys/code-private.pem" -Feed "$release/feed"
```

## 启动、验收与恢复

- 启动器复用 Yooasset 的签名、摘要、主备下载和版本状态。只接受 `Gameplay.dll.bytes` 与 `manifest.json`，最大分别为 64 MiB、512 KiB。资源签名通道不能签发代码。已签名代码拥有游戏进程权限，签名和健康检查不能代替代码审查。
- 启用补丁时在临时目录复制原始程序，以原始 PCK 为基础生成同名运行包，只改 SDK 的两个条目。原文件不落写，退出后清理临时副本。下载新版本前检查临时磁盘余量。每次补丁启动仍需预留约一份客户端的临时空间。首次确认成功后清理不再被当前版和上一版引用的旧内容，输出 `CLIENT_CACHE_PRUNED`。强制结束进程可能留下临时目录。
- 首次启动新版本会先执行 `--smoke-test`。要求进程正常退出、后端为 LeanCLR、有成功标记且没有错误或警告。失败或未确认就退出时隔离该版并回退。已确认后的业务缺陷需要主动发布修复。当前缓存和上一版均不可用时回到原版。安装目录本身校验失败时停止启动，应修复完整安装。
- `TEngineLauncher.exe --verify` 仅运行检查。`--offline` 跳过启动器联网检查，可组合使用。指定版本验收使用 `TEngineLauncher.exe --verify --require-version 1`。若预期 v1 却回退到其他健康版本，返回码为 3 并输出 `CLIENT_VERSION_MISMATCH`。省略版本时退出码 0 代表有可用版本。还要核对 `LEAN_CODE_VERSION`、`LEAN_CODE_SHA256` 和业务结果来确认指定更新确实生效。缓存位于 `%LOCALAPPDATA%/TEngineLauncher` 下，按产品和基础包摘要隔离。
- 目前仅验证本机回环网络与本项目样例。商用前还需验证实际 HTTPS/CDN、产品自己的健康检查、升级兼容性、密钥管理、发行签名和目标机性能。
