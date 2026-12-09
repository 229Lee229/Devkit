# Serial Assistant 串口助手

面向 Windows 的串口调试工具，可用文本或 HEX 收发数据、查看带毫秒时间戳的收发记录，并保存常用 TX 指令。适用于调试 USB 转串口设备和 MCU 的 UART 接口。

## 下载与启动

下载 [Windows 便携版](https://serial-assistant-download-a44a0d.mikasa229l.chatgpt.site/SerialAssistant-Portable.zip)，解压后双击 `SerialAssistant-TX.exe`。运行环境为 Windows 和 .NET Framework 4.x。使用 USB 转串口设备时，Windows 需要先识别设备并分配 COM 口。

## 从源码构建

在 Windows 上打开 PowerShell，进入包含 `build.ps1` 的项目目录并执行：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
.\SerialAssistant-TX.exe
```

脚本使用 Windows 上的 .NET Framework 4.x C# 编译器 `%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe`，构建 C# 5 WinForms 应用。依赖由 .NET Framework 提供，无需还原 NuGet 包。构建产物输出到脚本所在目录。

## 最小验证示例

1. 将同一个 USB 转 UART 适配器的 TX 和 RX 短接，做本地回环。
2. 在软件里选择该适配器的 COM 口，保持默认的 115200 波特率、8 数据位、无校验、1 停止位、无流控，点击「打开串口」。
3. 勾选 HEX 发送和 HEX 显示，保持 CRLF 关闭。在发送区输入 `41 42 43`，点击「发送」。

预期收发内容均为 `41 42 43`（ASCII 对应 `ABC`），两侧字节计数各增加 3 B。以下是示例日志，时间戳和接收分块随系统调度变化：

```text
[12:34:56.789]  TX  41 42 43
[12:34:56.790]  RX  41 42 43
```

日志中的时间戳精确显示到毫秒，`TX` 和 `RX` 分别标识发出和收到的数据。

## 常用功能

| 功能 | 默认与使用方式 |
| --- | --- |
| 文本与 HEX | 默认使用 UTF-8 文本发送与显示。发送和接收可分别切换 HEX，发送可追加 CRLF（`0D 0A`）。 |
| 接收间隔分帧 | 默认关闭。勾选「间隔分帧」后，接收数据按空闲间隔聚合成帧，初始阈值为 20 ms。可以让设备分两次发送数据，并让两次发送的间隔明显大于阈值，观察是否显示为两条 RX 记录。 |
| 定时发送 | 默认关闭。打开串口后勾选「定时发送」，按设定间隔重复发送当前内容，初始间隔为 1000 ms。可通过日志中的多条 TX 记录确认。 |
| TX 指令 | 点击「管理」保存名称、内容、编码、HEX 和 CRLF 设置。串口打开后可点击对应的指令按钮发送。预设保存于 `%LOCALAPPDATA%\SerialAssistant\tx-presets.json`。 |
| 日志与计数 | 默认显示时间戳并自动滚动。可将当前保留的日志保存为 UTF-8 文本。「清空」同时清除日志与字节计数，「计数清零」只重置计数。 |

## 常见问题

- **找不到 COM 口**。检查设备管理器是否识别适配器并分配 COM 口，安装相应驱动后刷新列表。
- **打开串口失败**。检查 COM 口是否被其他程序占用、设备是否仍连接，并核对串口参数。
- **发送后没有接收记录**。回环时确认 TX 与 RX 已接通。连接外部设备时核对布线、通信参数，并确认对方会回传数据。
- **HEX 发送报错**。每字节使用两位十六进制字符，例如 `41 42 43`。`0G` 或单独的 `A` 会被拒绝。

## 源码结构

| 文件 | 职责 |
| --- | --- |
| `Program.cs`、`MainForm.cs` | 应用入口和窗口交互 |
| `SerialConnection.cs` | COM 口连接及收发 |
| `SerialProtocol.cs`、`ReceiveFramer.cs` | 文本与 HEX 转换、接收间隔分帧 |
| `SerialLogView.cs` | 日志显示及滚动 |
| `TxPresetStore.cs`、`TxPresetDialog.cs` | TX 指令预设存取与管理 |
| `build.ps1`、`app.manifest`、`SerialAssistant.ico` | 构建脚本、应用清单与图标 |

## 验证记录

- **Windows 构建**。在安装 .NET Framework 4.8.1 的 Windows 上从纯源码副本构建成功，核对了应用入口和内嵌图标。
- **主机测试**。10 项检查通过，覆盖 UTF-8 和 HEX 发送、CRLF 追加、无效输入、UTF-8 跨块解码、按空闲间隔分帧，以及预设的读取、保存和覆盖写入。
- **窗口初始化**。通过隐藏窗口测试验证主窗体、内嵌图标及 WinForms 消息循环。
- **待验证**。尚未手动操作完整界面或接入物理串口回环设备。上面的收发日志为预期示例。
