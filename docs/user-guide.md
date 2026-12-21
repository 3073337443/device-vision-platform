# 使用手册

## 1. 角色与权限

| 角色 | 能做什么 |
|---|---|
| `Admin` | 全部功能：设备/分组/指令/告警/检测记录、用户管理、审计日志 |
| `Operator` | 设备/分组增改删、下发指令、确认/解决告警、上传检测记录；不能管理用户与查看审计日志 |
| `Viewer` | 只读查看所有业务数据（不含审计日志与用户管理） |
| `Collector`（API Key） | 仅采集端接口：上报遥测、拉取并回报指令 |

## 2. 管理后台

访问 `http://localhost:5080`（生产为 `https://your-domain`）。

### 2.1 登录

输入用户名和密码。开发环境默认账号见 README；生产使用管理员提供的账号。登录成功后令牌保存在当前标签页会话中，关闭标签页即失效；令牌过期或失效会自动返回登录页。

### 2.2 概览

- 卡片：在线设备（含离线/停用/分组数）、今日检测（OK/NG）、今日良率、未处理告警（未处理/已确认/严重未关闭）、近 24 小时遥测与告警。
- 近 7 天检测与告警趋势表、最新告警列表、最新检测记录。

### 2.3 设备管理

- 筛选：分组、状态（在线/离线/停用）、名称或编码关键字。
- 在线判定：启用且最近一次上报在 `Monitoring:OfflineAfterSeconds`（默认 120 秒）内；停用设备始终显示“停用”。
- 新增/编辑设备（Operator/Admin）：编码唯一（字母数字 `_.-`）、名称、分组、单位、型号、位置、预警/严重阈值（严重不得低于预警）、是否启用。
- 删除：仅允许删除没有遥测/告警/指令历史的设备；有历史的设备会提示改为“编辑 → 取消启用”。分组下存在设备时不能删除分组。
- 「分组管理」：查看各分组设备数、新增分组、删除空分组。

### 2.4 遥测数据

按设备与时间范围查询，按采集时间倒序分页（每页 20 条）。时间输入为本机时区，查询时自动转换为 UTC。

### 2.5 告警中心

- 筛选状态与级别。
- Operator/Admin 可「确认」（Open → Acknowledged）与「解决」（→ Resolved）；Viewer 只读。
- 告警来源：采集值 ≥ 严重阈值生成“严重”，≥ 预警阈值生成“预警”；同一设备同一级别在未解决前不会重复生成。解决后再次越限会产生新告警。

### 2.6 指令中心

- 下发（Operator/Admin）：选择设备与指令类型。
  - `set_interval`：设置模拟采集端采样间隔（1–3600 秒），必须填写“采集间隔”。
  - `calibrate`：校准，清零模拟设备的零点偏移。
  - `reboot`：重启模拟设备，恢复默认采集参数。
  - 非 `set_interval` 指令可填可选 JSON 对象作为附加参数。
- 指令状态：`待下发` → 采集端拉取后 `已下发` → 执行后 `已完成` 或 `失败`；表格显示创建人、时间与执行结果。

### 2.7 检测记录

- 统计卡片：近 7 天检测总数、良率、平均耗时、NG 缺陷种类。
- 每日趋势与缺陷分布（Top 10）。
- 记录列表：按结果、工位筛选；展示检测时间、工位、产品/批次、结果、缺陷、宽度、置信度、耗时、来源/操作人。

### 2.8 审计日志（仅 Admin）

按动作关键字（如 `device.`、`command.`、`auth.login`）筛选，展示时间、用户、动作、对象、详情、IP。登录、设备/分组变更、用户变更、指令创建/结果、告警处理、检测上传均有记录。

## 3. 采集端模拟器（DeviceVision.Collector）

启动：`dotnet run --project src/DeviceVision.Collector`（开发），或由 Docker Compose 自动启动。

- 启动后调用 `GET /api/collector/devices` 获取启用设备，按设备默认间隔（默认 5 秒）生成模拟值并批量上报。信号围绕阈值下方波动，并按设备周期性产生越限尖峰，用于演示告警。
- 上报失败（网络异常或 5xx）：样本进入 `data/offline-queue.json`，后续周期先补传队列再发送新数据；4xx 视为无效数据丢弃。
- 每 3 秒轮询各设备 `commands/next`，执行 `set_interval`/`calibrate`/`reboot` 并回报结果；回报失败会在内存中重试。
- 常用环境变量：`Collector__ApiBaseUrl`、`Collector__ApiKey`、`Collector__TickSeconds`、`Collector__DefaultIntervalSeconds`、`Collector__BatchSize`、`Collector__QueueFilePath`。
- 日志示例：`Telemetry batch processed: accepted=6, ...`、`Executed command #2 (calibrate) ...`。

## 4. 视觉检测上位机（DeviceVision.Vision.App）

### 4.1 启动与界面

启动 `dotnet run --project src/DeviceVision.Vision.App` 或运行发布后的 exe。首次启动会在程序目录 `samples/` 生成：

| 文件 | 说明 |
|---|---|
| `sample-ok.png` | 宽 30.0 mm 的合格件（默认 10 px/mm） |
| `sample-ng.png` | 宽 30.35 mm 的超差件 |
| `sample-empty.png` | 无目标（仅少量噪点） |

顶部按钮：**打开图片**、**生成样例图**、**运行检测**、**上传结果**、**发送 PLC**。左侧为图像区域（勾选“显示检测标注图”可切换原图/标注图），右侧为结果、上传、PLC 与本机记录。

### 4.2 检测原理与结果

1. 灰度 → 高斯模糊 → Otsu 二值化 → 开运算 → 最大外轮廓 → 最小外接矩形。
2. 长边 / `PixelsPerMm` = 实测宽度，短边 / `PixelsPerMm` = 实测高度；与 `StandardWidthMm ± ToleranceMm` 比较。
3. 结果面板显示 OK/NG、说明、实测宽高、标准/公差、缺陷类型（偏大/偏小/未检测到目标）、耗时、轮廓面积与模型状态。
4. 适用于暗背景、亮目标（背光）的矩形类零件尺寸检测；其他场景需调整预处理或扩展算法。

### 4.3 上传到平台

1. 填写工位、产品编码、批次号。
2. 点击「上传结果」：首次会自动以 `Api.UserName/Password` 登录并缓存令牌（401 时自动重新登录一次）。
3. 成功显示记录编号；网络/服务不可用时写入 `data/pending-inspections.json` 并在后续上传时自动补传；参数错误（如工位为空）会直接提示原因。

### 4.4 PLC 通信

- 默认勾选“使用模拟 PLC”：结果写入内存寄存器（结果 1=OK / 0=NG，宽度×100），不产生网络连接。
- 取消勾选后按 `appsettings.json` 的 `Plc` 配置连接 Modbus TCP：功能码 06 连续写两个保持寄存器（默认结果寄存器 0、测量值寄存器 1，`ValueScale=100`，0 基协议地址）。可用 Modbus Slave 等工具模拟从站验证。
- 勾选“检测完成后自动发送 PLC”时每次检测后自动写入；也可手动点击「发送当前结果到 PLC」。

### 4.5 ONNX 模型（可选）

- 将分类式 `.onnx` 模型放到 `appsettings.json` 中 `Onnx.ModelPath` 指定位置，配置 `InputWidth/InputHeight` 与 `Labels`。
- 适配层假设单输入 `1×3×H×W`，输出为单值 sigmoid 或 `1×N` 类别概率/Logits；结果仅作为辅助信息显示在结果面板，不改变几何判定。
- 模型不存在或加载失败时状态栏显示“未配置模型/加载失败”，传统视觉检测与上传不受影响。

### 4.6 本机配置（`appsettings.json`，位于 exe 同目录）

```json
{
  "Vision": { "PixelsPerMm": 10.0, "StandardWidthMm": 30.0, "ToleranceMm": 0.10, "MinObjectAreaPx": 500, "BlurKernel": 3 },
  "Api": { "BaseUrl": "http://localhost:5080", "UserName": "operator", "Password": "Operator@12345" },
  "Plc": { "Mode": "Simulated", "Host": "127.0.0.1", "Port": 502, "UnitId": 1, "ResultRegister": 0, "ValueRegister": 1, "ValueScale": 100.0, "TimeoutMilliseconds": 1500 },
  "Onnx": { "ModelPath": "models/defect.onnx", "InputWidth": 224, "InputHeight": 224, "Labels": [] },
  "SamplesDirectory": "samples",
  "PendingUploadFile": "data/pending-inspections.json"
}
```

生产请将 `Api.BaseUrl` 改为 HTTPS 域名，并使用专用 Operator 账号。

## 5. 常见问题

| 问题 | 处理 |
|---|---|
| 打开页面后接口全部 401 | 重新登录；检查系统时间是否正确（JWT 有效期校验） |
| 设备显示离线但采集端在运行 | 确认采集端 API Key 与 API 一致；查看采集端日志是否 401/连接失败 |
| 指令一直“待下发” | 采集端未运行或设备被停用；采集端每 3 秒轮询一次 |
| 指令“已下发”但未完成 | 采集端执行中或回报失败；查看采集端日志与后端 `/api/commands/{id}` |
| 视觉检测结果偏差 0.1 mm | 核对 `PixelsPerMm` 标定值与公差；算法已补偿像素中心 1 像素 |
| 上传提示 401 | `appsettings.json` 中账号密码错误或被停用；用 curl 验证登录接口 |
| 上传提示“已加入待上传队列” | API 未启动或网络不可达；恢复后再次点击上传会自动补传 |
| Modbus 发送失败 | 核对 Host/Port/UnitId/寄存器地址；先用 Modbus Slave 监听验证；超时默认 1500 ms |
| 样例图检测结果不符合预期 | 确认 `PixelsPerMm`、`StandardWidthMm`、`ToleranceMm` 与样例生成参数一致（默认 10 px/mm、30.0 mm、0.10 mm） |
