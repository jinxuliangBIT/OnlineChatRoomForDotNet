# OnlineChatRoomForDotNet

本项目是一个基于 .NET 的在线聊天室示例，旨在展示如何使用 SignalR 技术实现实时通信功能。通过该项目，开发者可以学习如何构建一个简单的在线聊天应用，并了解 SignalR 的基本用法。

## 程序截图

**WPF 客户端主界面**——文本、图片、语音消息与在线用户列表：

![WPF 客户端主界面](docs/images/main-window.png)

**语音消息录制**——实时波形显示，最长可录制 60 秒：

![语音消息录制窗口](docs/images/voice-record-window.png)

## 功能特性

- **SignalR 实时通信（MessagePack 二进制协议）**：基于 ASP.NET Core SignalR 的 `MessageHub`（映射路径 `/messageHub`），支持文本、图片、音频消息收发以及上线、下线、改名广播；启用 MessagePack 协议，单条消息上限 20MB，图片/音频以二进制经 SignalR 直传，无须单独的文件上传接口。
- **服务器端双向流式传输**：`StreamAnnouncement` 以服务端流实现打字机式公告播报；`AskAI` 基于 `IAsyncEnumerable` 流式返回 AI 回答，支持 `CancellationToken` 随时中止生成。
- **DeepSeek 大模型多轮对话**：通过 Semantic Kernel 的 OpenAI 兼容接口接入 DeepSeek，按用户维护会话 ChatHistory（保留最近 20 轮并自动裁剪，防止 token 超限）。
- **.NET 10 双端架构**：服务端 ASP.NET Core（`net10.0`）采用 Minimal 中间件管道（HTTPS 重定向、静态文件、HTTP Basic 鉴权、Razor Pages 公告管理页）；客户端 WPF（`net10.0-windows`）；同一后端同时服务 Web / WPF / Android 多端。
- **在线用户与用户名管理**：`ConcurrentDictionary` 内存连接表；REST `/api/username` 按 PC / Android / Web 端前缀发放唯一用户名（30 分钟保留期防重名），支持改名并同步迁移会话状态。
- **WPF 现代 UI（MdXaml Markdown 渲染）**：AI 回复以 `MarkdownScrollViewer` 富文本渲染，`DataTemplateSelector` 区分 AI 与普通消息；彩色气泡按用户名 FNV 哈希分配 24 色背景，自己的消息右对齐显示。
- **NAudio 语音录制**：44.1kHz / 16bit 单声道采集，实时波形显示，MediaFoundation AAC 编码为 m4a（失败自动降级 WAV），60 秒录音上限到时自动停止。
- **图片发送与查看**：发送前按阈值（256KB / 1600px / 质量 80，`appsettings.json` 可配）自动 JPEG 压缩；内置图片查看器支持缩放、旋转、复制到剪贴板与另存。
- **断线自动重连**：`WithAutomaticReconnect` + KeepAlive 心跳，重连后自动重新注册（含幽灵连接清理）并防抖刷新在线列表。
- **消息体验**：双击消息复制文本到剪贴板；音频消息带播放进度条；文件日志级别可配；各项配置集中在 `appsettings.json`。

## 学习资源

开发者为此项目创建了完备的学习资源，包容十多讲PPT，涵盖了从 SignalR 的基础知识到高级应用的各个方面。
请访问以下链接了解详情以及获取学习资源：

[https://jinxuliang.com/Card/Detail/6afa69105942a2f88d948e78](https://jinxuliang.com/Card/Detail/6afa69105942a2f88d948e78)
