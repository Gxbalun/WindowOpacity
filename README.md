# 窗口透明度 · WindowOpacity

在 Windows 10 / 11 上调节指定窗口的不透明度。支持滑块、百分比输入和可自定义的快捷键。工具会记住上次操作的窗口和不透明度，设置页可关闭自动应用。外观可跟随系统，也可手动选择白色或暗色。

## 下载和使用

在 [v1.13 Release](https://github.com/Gxbalun/WindowOpacity/releases/tag/v1.13) 下载 `WindowOpacity.exe`，退出已运行的旧版后双击运行。运行需要 .NET Framework 4.8 或更新版本。

- 从列表选中窗口，拖动滑块，或输入百分比后按回车。「切换」在记住的不透明度和 100% 之间切换。
- 默认按 `Ctrl` + `Alt` 配合 `↑` 或 `↓` 调节选中窗口，配合滚轮调节鼠标所指的窗口。`Ctrl` + `Alt` + `F8` 切换不透明度。
- 在齿轮设置页可以修改快捷键、外观，以及「自动应用已记住的透明度」开关。设置保存在 `%LOCALAPPDATA%\WindowOpacity\settings.txt`。

## 从源码构建

`src/` 是从现有 v1.13 EXE 恢复的 C# 工程，包含程序图标、清单和内嵌界面资源。Release 中的 EXE 保留了原文件的字节内容，重新编译的文件哈希会不同。

用 .NET SDK 6 或更新版本执行：

```powershell
dotnet build src/WindowOpacity.csproj -c Release
```

生成文件位于 `src/bin/Release/netstandard2.0/WindowOpacity.exe`。
