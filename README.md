# FlowBot

FlowBot 是一个基于 **.NET MAUI / .NET 10** 的 Android 自动化编排工具，用来把点击、滑动、等待、文字判断、查找并点击、提示音和震动等动作组合成可复用的流程。

## 功能概览

- 多流程首页：应用首页展示流程列表，支持新增、导入、打开日志和关于页面。
- 流程快捷操作：在首页左滑流程卡片，可设为默认、编辑或删除；点击播放按钮可直接运行该流程。
- 可视化流程编辑：通过表单维护流程描述、步骤参数、步骤顺序和嵌套步骤，无需手写 DSL。
- Easy / Advanced 双模式：普通模式面向可视化编排，高级模式直接编辑 FlowBot DSL，并支持格式化、源码校验和切回 Easy 子集检查。
- 坐标与区域定位：点击坐标、滑动路径、文字识别区域都提供独立高亮按钮，方便在真实屏幕位置校准。
- 单步骤测试：可单独测试主步骤、条件分支步骤和循环体步骤，并在屏幕上闪烁提示位置、区域或 OCR 命中框。
- 条件与循环：支持文字条件判断、命中 / 未命中分支，以及“重复直到文字出现”的循环体编排。
- 双通道文字能力：既支持 Android 无障碍节点文本，也支持 SimdPaddleOCR PP-OCRv6 small 模型做截图 OCR。
- 查找并点击：支持按无障碍节点条件或 OCR 文本结果定位目标，并自动点击命中区域。
- 导入导出：流程统一导出为基于 DSL 的 `.fbot` 文件，也可从文件选择器或系统打开方式导入。
- 远程 Web 编辑：手机开启远程编辑后，可在同一局域网电脑浏览器中编辑流程、捕获 / 上传流程截图、框选坐标区域、测试 OCR 步骤或 FindAndTap OCR 步骤，并下载或拖入 `.fbot` 流程文件。
- 执行日志：记录最近的流程执行结果，支持在日志页查看和清空。
- 通知栏快捷执行：前台服务通知展示当前默认流程，点击通知按钮可直接运行默认流程。
- 启动触发器：流程启动后按区域监听文字或固定图片，支持单次和多次触发。

## 支持的步骤类型

- 文字条件判断：读取指定屏幕区域内的无障碍文本，并按包含、完全相等、开头、结尾规则匹配。
- 重复直到文字出现：按最大次数和间隔重复检测文字，未命中时可执行循环体步骤。
- 查找并点击：按类名 / 文本描述查找无障碍节点，或对截图区域执行 PP-OCR 检测 + 识别，命中后点击目标。
- 滑动屏幕：按起点、终点和时长执行滑动手势。
- 点击坐标：点击指定屏幕像素坐标。
- 等待延时：暂停指定毫秒数。
- 播放提示音：播放短促、确认、提醒或错误提示音。
- 震动提醒：执行短震动、双击震动、长震动、成功节奏或警告节奏。

## OCR 与查找并点击

- 文字识别相关步骤支持两种识别方式：`无障碍文本` 与 `PP-OCRv6 小模型`。
- `无障碍文本` 依赖当前界面的无障碍节点树，适合可访问文本完整的应用界面。
- `PP-OCRv6 小模型` 使用 `SimdPaddleOCR` 和内置的 PP-OCRv6 small 模型，对截图区域执行 `det -> rec` 流程。
- `查找并点击` 在 OCR 模式下会先检测文本框，再识别每个文本框内容；命中后点击四点框的几何中心点。
- `查找并点击` 在无障碍模式下要求“类名”和“文本/描述”至少填写一个；在 OCR 模式下要求“文本/描述”不能为空。
- 当识别区域的 `Left / Top / Width / Height` 四个值都为 `0` 时，表示不限制区域，直接对整张截图搜索。

当前 OCR 引擎使用 `Sdcb.SimdPaddleOCR 3.0.0`，small 模型由 `Sdcb.SimdPaddleOCR.Models.ChineseV6Small 1.0.0` 提供并嵌入应用程序集，不再依赖 ONNX Runtime 或单独的 ONNX 文件。

## 使用说明

可在 [GitHub Releases](https://github.com/sangyuxiaowu/FlowBot/releases) 下载最新 APK。

1. 安装并打开 FlowBot。
2. 首页顶部如出现权限提示，按提示启用系统权限：
   - 无障碍服务：启用 **FlowBot Automation**，用于读取屏幕文字并执行点击 / 滑动。
   - 悬浮窗权限：用于高亮坐标、滑动路径和识别区域。
3. 在首页右上角菜单中新建或导入流程。
4. 点击流程卡片进入编辑页，默认可在 Easy 模式下添加步骤并填写坐标、区域、文字匹配规则等参数；如需复用、固定次数循环或直接改源码，可在右上角菜单切换到 Advanced 模式。
5. 使用“高亮点击位置”“高亮滑动路径”“高亮识别区域”校准位置，再使用“测试此步骤”验证行为。
6. 如果步骤类型是“查找并点击”且识别方式为 `PP-OCRv6 小模型`，测试页会直接显示 OCR 命中的四点框和点击点，便于调节区域与文本。
7. 返回首页后可点击流程卡片右侧执行按钮运行流程；左滑流程卡片可设为默认、编辑或删除。
8. 在通知栏可快捷执行默认流程；在首页菜单的“执行日志”中查看最近运行结果。

### 启动触发器

在流程编辑页的“启动触发器”中启用并保存配置。启动流程后会先监听，命中时执行该流程的步骤；未启用时仍直接执行。

- 选择无障碍文本、PP-OCR 或图片相似度，填写屏幕像素区域、检测间隔和对应条件。可用“测试触发器”在 5 秒内切换到目标界面，随后返回查看结果和总耗时。
- 图片模式先在流程概览选择一张与当前手机分辨率一致的测试截图，填写区域后点击“截取区域作为模板”，再保存。模板随 `.fbot` 文件导入导出。相似度按固定位置 RGB 像素差计算，不搜索位置或缩放；背景、主题和动画变化可能影响准确率。
- 关闭“多次触发”时，命中后执行一次并结束；开启后持续监听，仅在目标从未命中变为命中时执行。目标持续存在不会反复触发；动作执行期间的新命中会被忽略，不排队、不并发，需再次消失并出现才能触发。
- 手动急停会停止监听并取消动作。检测或动作失败时监听停止并记录日志。截图识别需要 Android 11 及以上；截图频率受系统限制，间隔设置并不保证实际检测周期，持续监听也会消耗电量。

## 远程 Web 编辑

当流程较复杂、需要频繁调整坐标或嵌套步骤时，可以在电脑浏览器中编辑：

1. 确保手机和电脑连接到同一局域网。
2. 在 FlowBot 首页右上角菜单进入“远程”，开启远程编辑。
3. 按手机提示，在电脑浏览器打开显示的 `http://局域网地址:端口`。
4. 在 Web 页面中选择流程，可新增流程、保存流程、调整步骤顺序和编辑子流程；也可以在编辑区顶部切换 Easy / Advanced 模式。
5. 可让手机捕获当前整屏作为流程截图，也可从电脑上传截图；点击或拖拽截图会按当前步骤类型写入点击坐标、滑动路径或识别区域。
6. Web 编辑器同样支持“查找并点击”步骤，可单独选择 `无障碍文本` 或 `PP-OCRv6 小模型`。
7. “手机测试”会调用手机端能力测试当前步骤；如果当前流程已经保存测试截图，那么 OCR 相关步骤会优先使用这张流程截图做离线测试，结果更稳定，也更接近 App 内置测试页表现。
8. Advanced 面板支持直接编辑 DSL、格式化源码、下载 `.fbot`，也支持拖入 `.fbot` 文件载入内容后再应用。
9. 普通模式和高级模式均可通过“启动触发器”配置监听。可直接获取或上传截图，拖拽框选区域，图片模式会自动生成模板；应用后需保存流程。

> 屏幕文字读取依赖 Android 无障碍树中可见控件的 `Text` / `ContentDescription`。如果目标应用没有暴露可访问文本，可改用 PP-OCR 模式。坐标均为屏幕像素坐标。

## 项目结构

```text
src/
  FlowBot.App/      # .NET MAUI Android 应用、页面、Android 平台能力、远程编辑服务和 OCR 资源
  FlowBot.Core/     # 自动化模型、序列化和流程执行器
docs/
  iconfont.md       # 图标字体说明
  easy-advanced-dsl.md # FlowBot DSL 使用说明
  排查.md           # adb 日志排查命令
script/
  readme.md         # PP-OCR 本地测试脚本说明
publish.ps1         # Release APK 发布脚本
```

## 本地构建

环境要求：

- .NET 10 SDK
- .NET MAUI Android workload
- Android SDK / adb
- Android 设备或模拟器，最低支持 Android 7.0（API 24）

常用命令：

```powershell
dotnet build .\src\FlowBot.App\FlowBot.App.csproj
```

## 生成 Release APK

发布脚本会生成签名 APK，需要先配置签名环境变量：

```powershell
$env:ANDROID_KEYSTORE_FILE="D:\path\flowbot.keystore"
$env:ANDROID_KEYSTORE_ALIAS="your-alias"
$env:ANDROID_KEY_PASS="your-key-password"
$env:ANDROID_STORE_PASS="your-store-password"
```

生成 APK：

```powershell
.\publish.ps1
```

输出文件通常位于：

```text
src\FlowBot.App\bin\Release\net10.0-android\com.sangyuxiaowu.flowbot-Signed.apk
```

## 推送到手机

确认设备已连接：

```powershell
adb devices
```

安装最新签名包：

```powershell
adb install -r .\src\FlowBot.App\bin\Release\net10.0-android\com.sangyuxiaowu.flowbot-Signed.apk
```

启动应用：

```powershell
adb shell monkey -p com.sangyuxiaowu.flowbot -c android.intent.category.LAUNCHER 1
```

正式包测试：

```
.\publish.ps1; adb install -r .\src\FlowBot.App\bin\Release\net10.0-android\com.sangyuxiaowu.flowbot-Signed.apk; adb shell monkey -p com.sangyuxiaowu.flowbot -c android.intent.category.LAUNCHER 1
```

## 调试日志

常用 adb 日志命令见 [docs/排查.md](docs/排查.md)。
