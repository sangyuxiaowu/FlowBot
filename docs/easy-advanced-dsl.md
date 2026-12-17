# FlowBot DSL 使用说明

本文档介绍 FlowBot 当前已经实现并可直接使用的 DSL。它不是设计草案，也不是未来设想，而是面向当前项目代码和编辑器行为的正式说明。

## 1. 概览

FlowBot 现在有两种编辑方式：

- Easy 模式：面向可视化编辑，适合通过表单、步骤树和截图调试来编排流程。
- Advanced 模式：面向 DSL 编写，适合表达复用、提前返回、固定次数循环等更强的控制逻辑。

无论使用哪种模式，最终执行的都不是 DSL 文本本身，而是 DSL 编译后的 Core 流程模型。

## 2. 文件格式

FlowBot 流程文件统一使用 `.fbot` 扩展名，文件内容直接保存 DSL 源码。

一个最小示例如下：

```ts
// name: 测试游戏
// desc: 游戏广告自动化
// date: 2026-07-07
// schema: 2
// mode: advanced
// lang: flowbot-dsl-v1

flow main() {
  tap(520, 1600)
  delay(800)
}
```

文件头字段说明：

- `name`：流程显示名称
- `desc`：流程说明
- `date`：最后一次保存日期
- `schema`：文件格式版本
- `mode`：最后一次保存时的编辑模式，取值为 `easy` 或 `advanced`
- `lang`：DSL 语言版本，当前固定为 `flowbot-dsl-v1`
- `trigger`：可选的启动触发器 JSON 配置；图片模式的模板以 Base64 PNG 内嵌，随 `.fbot` 导入导出。建议在普通模式的触发器面板配置，不要手动修改模板数据。

Web 编辑器的普通模式和高级模式均可打开触发器配置，支持在截图上框选并生成图片模板；应用后仍需保存流程。触发器是流程级配置，不是插入到 `flow main()` 内的步骤。

## 3. 顶层结构

当前 DSL 的顶层规则如下：

- 必须存在且仅存在一个入口 `flow main() { ... }`
- 允许定义无参辅助函数 `function name() { ... }`
- 允许定义区域常量 `const name = { left, top, width, height };`
- 允许定义整数常量 `const name = 2000;`

示例：

```ts
const adDelay = 2000;
const rewardRegion = { left: 80, top: 300, width: 920, height: 1400 };

flow main() {
  delay(adDelay)
  ensureRewardPage()
  handleRewardAd()
}

function ensureRewardPage() {
  delay(500)
}

function handleRewardAd() {
  tap(520, 1600)
}
```

## 4. 函数复用

当前 DSL 已支持自定义函数复用，能力边界如下：

- 只支持无参函数
- 调用形式固定为 `name()`
- 调用在编译阶段内联展开，不是运行时解释调用
- 不支持递归
- 不支持返回值
- `return` 只表示提前结束当前函数

如果出现递归调用，会直接报错。

一个可工作的函数复用示例如下：

```ts
const rewardRegion = { left: 80, top: 300, width: 920, height: 1400 };

flow main() {
  ensureRewardPage()
  handleRewardAd()
}

function ensureRewardPage() {
  repeat(3) {
    if (textMatch(rewardRegion, "奖励", "Contains", "PpOcrV6Small")) {
      return
    }

    swipe(540, 1500, 540, 1100, 350)
    delay(500)
  }
}

function handleRewardAd() {
  findAndTap({
    region: rewardRegion,
    text: "去领取",
    className: "",
    recognition: "PpOcrV6Small",
    timeoutMs: 3000
  })
}
```

## 5. 当前支持的语法

### 5.1 控制结构

当前支持的控制结构有：

- `if (textMatch(...)) { ... } else { ... }`
- `repeatUntilText(...) { ... }`
- `repeat(count) { ... }`
- `return`
- 无参函数调用，例如 `ensureRewardPage()`

### 5.2 当前不支持的语法

当前明确不支持：

- 带参数函数
- 返回值
- 递归调用
- `class`
- `async / await`
- 外部模块导入
- 任意表达式求值
- 任意复杂对象常量；当前 `const` 只支持区域对象和整数常量

### 5.3 注释

当前 DSL 支持 `//` 单行注释。

- 文件头的 `// name:`、`// desc:` 等注释仍然用于元信息
- DSL 主体中的 `// ...` 会在解析时被忽略
- 支持独立注释行，也支持写在语句后面的行尾注释

示例：

```ts
// name: 测试游戏
// desc: 注释示例
// date: 2026-07-07
// schema: 2
// mode: advanced
// lang: flowbot-dsl-v1

const adDelay = 2000; // 广告加载等待时间

flow main() {
  // 先等广告入口稳定
  delay(adDelay)
  tap(520, 1600) // 点击奖励入口
}
```

## 6. 内置函数与语句

### 6.1 `if (textMatch(...)) { ... } else { ... }`

用途：根据区域识别结果执行命中分支或未命中分支。

签名：

```ts
if (textMatch(region, expectedText, matchMode, recognitionMode)) {
  // 命中分支
} else {
  // 未命中分支
}
```

参数：

- `region`：区域对象或区域常量
- `expectedText`：期望文本
- `matchMode`：文本匹配模式
- `recognitionMode`：文本识别模式

示例：

```ts
if (textMatch({ left: 120, top: 420, width: 420, height: 180 }, "跳过", "Contains", "PpOcrV6Small")) {
  tap(820, 260)
} else {
  delay(500)
}
```

### 6.2 `repeatUntilText(...) { ... }`

用途：每轮先做文字检测，未命中时执行循环体，直到命中或超过最大次数。

签名：

```ts
repeatUntilText(region, expectedText, matchMode, recognitionMode, maxAttempts, intervalMs) {
  // 循环体
}
```

示例：

```ts
repeatUntilText({ left: 80, top: 300, width: 920, height: 1400 }, "领取成功", "Contains", "PpOcrV6Small", 5, 800) {
  tap(540, 1600)
}
```

### 6.3 `repeat(count) { ... }`

用途：固定次数循环。

签名：

```ts
repeat(count) {
  // 循环体
}
```

说明：

- 这是 Advanced 专属语法
- 不属于 Easy 可回编子集

### 6.4 `return`

用途：提前结束当前函数。

说明：

- 不返回值
- 不会终止整个流程文件
- 只结束当前函数或当前复用逻辑块

### 6.5 `swipe(startX, startY, endX, endY, durationMs)`

用途：滑动屏幕。

示例：

```ts
swipe(540, 1500, 540, 1100, 350)
```

### 6.6 `tap(x, y)`

用途：点击坐标。

基础形式：

```ts
tap(520, 1600)
```

也支持点击上一条 OCR 命中的中心点：

```ts
tap(0, 0, from: "lastOcrMatch")
```

这里的 `0, 0` 仍然需要占位写出。

### 6.7 `delay(durationMs)`

用途：等待指定毫秒数。

```ts
delay(800)
```

### 6.8 `tone(toneKind, durationMs, useSystemTone)`

用途：播放提示音。

签名：

```ts
tone("Confirm", 300, true)
```

支持的 `toneKind`：

- `Beep`
- `Confirm`
- `Alert`
- `Error`

### 6.9 `vibrate(vibrationPattern, durationMs)`

用途：执行震动提醒。

签名：

```ts
vibrate("Success", 300)
```

支持的 `vibrationPattern`：

- `Short`
- `Double`
- `Long`
- `Success`
- `Warning`

### 6.10 `findAndTap({ ... })`

用途：在指定区域中查找目标并点击。

签名：

```ts
findAndTap({
  region: { left, top, width, height },
  text: "...",
  className: "...",
  recognition: "AccessibilityText" | "PpOcrV6Small",
  timeoutMs: 3000
})
```

说明：

- `region` 必填
- `recognition` 当前支持 `AccessibilityText` 和 `PpOcrV6Small`
- `text` 与 `className` 的组合含义取决于识别方式

示例：

```ts
findAndTap({
  region: { left: 80, top: 300, width: 920, height: 1400 },
  text: "去领取",
  className: "",
  recognition: "PpOcrV6Small",
  timeoutMs: 3000
})
```

### 6.11 `ocrBranchSwitch({ ... }) { ... }`

用途：在区域内做 OCR 多分支判断，并在命中后执行对应步骤。

签名：

```ts
ocrBranchSwitch({
  region: { left, top, width, height },
  overlapThresholdPercent: 70,
  storeLastMatch: true,
  useDetection: true
}) {
  case ({ left: 100, top: 200, width: 120, height: 60 }, "双倍", "Contains") {
    tap(0, 0, from: "lastOcrMatch")
  }

  default {
    delay(500)
  }
}
```

说明：

- `ocrBranchSwitch` 固定代表 `PpOcrV6Small` 能力
- 不接受 `recognition` 参数
- `case` 的三个参数依次是：分支区域、期望文本、匹配方式
- `default` 分支可选
- `storeLastMatch: true` 时可配合 `tap(0, 0, from: "lastOcrMatch")` 使用

### 6.12 `mediaMute(muted)`

控制系统媒体音量，不改变铃声、通知或闹钟音量。手机端和网页端均可选择“系统媒体静音”步骤：打开开关保存当前媒体音量并静音，关闭开关恢复原音量。

```ts
flow main() {
  mediaMute(true)
  tap(520, 1600)
  delay(30000)
  tap(980, 100)
  mediaMute(false)
}
```

示例中的等待时间和关闭坐标需按广告页面调整，也可以使用文字识别判断广告结束后再恢复音量。

- `true`：保存当前媒体音量并设为 0；重复开启不会覆盖第一次保存的音量。
- `false`：恢复保存的媒体音量；尚未开启静音时不做任何修改。
- 流程正常结束、取消或执行异常时，都会尝试恢复尚未恢复的音量。应用被系统强制结束不在此保障范围内。
- 静音步骤的单步测试会保持静音 3 秒后恢复原音量，便于试听效果；取消或测试异常时也会尝试恢复。恢复音量步骤的单步测试没有等待时间。

## 7. 支持的枚举值

### 7.1 文本匹配模式

- `Contains`
- `Equals`
- `StartsWith`
- `EndsWith`

### 7.2 文本识别模式

- `AccessibilityText`
- `PpOcrV6Small`

注意：`ocrBranchSwitch` 不接受识别模式参数，它固定使用 `PpOcrV6Small`。

## 8. Easy 与 Advanced 的边界

下面这些 DSL 能力一旦使用，流程就不再属于 Easy 可回编子集：

- 辅助函数定义
- 函数调用
- `repeat(count)`
- `return`
- 顶层除了 `flow main()` 之外还有额外 `flow` 或 `function`
- `const` 区域常量

这意味着：

- Easy 模式可以生成 DSL
- Advanced 模式可以编辑更强语法
- 但不是所有 Advanced 脚本都能切回 Easy 模式

如果脚本超出 Easy 子集，编辑器会拒绝切回普通模式，并给出原因列表。

## 9. 错误提示与格式化

当前 DSL 支持：

- 语法校验
- 语义校验
- Easy 子集分析
- 自动格式化
- 错误定位到行列

典型错误包括：

- 缺少 `flow main()`
- 调用了未定义函数
- 递归调用
- `ocrBranchSwitch` 非法传入 `recognition`
- 参数数量或对象结构不正确

## 10. 一个完整示例

```ts
// name: 奖励页流程
// desc: 进入奖励页后识别并点击目标入口
// date: 2026-07-07
// schema: 2
// mode: advanced
// lang: flowbot-dsl-v1

const rewardRegion = { left: 80, top: 300, width: 920, height: 1400 };

flow main() {
  ensureRewardPage()
  clickRewardButton()
}

function ensureRewardPage() {
  repeat(3) {
    if (textMatch(rewardRegion, "奖励", "Contains", "PpOcrV6Small")) {
      return
    }

    swipe(540, 1500, 540, 1100, 350)
    delay(500)
  }
}

function clickRewardButton() {
  findAndTap({
    region: rewardRegion,
    text: "去领取",
    className: "",
    recognition: "PpOcrV6Small",
    timeoutMs: 3000
  })
  tone("Confirm", 300, true)
}
```