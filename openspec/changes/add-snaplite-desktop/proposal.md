## Why

在 Windows 11 上，将截图、标注、贴图、离线文字识别及既有 WindowTopMost 操作整合为一个轻量托盘工具。目标是日常操作无需切换应用，图片与文字留在本机，常驻资源可量化。

## What Changes

- [产品需求确认书](requirements.md)汇总七轮决定。按 Snipaste 2.11.3 Windows 用户功能核对，显式取消项优先。
- 支持原生截图编辑、贴图、长截图、拼接、本地历史与手动导出。保留本机窗口置顶交互。
- 支持本地识别、表格与扫码。先验证便携 OCR。取消翻译、云端识别、贴图分组和重启恢复。
- 按已确认范围开发，保留旧工具与用户数据。采用蓝色界面，文字直接在原图上选择、复制与粘贴。

## Capabilities

### New Capabilities

- `desktop-shell` 负责托盘、热键、设置和单实例命令。
- `capture-editor` 覆盖截图、标注、取色、长图及拼接。
- `desktop-pins` 覆盖桌面贴图和外部窗口置顶。
- `local-recognition` 覆盖离线文字、表格及条码识别。
- `history-output` 约束历史、导出和数据保留。
- `portable-runtime` 约束便携交付、资源预算和验证。

### Modified Capabilities

无。当前目录没有已发布的产品规格。

## Impact

新建独立应用，复用用户提供的 C# 窗口置顶逻辑。实际影响范围包括全局快捷键、剪贴板、窗口、用户主动设置的自启及本地文件。便携识别、混合 DPI 和资源占用需要专项验证。无旧数据迁移。
