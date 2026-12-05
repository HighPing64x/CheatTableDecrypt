# CheatTableDecrypt

---

## 一个用于解密CheatEngine脚本(.CT/.CETRAINER)以及其编译结果(.EXE)的程序

平台：Windows7以上

### 使用方法1:

使用Python脚本（来自703145649发布）

用法: python CT脚本解密.py <文件.ct 或 .cetrainer>

例如: python CT脚本解密.py Hack.CT

最终会生成解密后的文件(格式为.CT或.CETRAINER或.XML我忘了是哪个了)

### 使用方法2:

使用CheatTableDecrypt（来自Copilot以及52pojie的思路）

用法: 直接打开exe，会有CLI界面，上下键调整选项 回车键确定选项

CT解密已测试成功，EXE解密未测试

本来想做加密的但是死活做不到

如果会做的可以提issue

---

## 从源码构建

需要 .NET 10 SDK（<https://dotnet.microsoft.com/download>）。在仓库根目录执行：

```powershell
dotnet build -c Release

# 直接运行，`--` 之后的参数会原样传给程序
dotnet run -- decrypt "Hack.CT"
```

## 命令行参数

除了双击 exe 进入的交互界面，程序也支持直接带参数运行：

| 命令 | 用法 | 作用 |
| --- | --- | --- |
| `decrypt` | `decrypt <input> [-o output]` | 解密 .CT / .CETRAINER 脚本 |
| `unpack` | `unpack <exe> [outDir]` | 解开编译后的 .EXE 内的脚本 |
| `inspect` | `inspect <file>` | 只打印解密后的文件头（含 `CHEAT` 头与压缩块大小），排查“解不开”时用 |

## Python 脚本依赖

`CT脚本解密.py` 只用到标准库（`sys` / `os` / `zlib`），装好 Python 3 即可运行，不需要额外 `pip install`。

