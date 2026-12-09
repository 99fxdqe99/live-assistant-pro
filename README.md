# Live Assistant Pro — AI 真人声线直播间全权助播系统

> Windows 原生桌面应用（C# / WPF，单文件免安装依赖）：结合 **DeepSeek 大模型**、**Fish Audio / GPT-SoVITS / Edge-TTS 语音合成**、**四区屏幕联动识图** 与 **浏览器零错字直推网关 (`127.0.0.1:8769`)**，实现进房欢迎、礼物感谢、公屏问答、榜单战况联动、BGM 自动闪避与开麦自动让路。

## 核心特性

- **四区联动与空房静音**：同步读取「公屏 + 礼物 + 实时榜单 + 倒计时」；空房无人时保持安静，仅围绕真实在场观众与已加入阵营播报。
- **双通道识别（OCR + 零错字直推）**：
  - 画面分框 OCR：内置 Windows 中文 OCR 平滑对比度拉伸与直播专用纠偏词典；
  - 网页原字直推（`http://127.0.0.1:8769/feed/*`）：配合 `userscript/douyin-live-feed.user.js` 油猴脚本，零错字直推公屏、进房、点赞、关注与礼物事件。
- **多语音引擎支持**：支持 **Fish Audio 声线克隆**、**本地 GPT-SoVITS (`127.0.0.1:9880`)**、**Edge-TTS** 与本地离线分类 `.wav` 词库；支持推流声卡与主播本机监听独立分离。
- **防抢麦与混音闪避**：AI 说话自动压低 BGM，真人主播开麦说话自动闭嘴让路；内置违规/低俗红线弹幕过滤。

## 快速开始

### 1. 直接运行（Releases）
1. 在 [Releases](../../releases) 下载 `live-assistant-pro-v1.0.0-win.zip` 并解压；
2. 将 `config.example.json` 复制为 `config.json`，按需填入你自己的 `LlmApiKey`（DeepSeek）与 `FishApiKey` / `FishModelId`；
3. 双击 `LiveAssistantPro.exe` 启动，测试时可用浏览器打开 `http://127.0.0.1:8769/test`（或 `test-page/live-test-console.html`）。

### 2. 从源码编译
需要 Windows 10/11（自带 .NET Framework 4.x 与 WinRT OCR 组件）：
```bat
build.bat
```

## 本地 HTTP 直推接口（`http://127.0.0.1:8769`）

- `GET /status`：获取运行状态、进房/礼物统计、当前榜首与倒计时；
- `GET /logs`：获取最近 60 条运行日志；
- `POST /feed/chat`：推送纯文本公屏/进房/点赞/关注（`{"text": "Alex 来了"}`）；
- `POST /feed/gift`：推送礼物事件（`{"viewer": "Alex", "gift": "棒棒糖", "count": 5}`）；
- `POST /feed/timer`：推送倒计时（`{"sec": 620}`）；
- `POST /feed/rank`：推送榜单（`{"lines": ["1 四川 28000", "2 广东 22500"]}`）。

## 最低运行配置建议

- 系统：Windows 10 / 11 64位
- 处理器：Intel i5 7代及以上（或同级 AMD）
- 内存：16GB（满足直播伴侣 + 浏览器 + 助播多开）
- 显卡：入门独立显卡（GTX 1050 起，用于直播推流编码；本程序本身几乎不占显卡算力）

## 免责声明

本项目仅供学习交流与直播辅助效率提升，请严格遵守所在直播平台的服务条款与合规规范，切勿用于违规自动化行为。