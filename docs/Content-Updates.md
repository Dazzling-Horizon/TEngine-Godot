# Yooasset-Godot 接入和更新验证

[Unity 原框架的包描述](https://github.com/Alex-Rachel/TEngine/blob/656daac76a44c5a9f78059f4d14fb27dc50b1316/UnityProject/Packages/YooAsset/package.json) 标明 YooAsset 2.3.17。[资源模块](https://github.com/Alex-Rachel/TEngine/blob/656daac76a44c5a9f78059f4d14fb27dc50b1316/UnityProject/Assets/TEngine/Runtime/Module/ResourceModule/ResourceModule.cs) 调用该组件处理版本、清单和下载。当前工程采用独立实现 [Dazzling-Horizon/Yooasset-Godot](https://github.com/Dazzling-Horizon/Yooasset-Godot) 的[本次验收版本](https://github.com/Dazzling-Horizon/Yooasset-Godot/tree/dfef4a3a51e75e1a9e8f1820953f4fed6c2f6ef5)，源码已复制进 [addons/yooasset](../GodotProject/addons/yooasset)。运行示例无需另外下载资源库。使用 YooPack 和完整联调脚本时，请按下文克隆独立仓库。升级时用独立仓库的同名目录整体同步。

| 操作 | 入口与范围 |
| --- | --- |
| 创建包、按标签定位 | `GameModule.Resource.InitPackage(name)`，`Register`，`GetAssetInfos`，`CheckLocationValid` |
| 场景与窗口 | [资源适配层](../GodotProject/addons/tengine/Runtime/ResourceModule.cs) 通过句柄复用资源，同路径异步请求合并。每个等待方可以单独取消 |
| 本地资源 | 基础 PCK、编辑器中的 `res://` 和主动挂载的可信本地 PCK。Godot 挂载对整个进程生效 |
| 检查版本、下载 | `RequestPackageVersionAsync` 取得并校验签名清单，返回下载计划。调用 `BeginDownloadAsync` 接收逐文件进度 |
| 启用与回退 | 新内容在下一次初始化时启用，首窗成功后 `ConfirmLaunch`。试运行未确认或文件损坏时回到上次可用版本，最后尝试内置资源 |
| 允许更新的内容 | `.bytes`、`.json`、`.png`、`.jpg`、`.webp`、`.wav`、`.ogg`。图片和音频从原始文件解码。Luban 和语言表按相对路径覆盖 |

## 本地联调

以下命令在 TEngine-Godot 根目录的 PowerShell 中执行。假设两个仓库位于同一父目录。密钥保存在两个仓库之外。私钥仅供发布机使用。联调建议用独立的测试工程副本，避免改变平时使用的缓存。

```powershell
$tool = "../Yooasset-Godot/Tools/YooPack"
$lab = Join-Path $env:LOCALAPPDATA "TEngine-Update-Test"
New-Item -ItemType Directory -Force "$lab/content/Game/Config/Data", "GodotProject/Game/Updates" | Out-Null
# 只在首次创建测试密钥时运行
dotnet run --project $tool -- keygen "$lab/private.pem" "$lab/public.pem"
@{
  Url = "http://127.0.0.1:8000/"
  PublicKey = Get-Content "$lab/public.pem" -Raw
} | ConvertTo-Json | Set-Content GodotProject/Game/Updates/client.json -Encoding utf8NoBOM
```

先导出带公钥配置、星港每次采集 1 点的 Windows 基础包。然后在开发副本修改 Excel 的 G3 为 7，重新导表，发布一份新快照。不要改变已经导出的基础包。

```powershell
dotnet run --project Tools/ConfigExporter
Copy-Item GodotProject/Game/Config/Data/*.bytes "$lab/content/Game/Config/Data"
dotnet run --project $tool -- build DefaultPackage Windows-x64 1 "$lab/content" "$lab/feed" "$lab/private.pem"
python -m http.server 8000 --bind 127.0.0.1 --directory "$lab/feed"
```

在另一个终端运行 `TEngineGodot.exe -- --check-updates`。启动阶段检查。可跳过、重试或离线继续，下载成功后重启生效。F3 面板的 Package 应变成 v1。再次带参数启动不会重复下载相同内容。下一次发布使用更大的版本号，内容目录保留所有仍需覆盖的文件。正式部署用以斜杠结尾的 HTTPS 地址，先上传 blobs，再替换 latest.json。

默认演示包没有 `client.json`，不会联网。修改地址或公钥后需要重新导出客户端。兼容原有读取代码的表数据可以独立发布。字段和序列化格式发生变化时，重新构建客户端并分隔更新渠道。

## 本轮 Windows x64 实测

同一份程序在隔离目录连续运行四次，均完成游戏交互检查。

1. 首次从基础 PCK 读到 1 点，下载 1 个文件，共 233 字节。
2. 第二次从更新缓存读到 7 点，重复检查下载数为 0。
3. 停止本机服务器后，仍从本地缓存读到 7 点。
4. 在测试副本中截断缓存文件，检测到损坏并从基础 PCK 读回 1 点。

## 更新策略

配置字段名区分大小写。`Url` 和 `PublicKey` 必填。可选 `Fallback` 指向备站，`CheckOnLaunch` 默认开启，`Concurrent` 默认 4，`RetryCount` 默认 2，`Tags` 选择安装组。用户可以取消下载，已完成的内容按摘要复用。支持 HTTP Range 的服务器可以从上次中断处续传。只在无下载任务时运行 `ClearUnusedCache()`，保留当前、上一版和待启用版本。多进程应使用独立缓存目录。

PCK 需要另行配置 `AllowTrustedPacks`。静态资源包可携带脚本，必须信任构建者。Godot 挂载在进程内全局生效。仅在交付受控场景时使用这个开关，保持默认关闭可只更新表、图片与音频。用独立库中的收集插件扫描依赖、构建 PCK，运行 `YooPack publish` 签发目录。不能把 Unity 的 AssetBundle 或资源清单直接导入 Godot。

## Windows C# 业务插件

业务插件与资源由不同发布者签名。策略文件 `GodotProject/Game/Updates/rules.json` 包含独立的 `Url`、`PublicKey`，在 Windows .NET 构建时嵌入程序集。默认工程没有这个文件。只允许受信任的代码发布者使用，插件在游戏进程中拥有同等权限。正式产品应在独立的受控构建环境管理密钥。

```powershell
dotnet build Tools/RulesSample -c Release
New-Item -ItemType Directory -Force "$lab/rules" | Out-Null
Copy-Item Tools/RulesSample/bin/Release/net10.0/StationRules.dll "$lab/rules/StationRules.bytes"
dotnet run --project $tool -- build StationRulesV1 Windows-x64 1 "$lab/rules" "$lab/rules-feed" "$lab/code-private.pem"
```

独立密钥可用上面的 keygen 生成，公钥与资源公钥必须不同。类型 `TEngine.Business.V1.StationRules` 提供静态方法 `int Reward(int stationId, int baseReward)`。示例对星港加 4 并限制奖励上限。签名、包名、平台、文件摘要、程序集名称、方法签名和输出范围经过校验。新代码重启后试运行。ABI 变化需要新客户端和新频道。通道只覆盖这个业务接口，无法更换运行中的 Godot 脚本或 LeanCLR 虚拟机。

执行 `./Tools/TestUpdates.ps1 -Godot $godot` 会复制项目并创建临时密钥。测试先获取 7 点配置，再载入加 4 插件。版本 2 的插件具有有效签名但文件无法解析，测试要求第一次启动失败、下次运行自动回到版本 1 且不重复下载版本 2。断网及先后损坏两种缓存时，结果依次为 11、7、1。试运行失败时需重启，普通启动重试不会确认损坏代码。

## LeanCLR 代码热更新

LeanCLR Windows 实验版通过独立启动器检查业务程序集和 SDK 清单，运行前拼装临时 PCK。启动器绑定基础包摘要和代码签名公钥，基础客户端不变。发布、断网验证和主动恢复命令见[代码热更新](../Tools/LeanClr/CodeUpdates.md)。只有启动器接受这个通道，普通资源更新不会加载代码。

## Windows 整包更新

[启动器](../Tools/WindowsLauncher/Program.cs) 使用第三个独立签名通道。将 Release.ps1 生成的 ZIP 原样复制为 `client.zip.bytes`。在外部构建目录创建策略 JSON，字段为 `Product`、`Url`、`PublicKey`。Product 是产品与渠道共用的稳定包名，只能包含英文字母、数字、下划线和连字符。

```powershell
dotnet publish Tools/WindowsLauncher -c Release -r win-x64 --self-contained true "-p:LauncherPolicy=$lab/launcher-policy.json" -o "$lab/installer"
dotnet run --project $tool -- build MyProduct Windows-x64 1 "$lab/windows" "$lab/client-feed" "$lab/installer-private.pem"
```

将初始 ZIP 解压出的 win64 目录放到 TEngineLauncher.exe 旁边。启动器检查签名及下载完整性，在全新临时目录解压已验签的本地缓存，限制路径、文件数、压缩包大小和解压总量。首次运行时执行客户端无窗口健康检查，成功后确认，再进入正常游戏。下一次启动复用已验证的 ZIP。解压目录随子进程退出回收，系统强退后可能留下临时目录。启动器要求客户端保留 `--smoke-test` 健康检查入口。当前 ZIP 上限 256 MiB，展开上限 1 GiB，大型游戏应分离 DLC。

`./Tools/TestLauncher.ps1 -Zip <Windows压缩包路径>` 实测完整下载、损坏的签名新包回退、离线启动。命令行 `--offline` 禁止启动器请求新版，`--verify` 仅执行健康检查。启动器自身升级、商店发布和系统签名由发行方处理。
