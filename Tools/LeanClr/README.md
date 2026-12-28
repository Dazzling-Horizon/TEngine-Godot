# 在 Windows 构建实验版 LeanCLR 客户端

基础包验证通过后，按[代码热更新](CodeUpdates.md)制作独立的签名更新、打包启动器并验证回退。保留每次发布的完整输出目录。

**依赖**　Windows x64、Godot 4.7.2 .NET 编辑器、.NET 10 SDK、Python 3.11、CMake 3.22 或更高版本、VS 2022 的 C++ 工具链。先构建一次官方 .NET 项目并完成导入。所有操作在独立的 SDK 工作副本中进行，不能使用日常编辑器目录作为工作副本。

| 组件 | 固定版本 |
| --- | --- |
| [leanclr-godot](https://github.com/focus-creative-games/leanclr-godot) | 525d29f9a08a4ff10a3a90351c2aaaf81b70dfa9 |
| LeanCLR 子模块 | 7d98994f7954ed637d7a47e9c851170239643353 |
| Godot 源码 | ed1daf0bf001b61586d9930840f2f1394092c079 |
| Windows BCL | 10.0.8，CoreLib 的 SHA-256 必须等于上游 dependencies.json 记录 |

在仓库根目录执行，`$editor` 为包含 GodotSharp 目录的官方编辑器安装目录，`$bcl` 包含 10.0.8 的 System.Private.CoreLib.dll 及其他运行库。测试使用官方 Microsoft.NETCore.App.Runtime.win-x64 的独立副本。

```powershell
$sdk = "$PWD/artifacts/leanclr-godot"
git clone https://github.com/focus-creative-games/leanclr-godot.git $sdk
git -C $sdk checkout 525d29f9a08a4ff10a3a90351c2aaaf81b70dfa9
git -C $sdk submodule update --init --recursive
& "$sdk/tools/build-m0-exporter.ps1" -GodotMono $editor -Jobs 5
./Tools/LeanClr/BuildWindows.ps1 -SdkRoot $sdk -GodotMono $editor -Bcl $bcl -Jobs 5
./Tools/LeanClr/PublishWindows.ps1 -SdkRoot $sdk -Bcl $bcl -Run
```

发布工具读取本项目的多层目录，保留脚本相对路径，生成脚本注册表，复制 Luban 表和语言包。临时适配脚本放在 SDK 工作副本的 tools 中。重新修改游戏逻辑后执行 PrepareManaged.ps1 和 PublishWindows.ps1。运行模板及导出器分属两个相同版本 SDK 工作副本时，传入 `-ExporterRoot`。修改 GodotSharp、引擎或桥接代码后要重新构建模板。

**验收**　检查 build/m1 下的构建日志，build/export/TEngine-* 下的 compatibility.json、smoke.out 和 smoke.err。上游将本项目归为 experimental-pending。禁止引用列表和本地导入检查仍然生效。只有真实的游戏流程全部完成、进程退出码为 0 且没有错误或警告时，工具才输出 `TE_LEANCLR_WINDOWS_PASS`。

该模板为 2D 工程配置，不含 3D 物理。使用主线程场景加载、Godot JSON 解析设置与语言表。官方 Windows .NET 插件配置与该目标互斥。LeanCLR SDK 暂未提供可用的 VM 重载协议，参见[上游发布设计](https://github.com/focus-creative-games/leanclr-godot/blob/525d29f9a08a4ff10a3a90351c2aaaf81b70dfa9/docs/dotnet-development-leanclr-publishing.md#L22)。运行样例与支持商业应用的完整 API 范围仍需分别验证。

**兼容处理**　固定版本的精简文本服务器将 FreeType 的字距直接作为像素距离。构建前在隔离 SDK 内对这四处返回值做 26.6 定点换算，参见 [FreeType 字距单位](https://freetype.org/freetype2/docs/reference/ft2-glyph_retrieval.html#ft_kerning_mode)。Godot 编辑器安装不受影响。LeanCLR 的取消检查在每次主线程加载前后执行，避免在异步工作线程上运行脚本回调。测试中曾遇到退出时 GC 扫描失败，当前样例已复验正常关闭。这个结果只覆盖当前集成，未证明 SDK 内的所有取消、回收路径均可用。
