# 学习助手（Study Assistant）

书库驱动的学习计划工具：先放书，程序按书库生成周计划与每日任务；支持课表图片识别、PDF 拆书、DeepSeek 对话/联网搜索/重新规划、法定节假日和逐天自定义。

- 平台：Windows 10 19041+ / Windows 11，WPF + .NET 8
- 数据：全部保存在程序目录（`config.json`、`progress.json`、`配置\学习书库.json`），不上传
- 默认书库为空；添加第一本书后才生成计划

## 功能

- **书库**：科目、权重、单元；支持从 PDF 提取目录/正文后交给 DeepSeek 拆单元；书库独立存 `配置\学习书库.json`
- **课表**：手动增删、图片 OCR 导入、文字解析；可让计划扣除上课时间
- **AI 助手**：4 个预设（学习规划师/数学助教/书库整理/英语阅读教练）；可选「允许联网」（Bing/DuckDuckGo + 链接抓取）；重新规划先预览再应用
- **日期**：自动把今天日期、当前周次与阶段注入系统提示
- **假期**：内置 2027 法定节假日与调休，支持逐天覆盖
- **主题**：主题色/背景色 HEX、背景图片、亚克力材质开关
- **首次引导**：新装启动时引导配置，可载入旧 `config.json`
- **自检 / 更新**：配置页可运行自检；可选从 GitHub Releases 检查并安装更新

## 构建

```powershell
dotnet publish -c Release -r win-x64 --self-contained false ^
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true ^
  -p:DebugType=None -p:DebugSymbols=false -o ..\学习助手
```

需要 .NET 8 SDK；运行需要 .NET 8 Desktop Runtime。

## 发布到 GitHub

1. 双击 `发布到GitHub.ps1`，输入一个有 `repo` 权限的 GitHub PAT；
2. 脚本会在你的账号下创建仓库（默认 `study-assistant`，public）、上传本目录 `src` 源码，并把 `..\学习助手\学习助手.exe` 作为 Release 附件；
3. 在软件的「配置 → 更新与自检」里填 `owner/repo`，即可检查更新。

> 若报 403 “Resource not accessible by personal access token”，说明 token 权限不够：
> - classic token 请在 <https://github.com/settings/tokens/new?scopes=repo> 勾选 `repo` 后重新生成；
> - 或者先在 <https://github.com/new> 手动建一个 public、无 README 的空仓库，并给 token 该仓库的 Contents 读写权限，再重跑脚本（脚本会自动识别已有仓库）。

> 自动更新只下载 Release 里以 `.exe` 结尾的附件；替换时程序会退出，由临时脚本覆盖 exe 并重启。

## 目录

- `src/`：全部 C# / XAML 源码
- `发布到GitHub.ps1`：无需本机 git，直接调 GitHub REST API 建仓库/发版本
- `README.md` / `.gitignore`

## 隐私

`config.json` 含 DeepSeek API Key（明文）；本仓库的 `.gitignore` 已排除配置、进度、书库文件和背景图。请不要把个人配置提交到公开仓库。
