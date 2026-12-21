# DeviceVision 设备采集监控与视觉检测平台

面向中小型制造企业的轻量级设备物联网 + 机器视觉检测一体化平台。项目为**独立新建的完整交付物**，不依赖、不修改任何既有采集项目代码。

- **Web 服务**：ASP.NET Core Web API（.NET 10 LTS）+ EF Core + MySQL 8（生产）/ SQLite（开发与测试）
- **采集端**：.NET Worker 模拟采集端，支持分组采集、批量上报、断网离线补传、指令轮询执行
- **视觉上位机**：WPF + OpenCvSharp 传统视觉检测 + 模拟 PLC / Modbus TCP（FC06）+ 可选 ONNX Runtime 模型推理
- **管理后台**：无构建依赖的单页应用（`wwwroot`），登录、看板、设备、遥测、告警、指令、检测记录、审计日志

---

## 1. 功能边界

**已交付（In scope）**

| 模块 | 能力 |
|---|---|
| 身份与权限 | JWT 登录、角色 `Admin / Operator / Viewer`、采集端 `X-Api-Key`、登录限流、PBKDF2 密码哈希、最后一个管理员保护 |
| 设备管理 | 设备分组、设备 CRUD、启停、预警/严重阈值、在线/离线状态、最新遥测值 |
| 遥测与告警 | 批量上报（`sampleId` 幂等）、分页/时间范围查询、阈值告警自动生成与去重、告警确认/解决 |
| 指令闭环 | 管理端下发 `set_interval / calibrate / reboot`，采集端轮询执行并回报，状态机 `Pending → Sent → Completed / Failed` |
| 视觉检测 | OpenCvSharp 阈值分割 + 轮廓 + 最小外接矩形测量、OK/NG 判定、标注图；检测记录上传、良率与缺陷分布统计 |
| 工控与模型 | 模拟 PLC、Modbus TCP 写保持寄存器（FC06）；ONNX Runtime 分类式推理适配层（模型缺失时自动跳过） |
| 运维与安全 | ProblemDetails 统一错误、Serilog 请求日志与滚动文件、`/health`、审计日志、环境配置校验、CORS 白名单、安全响应头 |
| 交付与部署 | xUnit 自动化测试、Dockerfile、docker-compose（MySQL + API + Collector）、Nginx 示例、MySQL 迁移脚本、完整文档 |

**不在当前范围（Out of scope）**

- 真实工业相机驱动与光源控制（样例图与离线图片可完整演示流程）
- 检测图片二进制上传与对象存储（当前仅保存 `imagePath` 字符串）
- MQTT / OPC UA / S7 真实设备接入（采集端为模拟信号，PLC 仅实现 Modbus TCP FC06）
- 多租户、SSO、刷新令牌、MES/ERP 对接、消息队列与微服务拆分

---

## 2. 架构

```mermaid
flowchart LR
    subgraph Edge["现场 / 边缘"]
        C["DeviceVision.Collector<br/>采集端 Worker（模拟设备）"]
        V["DeviceVision.Vision.App<br/>WPF 视觉上位机"]
        PLC["模拟 PLC / Modbus TCP PLC"]
    end
    subgraph Server["服务端"]
        API["DeviceVision.Api<br/>ASP.NET Core Web API"]
        DB[("SQLite（开发/测试）<br/>MySQL 8（生产）")]
        WEB["管理后台 SPA<br/>wwwroot"]
    end
    C -->|"X-Api-Key：批量遥测 / 拉取指令 / 回报结果"| API
    V -->|"JWT：登录 / 上传检测记录"| API
    V -->|"Modbus TCP FC06"| PLC
    WEB -->|"JWT"| API
    API --> DB
    API -->|"静态文件托管"| WEB
```

## 3. 目录结构

```text
DeviceVisionPlatform/
├─ DeviceVisionPlatform.sln
├─ Directory.Build.props / .editorconfig / .gitignore
├─ dotnet-tools.json                 # 本地 dotnet-ef 工具清单
├─ src/
│  ├─ DeviceVision.Api/              # Web API + 管理后台静态页 + 迁移
│  │  ├─ Auth/                       # JWT、API Key、密码哈希
│  │  ├─ Common/                     # 异常类型、分页、选项
│  │  ├─ Contracts/                  # 请求/响应 DTO 与映射
│  │  ├─ Controllers/                # REST 控制器
│  │  ├─ Data/                       # DbContext、种子数据、Migrations
│  │  ├─ Domain/                     # 实体与枚举
│  │  ├─ Middleware/                 # 全局异常处理、数据库健康检查
│  │  ├─ Services/                   # 遥测入库、统计、看板、审计
│  │  ├─ wwwroot/                    # 管理后台（index.html / css / js）
│  │  └─ appsettings*.json
│  ├─ DeviceVision.Collector/        # 采集端 Worker（模拟信号、离线队列、指令执行）
│  ├─ DeviceVision.Vision.Core/      # 视觉算法、Modbus、API 客户端、ONNX 适配（可测试）
│  └─ DeviceVision.Vision.App/       # WPF 视觉检测上位机
├─ tests/DeviceVision.Tests/         # xUnit：集成 + 单元测试
├─ deploy/                           # Dockerfile、compose、Nginx、.env.example、MySQL 脚本
├─ scripts/smoke-test.ps1            # 冒烟验证脚本
└─ docs/                             # 架构、API、部署、使用手册、验收清单
```

## 4. 快速开始（本地开发）

**前置条件**：.NET 10 SDK、Git；可选 MySQL 8 或 Docker（本地开发默认使用 SQLite，无需安装数据库）。

```powershell
# 1. 还原并构建
dotnet restore DeviceVisionPlatform.sln
dotnet build DeviceVisionPlatform.sln

# 2. 启动 API（Development：SQLite + 自动演示数据 + Swagger）
dotnet run --project src/DeviceVision.Api

# 3. 另开终端启动采集端模拟器
dotnet run --project src/DeviceVision.Collector

# 4. 另开终端启动 WPF 视觉上位机（Windows）
dotnet run --project src/DeviceVision.Vision.App
```

| 地址 | 说明 |
|---|---|
| <http://localhost:5080> | 管理后台（单页应用） |
| <http://localhost:5080/swagger> | Swagger UI（仅 Development） |
| <http://localhost:5080/health> | 健康检查（含数据库探测） |
| `src/DeviceVision.Api/App_Data/devicevision-dev.db` | 开发数据库；删除后重启会重建并重新灌入演示数据 |

**开发环境默认账号**（仅 `appsettings.Development.json`，生产环境不会创建 operator/viewer）：

| 账号 | 密码 | 角色 |
|---|---|---|
| `admin` | `Admin@12345` | Admin：全部权限（含用户与审计日志） |
| `operator` | `Operator@12345` | Operator：设备/分组/指令/告警处理/检测记录 |
| `viewer` | `Viewer@12345` | Viewer：只读 |

采集端 API Key（开发）：`dev-collector-api-key-change-me`（请求头 `X-Api-Key`）。

## 5. 测试

```powershell
dotnet test DeviceVisionPlatform.sln
```

当前共 **40 个测试**（全部通过）：认证与 RBAC、设备/分组、遥测幂等与告警、指令生命周期、检测统计、看板、审计日志、采集端引擎与离线队列、OpenCvSharp 检测算法、Modbus TCP、视觉 API 客户端。

## 6. 生产部署（摘要）

```bash
cd DeviceVisionPlatform
cp deploy/.env.example deploy/.env      # 修改其中所有 change-this 值
docker compose -f deploy/docker-compose.yml --env-file deploy/.env up -d --build
docker compose -f deploy/docker-compose.yml ps
```

- API 容器监听 `127.0.0.1:8080`，由宿主机 Nginx 反向代理并提供 HTTPS（示例：`deploy/nginx/device-platform.conf`）。
- 首次启动时 API 自动执行 EF Core MySQL 迁移并创建管理员（密码取 `SEED_ADMIN_PASSWORD`；为空则随机生成并打印在 `docker compose logs api` 中）。
- 详细步骤、配置表、备份恢复、升级回滚与安全检查见 [docs/deployment.md](docs/deployment.md)。

## 7. 文档索引

| 文档 | 内容 |
|---|---|
| [docs/architecture.md](docs/architecture.md) | 模块职责、数据模型、认证授权、配置、错误处理、可靠性设计、技术决策与已知限制 |
| [docs/api.md](docs/api.md) | 认证方式、错误格式、分页约定、全部接口清单与调用示例 |
| [docs/deployment.md](docs/deployment.md) | 环境变量、Docker Compose、Nginx/HTTPS、初始化、备份恢复、升级回滚、上线检查清单 |
| [docs/user-guide.md](docs/user-guide.md) | 管理后台、采集端、视觉上位机（含 PLC / ONNX）使用说明与排障 |
| [docs/acceptance-checklist.md](docs/acceptance-checklist.md) | 交付验收矩阵、验证证据、已知限制 |
| [CHANGELOG.md](CHANGELOG.md) | 版本变更记录 |

## 8. 许可与交付说明

本项目为面向交付的独立工程，默认未声明开源许可；如需开源请由项目所有者补充 `LICENSE`。交付范围不包含任何第三方商业软件（HALCON / VisionPro 等）的授权或二进制文件。
