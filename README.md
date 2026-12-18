# QuickShot 快截

对标 **QQ 截图** 的 Windows 桌面截图工具，覆盖 Snipaste / PixPin / ShareX / 微信 / 钉钉截图的常用能力。
日常「截图 → 标注 → 复制 / 保存 / 贴图」工作流可完全替代 QQ 截图。

- 目标平台：**Windows 10 1809+（build 17763）/ Windows 11**，x64
- 技术栈：**C# / .NET 8 + WPF**（运行时零第三方依赖）
- 功能对标与取舍：见 [docs/FEATURE_COMPARISON.md](docs/FEATURE_COMPARISON.md)

## 功能一览

| 类别 | 能力 |
|---|---|
| 截图 | 区域拖拽（8 向手柄 / 方向键 1px 微调）、窗口自动识别吸附（DWM 真实边界）、全屏、多显示器、混合高 DPI（PerMonitorV2，物理像素全链路） |
| 标注 | 矩形 / 椭圆 / 箭头 / 直线 / 画笔 / 荧光笔 / 文字 / 序号①②③ / 马赛克 / 模糊；Ctrl+Z / Ctrl+Y 撤销重做；右键删除单个标注 |
| 配色 | 3 色：红 `#FF3B30`（主色/默认标注/取消）、蓝 `#2B7FFF`（强调/选区/选中/确认）、白 `#FFFFFF`（中性/图标文字）；深底与压暗为中性黑白透明度档；色板仅红/蓝/白；线宽/字号固定默认 3px / 18px |
| 贴图 | 置顶钉屏、拖动、滚轮缩放、Ctrl+滚轮透明度、右键菜单（复制/另存为/OCR/关闭）、剪贴板贴图、双击关闭 |
| 长截图 | 选区后自动滚轮 + 重叠带 SAD 匹配拼接、实时进度缩略图、无位移自动停止、预览/复制/保存 |
| 效率 | 延时截图（1–10s）、系统离线 OCR（选区/贴图/剪贴板/文件）、屏幕取色（放大镜 HEX/RGB）、复制到剪贴板（DIB+PNG）、保存 PNG/JPG/BMP、自定义目录与命名模板、托盘常驻、开机自启 |
| 热键 | 默认 **Ctrl+Alt+A**（与 QQ 一致），7 个动作全部可自定义，保存时系统级冲突检测 |

## 技术选型理由

| 候选 | 结论 |
|---|---|
| **C#/.NET 8 + WPF（选用）** | RegisterHotKey / PerMonitorV2 / BitBlt / DWM 边界 / Windows.Media.Ocr 全是平台原生能力，零第三方运行时依赖；WPF 矢量画布适合标注与撤销；`dotnet run` 即可运行 |
| Electron | 多屏混合 DPI 的像素级捕获与全局输入需要大量原生桥接，包体 >100MB |
| C++/Qt、Rust/Tauri | 本机无工具链，构建链重，交付周期长 |
| Python+Qt | 打包与热键/OCR 集成碎片化，性能与体积劣势 |

## 项目结构

```
QuickShot/
├─ QuickShot.sln
├─ build.ps1 / run.ps1 / publish.ps1
├─ docs/
│  ├─ FEATURE_COMPARISON.md      # 功能对标清单（先于实现的取舍依据）
│  └─ ACCEPTANCE.md              # 验收步骤与实测记录
├─ src/QuickShot/
│  ├─ QuickShot.csproj           # net8.0-windows10.0.19041.0, WPF+WinForms(托盘)
│  ├─ app.manifest               # PerMonitorV2 DPI 声明
│  ├─ Program.cs                 # 入口 + 无头 CLI（--info/--headless-*/--selftest）
│  ├─ App.xaml(.cs)              # 托盘应用生命周期、命令分发、单实例
│  ├─ SelfTest.cs                # 无头验收（捕获/对齐/标注/撤销/OCR/拼接）
│  ├─ Core/                      # 设置、命名、热键、撤销栈、拼接、图像效果、剪贴板、自启、单实例、日志
│  ├─ Native/                    # Win32 互操作、物理像素捕获、窗口识别
│  ├─ Editor/                    # 标注模型、会话状态机、每屏覆盖层、放大镜、工具栏
│  ├─ Pin/                       # 贴图窗口
│  ├─ Scrolling/                 # 滚动控制器、进度窗、预览窗
│  ├─ ColorPicker/               # 取色器
│  ├─ Ocr/                       # Windows.Media.Ocr 封装与结果窗
│  ├─ Settings/                  # 设置窗口（热键录制+冲突检测）
│  ├─ Tray/                      # 托盘图标与菜单
│  └─ Assets/app.ico
└─ tests/QuickShot.Tests/        # xunit：拼接/命名/撤销/热键/图像效果/几何
```

## 依赖清单

运行时：
- .NET 8 Desktop Runtime（x64）——开发机安装 SDK 即可
- Windows 10 1809+ / Windows 11
- OCR 需要系统语言包中的「光学字符识别」功能（中文系统一般自带；缺失时应用内给出安装指引）
- **无任何第三方运行时 NuGet 包**（Windows SDK 投影由 TFM `net8.0-windows10.0.19041.0` 自动引入）

开发/测试：
- .NET 8 SDK（8.0.4xx）
- xunit 2.9.2 / xunit.runner.visualstudio 2.8.2 / Microsoft.NET.Test.Sdk 17.11.1（仅测试项目）

## 构建与运行

```powershell
# 方式一：脚本（自动查找 PATH 或用户目录下的 dotnet）
.\build.ps1            # 构建 Release
.\build.ps1 -Test      # 构建 + 单元测试
.\run.ps1              # 运行（托盘常驻）
.\publish.ps1          # 发布到 artifacts/publish（框架依赖，整目录拷贝即用）

# 方式二：dotnet CLI
dotnet build QuickShot.sln -c Release
dotnet test tests/QuickShot.Tests -c Release
dotnet run --project src/QuickShot -c Release
dotnet publish src/QuickShot -c Release -r win-x64 --self-contained false -o artifacts/publish
```

首次运行后常驻托盘；双击托盘图标或按 `Ctrl+Alt+A` 开始截图。
若 SDK 不在 PATH（如用户级安装）：`%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe`。

### 无头 CLI（自动化验收 / CI 冒烟）

```powershell
QuickShot.exe --info                          # 输出显示器/虚拟屏/DPI JSON
QuickShot.exe --headless-full out.png         # 捕获整个虚拟屏并保存
QuickShot.exe --headless-region 1920,0,1920,1080 out.png   # 捕获指定物理矩形
QuickShot.exe --selftest [输出目录]            # 全套无头验收，输出 PASS/FAIL
```

## 快捷键

### 全局（设置中可改，保存时冲突检测）

| 动作 | 默认 |
|---|---|
| 区域截图 | **Ctrl+Alt+A**（与 QQ 一致） |
| 全屏截图 | Ctrl+Alt+F |
| 贴图（剪贴板） | Ctrl+Alt+P |
| 屏幕取色 | Ctrl+Alt+C |
| 滚动长截图 | Ctrl+Alt+S |
| 延时截图 | Ctrl+Alt+D |
| OCR（剪贴板） | Ctrl+Alt+O |

### 截图编辑器内

| 键 | 作用 |
|---|---|
| Esc | 有工具→退回选择；否则取消 |
| Enter / 双击选区 | 完成（默认动作，见设置） |
| Ctrl+C / Ctrl+S | 复制 / 保存 |
| Ctrl+Z / Ctrl+Y（Ctrl+Shift+Z） | 撤销 / 重做 |
| Ctrl+A | 全选当前显示器 |
| 方向键 / Shift+方向键 | 移动选区 1px / 调整选区大小 1px |
| R E A L P H T N M B | 矩形 椭圆 箭头 直线 画笔 荧光笔 文字 序号 马赛克 模糊 |
| Shift+拖拽 | 正方形/圆/水平垂直箭头 |
| C（放大镜显示时） | 复制光标处颜色 HEX |
| 右键标注 / 右键空白 | 删除该标注 / 取消（沿用 QQ） |

### 贴图

拖动移动 · 滚轮缩放 · Ctrl+滚轮透明度 · 右下角拖拽缩放 · 双击/中键/Esc 关闭 · 右键菜单。

### 取色器

移动放大镜 · 点击复制 · Ctrl 切换 HEX/RGB · Esc 退出。

## 配置说明

配置文件：`%AppData%\QuickShot\settings.json`（设置窗口保存时写入，可直接编辑后重启生效）。
日志：`%AppData%\QuickShot\logs\app.log`。

| 字段 | 默认 | 说明 |
|---|---|---|
| `Hotkeys` | 见上表 | 动作→组合键字符串（`Ctrl+Alt+A` 格式；空串=禁用该热键） |
| `SaveFolder` | `图片\QuickShot` | 保存目录 |
| `NamingTemplate` | `QuickShot_{date}_{time}_{seq}` | 命名模板 |
| `ImageFormat` | `png` | `png` / `jpg` / `bmp` |
| `DefaultAction` | `copy` | Enter/双击完成动作：`copy` / `save` / `copy+save` / `none` |
| `SaveButtonDirect` | `false` | 工具栏「保存」直接落盘（否则弹对话框） |
| `ShowTrayTips` | `true` | 托盘气泡提示 |
| `DelaySeconds` | `3` | 延时截图秒数（1–10） |
| `ScrollActivateTarget` | `false` | 滚动截图后台滚轮无效时激活目标窗口（SendInput 回退） |
| `ColorFormat` | `hex` | 取色默认格式 `hex` / `rgb` |
| `OcrLanguage` | `""` | 空=跟随系统用户语言；可填 `zh-Hans-CN` 等 |
| `JpegQuality` | `90` | JPEG 质量 |

命名 token：`{date}`=yyyyMMdd、`{time}`=HHmmss、`{datetime}`、`{yyyy}{MM}{dd}{HH}{mm}{ss}`、`{seq}`=三位自动续接序号、`{w}{h}`=像素宽高。非法文件名字符自动替换为 `_`。

开机自启：HKCU `...\CurrentVersion\Run` 的 `QuickShot` 值（托盘菜单或设置中切换，免管理员）。

## 验收

见 [docs/ACCEPTANCE.md](docs/ACCEPTANCE.md)：单元测试、`--selftest` 无头验收、双屏实测记录与手动验收清单。

## 已知限制

1. **OCR** 依赖系统语言包「光学字符识别」功能；缺失时弹窗指引安装。精度为系统引擎水平，手写体/艺术字/复杂背景较弱。
   内置增强：小字自动 3x/2x 超采样、超高图分块识别、汉字间空格规范化。源本身字形损坏（如某些字体 fallback 渲染缺陷）时无法纠正。
2. **滚动长截图** 依赖目标窗口响应滚轮消息：浏览器/资源管理器/多数 Win32 与 Chromium 应用正常；忽略后台 `WM_MOUSEWHEEL` 的窗口（部分 UWP）需开启「激活目标窗口」回退。上限 30000px / 300 帧；连续无位移约 1.5s 自动结束。拼接为整像素平移匹配，目标开启平滑滚动动画时可能出现 ≤1px 接缝（可关闭平滑滚动规避）。
3. **马赛克/模糊为区域拖拽式**，非涂抹笔刷式（取舍见对标清单）。
4. **独占全屏 DirectX 游戏**可能截到黑屏（BitBlt 固有限制）；无边框窗口化正常。
5. **管理员权限窗口在前台时**，非管理员进程的全局热键会被 UIPI 拦截——以管理员身份运行本工具可解。
6. 窗口识别排除工具窗口与本进程窗口（贴图不会被识别为可截图窗口）。
7. 文字标注字体固定 Microsoft YaHei UI；暂不提供字体选择。
8. 混合 DPI 多屏按 PerMonitorV2 逐屏处理（本机双 100% 屏已实测；不同缩放组合建议按 ACCEPTANCE 步骤复核）。
9. 单屏且选区占满全屏时，旧系统（<Win10 2004）滚动进度窗可能入镜；2004+ 已用 `WDA_EXCLUDEFROMCAPTURE` 排除。
10. 不含录屏/GIF、云上传、翻译、历史库（明确取舍，见对标清单）。

## 验收证据

`artifacts/` 目录：`selftest/`（全屏/跨屏/标注/撤销/OCR 输入输出）、`ui-*.png`（UI 冒烟截图）、`ui-long-copy.png`（真实滚动长截图 480×5908）、`saved/`（模板命名落盘样例）、`fixture.ps1`（可复跑滚动靶窗）。详见 [docs/ACCEPTANCE.md](docs/ACCEPTANCE.md)。
