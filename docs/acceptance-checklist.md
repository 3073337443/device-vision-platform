# 交付验收清单

- 项目：DeviceVision 设备采集监控与视觉检测平台
- 版本：v1.0.0（2026-12-21）
- 验收方式：文档检查 + 自动化测试 + 本地冒烟运行；生产上线前需按 `docs/deployment.md` 第 11 节完成预发验证

## 1. 交付要求对照

| 交付要求 | 实现情况 | 证据 |
|---|---|---|
| 不修改、不迁移原有项目代码，从零新建完整项目 | 独立解决方案 `DeviceVisionPlatform.sln`，5 个项目全部新建，无对既有采集项目的引用 | 目录结构、`DeviceVisionPlatform.sln`、各 `.csproj` |
| 清晰的功能边界 | README 第 1 节明确 In scope / Out of scope；不包含真实相机驱动、图片二进制、MQTT 等 | `README.md` §1 |
| 清晰的目录结构 | Api / Collector / Vision.Core / Vision.App / Tests 分层，Api 内按 Auth、Contracts、Controllers、Data、Domain、Middleware、Services、wwwroot 划分 | `README.md` §3 |
| 完整核心业务流程 | ① 遥测上报 → 幂等入库 → 阈值告警 → 确认/解决；② 指令创建 → 采集端拉取执行 → 回报 → 状态跟踪；③ 视觉检测 → 上传 → 良率/缺陷统计；④ 看板汇总 | `docs/architecture.md` §3；集成测试；冒烟记录 |
| 基础权限与安全控制 | JWT + RBAC（Admin/Operator/Viewer）、采集端 API Key、PBKDF2 密码哈希、密码策略、登录限流、最后一个管理员保护、审计日志、安全响应头、生产密钥校验、删除保护 | `docs/architecture.md` §5；`AuthTests`、`CommandTests`、`DeviceTests` |
| 配置与环境区分 | 基础 / Development / Production 配置；环境变量覆盖；启动 fail-fast 校验；SQLite 开发、MySQL 生产 | `appsettings*.json`、`docs/deployment.md` §3 |
| 错误处理与日志 | 统一 ProblemDetails（含 traceId）；全局异常处理；Serilog 控制台 + 滚动文件 + 请求日志；`/health` | `Middleware/GlobalExceptionHandler.cs`、`Program.cs`、`docs/architecture.md` §7 |
| 必要测试 | 40 个 xUnit 测试：认证/RBAC、设备/分组、遥测/告警、指令、检测统计、看板、审计、采集端引擎与离线队列、视觉算法、Modbus TCP、视觉 API 客户端 | `tests/DeviceVision.Tests`；`dotnet test` 结果 |
| 部署说明 | Dockerfile（API/Collector）、docker-compose（MySQL 8 + API + Collector）、Nginx 示例、`.env.example`、MySQL 迁移与幂等脚本、手工部署与 systemd 示例、备份恢复/升级回滚 | `deploy/`、`docs/deployment.md` |
| 使用文档 | 管理后台、采集端、视觉上位机、PLC/ONNX 配置、排障 | `docs/user-guide.md`、`docs/api.md` |
| 可运行、可维护、可部署 | 构建 0 警告 0 错误；测试 40/40；开发模式 API + 采集端 + 冒烟脚本实测通过；Swagger 与管理后台可访问；代码分层清晰、注释与文档齐全 | 见第 2 节验证记录 |

## 2. 验证记录（2026-12-21，Windows + .NET 10.0.405）

| 项目 | 结果 |
|---|---|
| `dotnet build DeviceVisionPlatform.sln -c Debug` | 成功：0 警告，0 错误；5 个项目全部生成（含 `net10.0-windows` WPF） |
| `dotnet test tests/DeviceVision.Tests` | 通过：40 / 40，失败 0，跳过 0（约 6 秒） |
| 数据库迁移 | `dotnet ef migrations add InitialCreate` 成功；生成 `Data/Migrations/*_InitialCreate.cs` 与模型快照；`dotnet ef migrations script --idempotent` 生成 `deploy/mysql/schema.sql`（MySQL DDL，已人工抽查） |
| 管理后台 JS | `node --check wwwroot/js/app.js` 通过 |
| 冒烟运行（Development，SQLite） | `scripts/smoke-test.ps1` 通过：`health=OK, user=admin, devices=6, online=6, telemetryAccepted=1` |
| 采集端实测 | 日志：`Telemetry batch processed: accepted=6, duplicates=0, rejected=0, alarmsCreated=1`；`Executed command #2 (calibrate) for device CNC-01-VIB: success=True`；接口确认指令 #2 状态 `Completed`、结果“已完成零点校准” |
| 看板数据 | `devices=6, online=6, telemetry24h=313, alarmsOpen=2`（采集端运行约 30 秒后） |
| 管理后台与文档入口 | `GET /` 200（2,962 bytes）；`GET /js/app.js` 200（48,775 bytes）；`GET /swagger/index.html` 200（Development） |
| 视觉算法 | 单元测试覆盖 OK / 偏大 / 偏小 / 无目标 / 空图异常 / 样例图落盘重载 / ONNX 缺模型降级；标注图写出成功 |
| Modbus TCP | 本地 TcpListener 模拟从站验证：写寄存器 [0]=1、[1]=3005（30.05 mm × 100）；无服务时返回失败结果 |
| 视觉上传客户端 | 对测试 API 完成登录、上传 201、空工位 400、错误密码 401 的验证 |

## 3. 已知限制与上线前必须确认项

| 项目 | 现状 | 上线前动作 |
|---|---|---|
| MySQL 实连与 Docker Compose | 构建环境无 Docker/MySQL 服务，未执行 `docker compose up` 与 MySQL 实连；SQLite 路径已完整测试，MySQL 迁移/脚本已生成并检查 | 在预发环境按 `docs/deployment.md` 启动 compose，确认迁移、健康检查、登录、采集端、视觉上传全链路 |
| WPF 图形界面 | 已编译通过；检测算法、API 客户端、Modbus、队列有自动化测试；未在无头环境人工启动窗口 | 在 Windows 桌面运行 `DeviceVision.Vision.App`，依次验证：样例图检测、上传、模拟 PLC、Modbus TCP（可选） |
| 真实 PLC / 相机 | 仅模拟 PLC 与离线图/样例图；Modbus 仅 FC06 写单寄存器 | 现场确认寄存器地址、单元号、超时；相机接入需实现采集适配 |
| ONNX 模型 | 适配层仅支持分类式输出，检测框后处理为空；无真实模型文件测试 | 放入真实模型，按输出结构核对 `Labels` 与后处理 |
| 管理后台浏览器自动化 | JS 语法检查通过、页面与静态资源 200；未做浏览器端 E2E | 手工走一遍各菜单与角色权限（admin/operator/viewer） |
| 检测图片存储 | 仅保存 `imagePath` 字符串 | 如需图片追溯，接入对象存储或文件服务 |

## 4. 验收结论

- 功能、权限、配置、错误处理、日志、测试、部署与文档交付项均已完成；本地可运行性经自动化测试与冒烟运行验证。
- 建议结论：**有条件通过**——完成第 3 节中 MySQL/Compose 预发验证与 WPF 桌面手工验证后，可进入正式上线。

验收人：________　日期：________　意见：____________________
