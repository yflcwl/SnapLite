## ADDED Requirements

### Requirement: 单实例与托盘
系统 SHALL 提供需求第 02 节的单托盘、默认按键、冲突反馈和单实例命令。

#### Scenario: 按键已被占用
- **WHEN** 已有程序占用 F1 或 Ctrl+Alt+T
- **THEN** 说明冲突并保留托盘替代操作，不改旧程序，未冲突按键可用

#### Scenario: 修改失败
- **WHEN** 将已生效的按键改为冲突键
- **THEN** 回到有效绑定，允许重试或禁用

#### Scenario: 命令行再次启动
- **WHEN** 已有实例时依次使用 snip、paste、ocr、hide、quit
- **THEN** 各动作均由同一实例处理，不留下额外常驻实例

### Requirement: 设置与输入
系统 SHALL 提供需求第 09 节的首选项、主题与输入控制。

#### Scenario: 双击托盘
- **WHEN** 用户双击默认托盘图标
- **THEN** 仅打开首选项，不额外进入截图

#### Scenario: 暂停与恢复
- **WHEN** 暂停全局键或切换到设为排除的应用
- **THEN** 对应快捷键不触发，解除限制后正常响应

#### Scenario: 设置持久性
- **WHEN** 切换配色、编辑按键并重启
- **THEN** 设置保留，恢复单项不重置其他项，全部恢复不清除截图历史
