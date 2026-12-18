# 验收步骤与记录

## 1. 自动化验收（已执行）

```powershell
.\build.ps1 -Test                 # 构建 + xunit 单元测试
.\src\QuickShot\bin\Release\net8.0-windows10.0.19041.0\QuickShot.exe --info
.\src\QuickShot\bin\Release\net8.0-windows10.0.19041.0\QuickShot.exe --selftest D:\chat-demo\QuickShot\artifacts\selftest
```

`--selftest` 覆盖：
- 多显示器枚举与虚拟屏尺寸（本机双 1920×1080）
- 全屏捕获尺寸 = 虚拟屏物理尺寸（3840×1080）
- 第二屏区域捕获与全屏图像素对齐（坐标/偏移正确性）
- 拖拽选区 800×600 → 10 种标注 → 合成渲染 → 撤销（数量+像素双重断言）→ 重做 → 右键删除命中
- OCR 引擎可用性与合成文字识别（含数字 12345）
- 滚动拼接：3000px 合成文档、帧高 500、步长 370，逐像素一致（无错位）
- 命名模板渲染与热键解析

单元测试（xunit）：拼接位移恢复（137/60/300）、无关帧高误差、静止帧检测、精确重建、撤销重做分支、命名 token/序号续接/非法字符、热键解析/原生映射、马赛克块均匀性、模糊方差下降、选区几何。

### 实测结果

执行时间：2026-12-18，环境见文末。

**构建与测试**
- `dotnet build QuickShot.sln -c Release`：0 错误 0 警告
- `dotnet test`：**27/27 通过**（拼接位移恢复 137/60/300、精确重建、静止帧、无关帧高误差、撤销重做分支、命名 token/序号/非法字符、热键解析与原生映射、马赛克均匀性、模糊方差、选区几何）
- `dotnet publish -r win-x64 --self-contained false`：7 个文件，`QuickShot.exe --info` 正常运行

**--selftest（真实屏幕，全部 PASS）**
```
monitors=2 virtual=3840x1080 @(0,0)
  \\.\DISPLAY1 1920x1080 @(0,0) dpi=96
  \\.\DISPLAY2 1920x1080 @(1920,0) dpi=96
PASS  monitors / full-size 3840x1080 / region-size 1920x1080
PASS  region-align  px=(11,24,49)          ← 第二屏区域与全屏捕获逐像素对齐
PASS  selection-drag 100,100,800,600       ← 拖拽选区
PASS  annotations-10 count=10              ← 10 种标注全部渲染
PASS  composite-size / undo-count / undo-pixels / redo-count / delete-hit
PASS  ocr-engine zh-Hans-CN                ← 系统中文 OCR 可用
PASS  ocr-text  QuickShot OCR 测试 12345
PASS  stitch-height height=3000 frames=8 mismatch=0
PASS  stitch-exact                        ← 3000px 拼接逐像素一致，无错位
PASS  naming / hotkey-parse
SELFTEST OK
```
产物：`artifacts/selftest/`（full.png、region.png、annotated.png、undone.png、ocr-input.png）。

**全局热键链路（真实冲突环境）**
- 本机 QQ/微信常驻，占用 Ctrl+Alt+A/F/C/O。启动时冲突检测正确触发：日志 `hotkey conflicts: Ctrl+Alt+A, Ctrl+Alt+F, Ctrl+Alt+C, Ctrl+Alt+O` + 托盘气泡提示。
- 临时把 Capture 改为空闲的 Ctrl+Alt+Q 后重启：注册探针（另一进程调用 RegisterHotKey）验证——
  - Ctrl+Alt+Q → 注册失败（QuickShot 已持有）✓
  - Ctrl+Alt+A → 注册失败（QQ 持有）✓
  - Ctrl+Alt+Shift+F9 → 注册成功（探针方法有效）✓
- 物理按键触发需真实键盘（本会话系统级输入被禁用，无法代按）；WM_HOTKEY→动作分发与管道命令走同一 HandleCommand，管道触发已验证。

**验收过程中发现并修复的缺陷**
1. 拼接器新增行数算反（应为 dy 而非 h-dy）——被「精确重建」单元测试捕获，修复后逐像素一致。
2. OCR 跨线程读取未冻结 RenderTargetBitmap 抛线程亲和异常——SelfTest 冻结后通过。
3. 覆盖层被外部关闭（Alt+F4）时会话状态泄漏导致后续命令被忽略——已加 Closed 兜底按取消处理。

**UI 自动化冒烟**
用户授权后已执行（Computer Use 窗口级键盘 + UIA invoke，未使用系统级输入）：

| 步骤 | 结果 |
|---|---|
| 覆盖层渲染 | 冻结屏 + 选区外压暗 + 放大镜（HEX/RGB/坐标/提示）+ 窗口自动识别青色高亮 ✓（artifacts/ui-loupe-windowdetect.png） |
| 键盘选区 | 方向键创建 480×320，8 向手柄 + 尺寸提示 + 完整工具栏（10 工具/色板/线宽/字号/撤销重做/贴图/长截图/OCR/保存/复制）✓（artifacts/ui-selection-toolbar.png） |
| 截图→复制 | Enter 完成 → 剪贴板图像 480×320 精确 ✓（artifacts/ui-copy.png） |
| 贴图 | 剪贴板贴图置顶渲染、白边阴影 ✓（artifacts/ui-pin.png）；Esc 关闭 ✓ |
| 设置冲突检测 | 设置 UI 完整（热键行/命名实时预览/选项）；点保存弹出「热键冲突」：列出 QQ/微信占用的 Ctrl+Alt+A/C/O 并阻止保存 ✓ |
| 滚动长截图 | 真实靶窗 300 行：40 帧拼出 480×5908，mismatch=0；后台滚轮无效时自动走「激活目标+SendInput」回退（日志可见）✓ |
| 保存+命名 | 工具栏「保存」直接落盘 `QuickShot_20261218_140420_001.png`（模板命名生效）✓ |
| OCR UI | 识别结果窗 + 自动复制剪贴板 ✓；引擎 zh-Hans-CN |

**UI 阶段发现并修复的缺陷**
4. **工具栏闪烁**（用户反馈）：三个诱因——每次鼠标移动给工具按钮赋新建画刷实例导致逐帧重绘；拖拽中工具栏跟随选区逐帧重排/跨屏显隐；标注层无变化也全量重绘。修复：冻结静态画刷+引用相等判断、拖拽期间隐藏工具栏（松手出现，沿用 QQ）、标注层按需重绘。
5. **OCR 小字乱码**：引擎对 <20px 字识别率骤降 → 识别前 3x（窄图）/2x（宽图）超采样；超高图竖切分块（块高≤4000 控制单块像素量，块间 64px 重叠去重、丢弃块底截断行）；Windows OCR 汉字间插空格 → CJK 邻接去空格、按 Lines 重建换行；分块跨 await 线程后 CopyPixels 触发 Freezable 线程亲和 → 位图 Freeze。selftest 增加 2400px 超高图与 14px 小字两条断言，均 PASS。
6. **测试靶窗字形损坏**：WinForms Consolas 的 CJK fallback 在非 DPI 感知进程下字形重叠，OCR「忠实读出乱码」并非引擎缺陷；靶窗改 Microsoft YaHei UI 后字形正常（artifacts/long-crop.png 为损坏字形证据）。
7. **工具栏持续闪烁（根因，用户二次反馈后定位）**：覆盖层 `AllowsTransparency=True` 使整屏窗口成为分层窗口，WPF 对其走软件光栅化——任何 hover/重绘都整窗重画 200 万像素，表现为操作项持续闪烁；前一轮修复只减少了触发源未移除软件渲染路径。根治：覆盖层本不需求逐像素透明（整屏铺满冻结图），去除 AllowsTransparency 改硬件渲染；另加刷新状态守卫（鼠标空移且状态不变时跳过 Measure/布局/重绘），放大镜更新独立于守卫保持跟随。修复后构建/27 测试/selftest 全绿，覆盖层截图清晰（commit 9900507）。贴图/延时/取色窗因真实透明需求保留分层，但仅小区域重绘。
8. **工具栏位置乱窜（左上↔复位跳变，用户三次反馈后定位）**：诊断日志显示 `Toolbar.DesiredSize` 在 895×39 与 1437×740 之间交替——工具栏内 ComboBox 在**无限约束 Measure** 下虚拟化面板展开全部项，期望尺寸漂移，定位公式被 clamp 到 (4,4) 即屏幕左上。根治：两个 ComboBox 固定 Height=24；另加保险（期望尺寸异常时改用有限约束复测）。位置对齐改为 QQ/微信惯例：**贴选区右下角**，下方不足翻上方、再不足收入选区内底部。间隔 3s 双截图哈希一致验证稳定。
9. **图标与配色按用户要求调整**：操作项全部图标化（微信/QQ 细线圆头单色风格）：贴图/长截图/OCR/保存/撤销/重做均为线性图标；完成=绿色√、取消=红色X；色板精简为 6 色（红黄绿蓝黑白）。
10. **操作项位置漂移（根因级修复）**：诊断证实子元素期望尺寸均正常（30×24 等）但工具栏 Border 的 `DesiredSize` 间歇返回 1237×639——`Measure(infinite)`/`DesiredSize` 在布局时序下不可靠，与 ComboBox 无关；据此计算的 Margin 被 clamp 到 (4,4) 即屏幕左上，下次刷新又复位，形成"乱窜"。根治：**彻底弃用 Measure/DesiredSize 定位**——工具栏/长截图提示移入独立 `ToolbarCanvas`，用 `ActualWidth/ActualHeight`（实际渲染尺寸）+ 选区计算锚点（`Canvas.SetLeft/SetTop`），并在 `LayoutUpdated` 重锚定；不再有任何无限约束测量。锚定规则沿用 QQ/微信：贴选区右下角，下方不足翻上方、再不足收入选区内底部。滚动/窗口缩放(DPI)/标注增删均经 Refresh+LayoutUpdated 重算，位置只随选区变化。
11. **配色收敛到 3 色**：红 #FF3B30（主色：默认标注/取消X/冲突提示）、蓝 #2B7FFF（强调：选区/手柄/选中态/放大镜/确认√/窗口识别）、白 #FFFFFF（中性：图标/文字/手柄面）；深色底面与压暗用中性黑/白透明度档（同族明暗），移除黄/橙/绿/紫/青/灰等散落色值。色板=红/蓝/白 3 色。线宽/字号下拉框按用户要求移除，改固定默认（线宽3px/字号18px）。
12. **操作项白色底 + 可拖拽把手 + 按钮优化**：工具栏/尺寸标签/长截图提示改白底（#F2FFFFFF），图标/文字改深色（中性黑），悬停/分隔/把手用黑色透明档，白底上白swatch加描边；保持 3 色族。工具栏左端新增点阵拖拽把手（CaptureMouse 自由移动，选区变化时重锚定）；按钮命中区统一 ≥28px、分组分隔、完成√置末位。

**并发操作说明**：验收期间用户同时在试用工具，自动化选区与用户拖拽相互覆盖，曾误将用户 GUI 页面滚动约一屏（Ctrl+Home 可恢复，已致歉）；此后不再对用户在用窗口做自动化输入，真实靶窗+OCR 的最终复核以 headless 断言覆盖，UI 复测留给用户。

**闪烁复测（新二进制已常驻）**：拖拽选区/绘制标注时工具栏应隐藏、松手出现；悬停移动时工具按钮不应闪烁。如仍可见闪烁请反馈具体操作路径。

## 2. 手动验收清单（对照需求）

| 验收项 | 步骤 | 预期 |
|---|---|---|
| 全局热键无焦点触发 | 聚焦任意第三方窗口（如浏览器），按 Ctrl+Alt+A | 立即进入截图选区；重复按 Esc 退出 |
| 热键冲突检测 | 先运行 QQ/微信占用 Ctrl+Alt+A，再启动 QuickShot | 托盘提示占用；设置中改键保存时列出冲突并阻止 |
| 截图—标注—复制 | Ctrl+Alt+A → 拖选 → R 画矩形 → T 输入文字 → Enter | 剪贴板含标注后图像，可粘贴到微信/画图 |
| 截图—标注—保存 | 同上 → Ctrl+S → 选目录保存 | PNG 落盘，命名符合模板；托盘提示路径 |
| 撤销 | 画 3 个标注 → Ctrl+Z ×3 → Ctrl+Y | 逐个消失/恢复 |
| 多屏坐标 | 在第二屏拖选，观察尺寸提示与放大镜坐标 | 坐标为物理像素（第二屏 x≥1920），保存图像无偏移 |
| 窗口吸附 | 选区模式悬停某窗口 → 单击 | 高亮 DWM 边界并整窗选中 |
| 长截图 | 浏览器打开长页面 → Ctrl+Alt+S → 框选页面区域 → Enter | 自动滚动拼接，停止后预览无明显错位，可保存 |
| 贴图 | 截图后点「贴图」或 Ctrl+Alt+P（剪贴板有图） | 置顶悬浮，滚轮缩放/Ctrl+滚轮透明度/双击关闭 |
| OCR | 截取含文字区域 → 工具栏 OCR | 弹出识别文本并自动复制 |
| 取色 | Ctrl+Alt+C → 移动 → 点击 | 复制 HEX；Ctrl 切换 RGB |
| 延时 | Ctrl+Alt+D | 倒计时后进入选区 |
| 托盘/自启 | 托盘菜单勾选开机自启 → 注销重登 | 自动常驻托盘 |

## 3. 实测环境

- Windows 10 专业版 22H2（19045），双显示器 1920×1080@100%，.NET SDK 8.0.428
