# 架构设计说明

## 1. 设计目标与边界

DeviceVision 面向中小型制造企业的内部设备监控与质检场景，目标是用一套可独立部署的轻量系统打通三条闭环：

1. **采集 → 存储 → 告警 → 处置**：采集端批量上报，服务端幂等入库、按阈值生成告警，管理端确认/解决；
2. **指令 → 执行 → 回报**：管理端下发指令，采集端轮询执行并回报结果，全链路留痕；
3. **视觉检测 → 上传 → 统计**：WPF 上位机完成检测并上传，平台汇总良率、缺陷分布并支持追溯。

明确不在范围内：真实相机/光源驱动、检测图片二进制存储、MQTT/OPC UA/S7 接入、多租户、SSO、MES/ERP 集成（见 README 第 1 节）。

## 2. 模块职责

| 项目 | 类型 | 职责 | 依赖 |
|---|---|---|---|
| `DeviceVision.Api` | ASP.NET Core Web API | 认证授权、设备/遥测/告警/指令/检测/看板/审计接口、静态管理后台、迁移与种子数据 | EF Core 9、Pomelo MySQL、SQLite、JWT Bearer、Serilog、Swashbuckle |
| `DeviceVision.Collector` | Worker Service | 拉取启用设备、模拟采集、批量上报、离线队列补传、指令轮询执行与回报 | `HttpClient`、`Microsoft.Extensions.Hosting` |
| `DeviceVision.Vision.Core` | 类库（net10.0） | 传统视觉检测算法、样例图生成、Modbus TCP 客户端、模拟 PLC、检测上传 API 客户端、待上传队列、ONNX 适配 | OpenCvSharp4、ONNX Runtime |
| `DeviceVision.Vision.App` | WPF（net10.0-windows） | 图像载入/显示、检测触发、结果展示、上传、PLC 发送、本机记录 | Vision.Core |
| `DeviceVision.Tests` | xUnit | API 集成测试（WebApplicationFactory + SQLite）、采集端/视觉/Modbus 单元测试 | 以上三个项目 |

模块之间没有循环依赖；`Vision.App` 不直接访问数据库，`Collector` 只通过 HTTP 与 API 交互。

## 3. 关键流程

### 3.1 遥测入库与告警

```text
Collector → POST /api/telemetry/batch (X-Api-Key)
  → TelemetryService.IngestAsync
      1. 校验设备存在且启用、数值有限、采集时间在 [now-30d, now+5m]
      2. 以 (DeviceId, SampleId) 去重（库内唯一索引 + 批内 HashSet）
      3. 写入 Telemetry，更新 Device.LastSeenAtUtc（在线判定依据）
      4. 按 Warning/Critical 阈值评估告警：
         同一设备 + 同一级别存在未解决告警（Open/Acknowledged）时不重复创建
  → 返回 { accepted, duplicates, rejected, alarmsCreated, errors }
```

### 3.2 指令闭环

```text
Operator/Admin → POST /api/devices/{id}/commands
  → 校验设备启用、类型白名单（set_interval/calibrate/reboot）、payload 结构
  → 写入 DeviceCommand(Status=Pending)
Collector → GET /api/collector/devices/{id}/commands/next
  → 取最早 Pending 指令，置 Sent + SentAtUtc 并返回；无指令返回 204
  → 本地执行（修改模拟采集间隔/校准/重启）
  → POST /api/collector/commands/{id}/result { success, message }
  → 置 Completed/Failed + CompletedAtUtc + ResultMessage（重复上报幂等）
```

### 3.3 视觉检测与上传

```text
WPF：载图/生成样例 → VisionInspector.Inspect（阈值、轮廓、最小外接矩形、mm 换算、OK/NG）
  → 可选 ONNX 模型推理（无模型自动跳过）
  → 自动/手动写 PLC（模拟或 Modbus TCP FC06）
  → JWT 登录（operator）→ POST /api/inspections
  → 网络/服务不可用时写入本地待上传队列，下次上传时自动补传
```

## 4. 数据模型

所有时间以 UTC 存储（`DateTime` 值转换器读取时统一标记为 `Utc`），前端按本地时区展示；枚举以字符串存储。

| 表 | 关键字段 | 索引 / 约束 |
|---|---|---|
| `Users` | UserName, DisplayName, PasswordHash, Role, IsActive, LastLoginAtUtc | `UserName` 唯一 |
| `DeviceGroups` | Name, Description | `Name` 唯一 |
| `Devices` | Code, Name, GroupId, Model, Location, Unit, WarningThreshold, CriticalThreshold, IsEnabled, LastSeenAtUtc | `Code` 唯一；`GroupId` 索引；分组删除受限（Restrict） |
| `Telemetry` | DeviceId, Value, Quality, SampleId, CollectedAtUtc, ReceivedAtUtc | `(DeviceId, CollectedAtUtc)`；`(DeviceId, SampleId)` 唯一（SampleId 可空，多次 NULL 允许） |
| `Alarms` | DeviceId, Severity, Message, TriggerValue, Status, CreatedAtUtc, Ack/Resolved 信息 | `(DeviceId, Status)`、`CreatedAtUtc` |
| `DeviceCommands` | DeviceId, Type, PayloadJson, Status, CreatedBy, SentAtUtc, CompletedAtUtc, ResultMessage | `(DeviceId, Status)` |
| `Inspections` | Station, ProductCode, BatchNo, Result, DefectType, Confidence, 测量/标准/公差, DurationMs, ImagePath, Source, OperatorName, InspectedAtUtc | `InspectedAtUtc`、`Result` |
| `AuditLogs` | UserId, UserName, Action, EntityType, EntityId, Detail, IpAddress, CreatedAtUtc | `CreatedAtUtc` |

删除策略：设备存在遥测/告警/指令历史时禁止删除（409），应改为停用；分组下存在设备时禁止删除；用户不提供删除，只允许停用。

## 5. 认证与授权

- **JWT**：HS256；Claims 为 `sub`、`name`、`displayName`、`role`、`jti`；`MapInboundClaims=false`，`NameClaimType=name`、`RoleClaimType=role`。默认有效期 480 分钟（可配）。
- **密码**：PBKDF2-HMAC-SHA256，100,000 次迭代，16 字节随机盐；校验使用固定时间比较；不存在的用户执行一次虚拟校验以降低时序差异。
- **密码策略**：至少 8 位且同时包含字母和数字。
- **API Key**：`X-Api-Key` 请求头，固定时间比较；仅用于 `/api/telemetry/batch` 与 `/api/collector/*`。密钥长度至少 16 位，未配置时启动失败。
- **角色矩阵**：

| 能力 | Viewer | Operator | Admin | Collector (ApiKey) |
|---|---|---|---|---|
| 查询设备/遥测/告警/指令/检测/看板 | 是 | 是 | 是 | 仅 `/api/collector/devices` |
| 设备/分组增删改 | 否 | 是 | 是 | 否 |
| 下发指令、确认/解决告警 | 否 | 是 | 是 | 否 |
| 上传检测记录 | 否 | 是 | 是 | 否 |
| 用户管理、审计日志 | 否 | 否 | 是 | 否 |
| 上报遥测、拉取/回报指令 | 否 | 否 | 否 | 是 |

- **登录限流**：固定窗口，默认 10 次/分钟（`RateLimit:LoginPermitPerMinute`），超限返回 429 ProblemDetails。
- **最后一个管理员保护**：不能停用或降级最后一个启用状态的 Admin（400）。
- **审计**：登录、用户增改、分组/设备增删改、指令创建/结果、告警确认/解决、检测上传写入 `AuditLogs`；仅 Admin 可查询。
- **管理后台**：令牌存放在 `sessionStorage`，关闭标签页即失效；遇到 401 自动退回登录页；所有动态内容经 HTML 转义输出。

## 6. 配置与环境

| 配置键 | 默认（appsettings.json） | 开发（Development） | 说明 |
|---|---|---|---|
| `Database:Provider` | `MySql` | `Sqlite` | 支持 `Sqlite` / `MySql` |
| `ConnectionStrings:Default` | 空 | `Data Source=App_Data/devicevision-dev.db` | 必填，否则启动失败 |
| `Jwt:Key` | 空 | 开发密钥 | 长度 ≥32；Production 禁止包含 `dev-only` |
| `Jwt:Issuer` / `Audience` | `DeviceVision` / `DeviceVisionClients` | 同左 | |
| `Jwt:ExpiresMinutes` | `480` | `480` | |
| `Collector:ApiKey` | 空 | `dev-collector-api-key-change-me` | 长度 ≥16，必填 |
| `Monitoring:OfflineAfterSeconds` | `120` | `120` | 超过该秒数无上报判为离线 |
| `RateLimit:LoginPermitPerMinute` | `10` | `60` | 登录限流 |
| `Cors:AllowedOrigins` | `[]` | `[]` | 为空时不启用跨域；前后端同源无需配置 |
| `Seed:DemoData` | `false` | `true` | 演示分组/设备/遥测/检测/指令 |
| `Seed:AdminPassword` | 空 | `Admin@12345` | 生产为空时生成随机密码并输出一次警告日志 |
| `Serilog:MinimumLevel:*` | Information | Information | 日志级别 |

启动即校验（fail-fast）：JWT Key 长度、Collector API Key 长度、连接字符串非空、Provider 合法、生产环境密钥强度。环境变量使用双下划线覆盖（如 `Jwt__Key`、`ConnectionStrings__Default`）。

**数据库初始化策略**：MySQL（生产）启动时执行 `Database.MigrateAsync()`，迁移由 MySQL 提供程序生成（`src/DeviceVision.Api/Data/Migrations`）；SQLite（开发/测试）使用 `EnsureCreatedAsync()`，修改模型后删除 `App_Data/devicevision-dev.db` 重启即可重建。原因：单一迁移集无法同时适配两种提供程序的 DDL，生产只需 MySQL 迁移。

## 7. 错误处理与日志

- 业务异常继承 `AppException`（`NotFoundException 404`、`ConflictException 409`、`BusinessRuleException 400`、`ForbiddenException 403`），由 `GlobalExceptionHandler`（`IExceptionHandler`）转换为 RFC 7807 `ProblemDetails`，包含 `type/title/status/detail/instance/traceId`。
- 模型校验失败由 `[ApiController]` 返回 `ValidationProblemDetails`（400）。
- JWT 401/403、API Key 401、限流 429 均返回 ProblemDetails JSON，管理后台统一读取 `detail` 提示。
- 未处理异常返回 500 通用文案并记录 Error 日志；`DbUpdateException` 映射为 409。
- Serilog：控制台 + 按天滚动文件（`logs/api-.log`，保留 14 天，`shared: true`）；`UseSerilogRequestLogging` 位于异常处理中间件外层，记录最终状态码与耗时；`traceId` 同时出现在响应和日志中。
- `/health` 执行数据库 `CanConnectAsync` 探测，返回 200 `Healthy` 或 503。

## 8. 可靠性与一致性

- **遥测幂等**：`(DeviceId, SampleId)` 唯一索引；批量内与跨请求重复均计入 `duplicates` 而不报错，采集端超时重试不会产生重复数据。
- **告警去重**：同一设备同一级别仅保留一条未解决告警；解决后再次越限会创建新告警。
- **离线补传**：采集端将发送失败的样本写入 `data/offline-queue.json`（原子写入、上限裁剪），后续周期先补传队列再发送新样本；4xx 视为永久失败直接丢弃，5xx/网络异常进入重试。
- **指令回报补偿**：采集端回报失败时暂存内存列表，后续周期重试；管理端重复回报幂等。
- **视觉上传补偿**：网络/5xx 时写入 `data/pending-inspections.json`，下次上传成功后自动按序补传；401 自动重新登录一次。
- **状态判定**：设备在线状态由 `LastSeenAtUtc` 与 `OfflineAfterSeconds` 实时计算，不存冗余状态列，避免状态漂移。

## 9. 视觉检测与工控

- **检测流程**：灰度化 → 3×3 高斯模糊 → Otsu 二值化 → 3×3 开运算 → 外轮廓 → 最大轮廓 → `MinAreaRect` → 取长边为宽度、短边为高度 → 除以 `PixelsPerMm` → 与 `StandardWidthMm ± ToleranceMm` 比较。轮廓点位于像素中心，测量时补偿 1 像素（详见 `VisionInspector` 注释）。
- **结果**：OK/NG、缺陷类型（偏大/偏小/未检测到目标）、实测宽高、耗时、轮廓面积、标注图（轮廓框、中心点、文字信息）。
- **模拟 PLC**：内存寄存器记录结果（1=OK，0=NG）与 `宽度 × 100`。
- **Modbus TCP**：自实现功能码 06（Write Single Register），每帧 12 字节，MBAP（事务号/协议 0/长度 6/单元号）+ PDU（06/地址/值）；校验事务号、功能码、地址与值回显；超时可配。默认结果寄存器 0、测量值寄存器 1、缩放 100。
- **ONNX 适配**：加载单输入（1×3×H×W）模型；支持单值 sigmoid 输出或 1×N 分类输出（自动判断是否已是概率并做 softmax）；模型缺失/加载失败时 `IsAvailable=false`，不影响传统视觉流程。检测框后处理未实现（`Boxes` 为空），接入检测类模型需按实际输出扩展。

## 10. 技术决策记录

| 决策 | 理由 | 代价 / 备注 |
|---|---|---|
| .NET 10（LTS） | 当前受支持的最新长期支持版本 | 依赖需兼容 net10.0 |
| EF Core 9.0.23 + Pomelo 9.0.0（MySQL） | Pomelo 是 MIT 许可的成熟 MySQL 提供程序；其最新稳定线为 9.x，EF Core 9 可在 .NET 10 运行时上运行；Oracle 官方提供程序为 GPL 许可，不适合闭源交付 | 非 EF Core 10；升级需等 Pomelo 10 或改用其他方案 |
| 开发/测试 SQLite，生产 MySQL | 本地零依赖即可运行与测试；生产使用常规关系库 | 两套提供程序，仅 MySQL 维护迁移；开发库改模型需删库重建 |
| 管理后台无构建单页（原生 JS/CSS） | 无 Node 工具链与外部 CDN 依赖，部署简单、离线可用 | 无组件化框架；复杂页面扩展成本较高 |
| 采集端采用模拟信号 + 离线队列 | 无真实设备也可完整演示与验收，同时保留真实接入的扩展点 | 真实 Modbus/串口采集需替换 `SimulatedSignalGenerator` |
| 自实现 Modbus TCP FC06 | 减少第三方库依赖，行为可控、可测试 | 仅支持写单寄存器，不支持批量/读取/RTU |
| ProblemDetails + 自定义 `IExceptionHandler` | 统一 API 错误契约，前端与第三方易处理 | 业务错误日志级别需与系统错误区分（已按 `AppException` 区分） |

## 11. 已知限制与演进建议

1. **MySQL 与容器路径**：构建环境无 Docker/MySQL 服务，集成测试使用 SQLite；MySQL 迁移与 `schema.sql` 已由 MySQL 提供程序生成并人工检查，但需在预发环境按部署手册做一次实连验证。
2. **WPF GUI**：算法、API 客户端、Modbus、待上传队列有自动化测试；界面本身未在无头环境启动，需在 Windows 桌面首次运行时按使用手册走一遍。
3. **ONNX**：仅提供分类式推理适配，检测框后处理与 GPU 配置需按模型补充；需要真实 `.onnx` 文件。
4. **检测图片**：只保存路径字符串，不存图片二进制；生产建议接入对象存储或文件服务。
5. **令牌**：无刷新令牌与吊销列表；短有效期可降低风险，后续可加刷新令牌与黑名单。
6. **规模**：单实例 API + 单库；遥测表数据量大时建议按时间分区/归档，并引入缓存与异步消息。当前索引可支撑中小企业单厂区规模。
