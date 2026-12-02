# 学习助手

书库驱动的学习计划工具：先放书，程序按书库生成周计划与每日任务；支持课表图片识别、PDF 拆书、DeepSeek 对话/联网搜索/重新规划、法定节假日与逐天自定义。

Windows 10/11（WPF）· macOS 11+（Avalonia）· .NET 8

## 功能

- **书库**：科目、权重、单元；从 PDF 提取目录/正文后交给 DeepSeek 拆单元，并自动关联 PDF；默认自带求真预科示例书库
- **课表**：手动增删、DeepSeek 识图导入、文字解析；可让计划扣除上课时间
- **AI 助手**：学习规划师 / 数学助教 / 书库整理 / 英语阅读教练四个预设；可读取书库关联 PDF 的目录、开头正文与抽样页摘录，按具体章节规划；可选联网搜索；配置页可查询 DeepSeek 余额
- **日期**：自动把今天的日期、当前周次与阶段带进对话
- **假期**：内置 2027 法定节假日与调休，支持逐天覆盖
- **主题**：主题色/背景色 HEX、背景图片、亚克力材质开关；侧栏可收起，背景图随内容区铺满整窗
- **首次引导**：新装启动时引导配置，可载入旧 `config.json`
- **自检与更新**：配置页可运行自检；可选从 GitHub Releases 检查更新，更新后自动清理旧版本 exe

## 使用

1. 下载 Release 里的 `StudyAssistant.exe`，双击运行（首次启动会进入配置引导）；
2. 在「书库」添加一本书，或载入示例书库 / 从 PDF 生成；
3. 计划生成后，在「今日」勾选任务；「配置」里可改日期、时长、主题和 DeepSeek Key。

运行需要 [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)。

## macOS

Release 里同时提供：

- `StudyAssistant-macOS-arm64.zip`：Apple Silicon（M1–M4）
- `StudyAssistant-macOS-x64.zip`：Intel Mac

解压后双击 `学习助手.app`；未签名版本若被 Gatekeeper 拦截：

```bash
xattr -dr com.apple.quarantine "学习助手.app"
open "学习助手.app"
```

macOS 版用 **Avalonia** 重写了界面（Avalonia XPF 是商业授权产品，无法直接免授权编译 WPF）。它保留书库、计划、今日任务、课表、假期、AI 对话、DeepSeek 识图、PDF 拆书和进度；暂不含 Windows 专属的 OCR 兜底、亚克力/背景图主题、自动更新和首次启动向导。

发布脚本会把 Windows exe 和两个 macOS zip 一起作为 Release 附件上传。

## 构建

```powershell
dotnet publish -c Release -r win-x64 --self-contained false `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:DebugType=None -p:DebugSymbols=false -o ..\学习助手
```

需要 .NET 8 SDK；Windows 版使用 WPF + PdfPig；macOS 版使用 Avalonia 11 + PdfPig。

## 数据

所有数据只保存在本机程序目录（`config.json`、`progress.json`、`配置\学习书库.json` 和背景图）。`config.json` 里的 DeepSeek Key 为明文，请勿提交或分享。
