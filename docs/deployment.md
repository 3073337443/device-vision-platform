# 部署手册

## 1. 部署拓扑

```text
Internet / 厂内网络
        │  HTTPS 443
   ┌────▼────────────┐
   │ Nginx（宿主机）  │  反向代理 + TLS 终止
   └────┬────────────┘
        │ http://127.0.0.1:8080
   ┌────▼─────────────────────────────┐  docker compose 网络 backend
   │ api（DeviceVision.Api）          │──► mysql:3306（MySQL 8，仅内网）
   │ collector（DeviceVision.Collector）│──► api:8080（X-Api-Key）
   └──────────────────────────────────┘
Windows 工作站：DeviceVision.Vision.App（WPF）──HTTPS──► Nginx ──► api
```

推荐最低配置：2 vCPU / 4 GB 内存 / 40 GB 磁盘的 Linux 云服务器（Ubuntu 22.04/24.04）。

## 2. 环境要求

| 方式 | 要求 |
|---|---|
| Docker 部署（推荐） | Docker Engine 24+、Docker Compose v2；无需在宿主机安装 .NET 或 MySQL |
| 手工部署 | .NET 10 ASP.NET Core Runtime、MySQL 8.0、Nginx；可选 systemd |
| 视觉上位机 | Windows 10/11 x64，.NET 10 Desktop Runtime（或使用自包含发布包） |
| 本地开发 | .NET 10 SDK、Git（SQLite 由程序自动创建，无需数据库服务） |

## 3. 配置项

生产环境通过环境变量覆盖（双下划线表示层级），不要修改仓库中的 `appsettings.json` 存放密钥。

| 环境变量 | 必填 | 示例 | 说明 |
|---|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | 是 | `Production` | compose 已设置 |
| `Database__Provider` | 是 | `MySql` | 生产必须为 `MySql` |
| `ConnectionStrings__Default` | 是 | `Server=mysql;Port=3306;Database=devicevision;User=devicevision;Password=***` | 密码建议仅使用字母数字 `-_`，避免连接串转义问题 |
| `Jwt__Key` | 是 | `openssl rand -base64 48` | ≥32 字符；Production 禁止包含 `dev-only`，否则启动失败 |
| `Jwt__Issuer` / `Jwt__Audience` | 否 | `DeviceVision` / `DeviceVisionClients` | 与令牌校验一致 |
| `Jwt__ExpiresMinutes` | 否 | `480` | 登录有效期（分钟） |
| `Collector__ApiKey` | 是 | 随机 32+ 字符 | 采集端 `X-Api-Key`，≥16 字符，否则启动失败 |
| `Seed__AdminPassword` | 建议 | 强密码（≥8 位含字母数字） | 仅首次建库创建 admin 时使用；为空则随机生成并打印一次警告日志 |
| `Seed__DemoData` | 否 | `false` | 生产必须为 `false`（不创建 operator/viewer 与演示数据） |
| `Monitoring__OfflineAfterSeconds` | 否 | `120` | 设备离线判定秒数 |
| `RateLimit__LoginPermitPerMinute` | 否 | `10` | 每 IP 每分钟登录次数 |
| `Cors__AllowedOrigins__0`... | 否 | `https://your-domain` | 前后端同源时留空 |
| `Serilog__MinimumLevel__Default` | 否 | `Information` | 日志级别 |

采集端（`DeviceVision.Collector`）配置：

| 环境变量 | 示例 | 说明 |
|---|---|---|
| `Collector__ApiBaseUrl` | `http://api:8080`（compose）/ `https://your-domain` | API 地址 |
| `Collector__ApiKey` | 与 API 的 `Collector__ApiKey` 一致 | 认证密钥 |
| `Collector__TickSeconds` | `5` | 采集循环周期 |
| `Collector__DefaultIntervalSeconds` | `5` | 每台设备默认采样间隔（可被 `set_interval` 指令修改） |
| `Collector__BatchSize` | `100` | 单次上报最大条数（API 上限 500） |
| `Collector__QueueFilePath` | `/app/data/offline-queue.json` | 离线队列文件 |
| `Collector__MaxQueueSize` | `5000` | 离线队列上限，超出丢弃最旧样本 |
| `Collector__RequestTimeoutSeconds` | `10` | HTTP 超时 |

## 4. Docker Compose 部署（推荐）

```bash
cd DeviceVisionPlatform

# 1. 准备环境变量
cp deploy/.env.example deploy/.env
# 编辑 deploy/.env，替换所有 change-this 值
# 生成强密钥示例：openssl rand -base64 48

# 2. 构建并启动（MySQL + API + Collector）
docker compose -f deploy/docker-compose.yml --env-file deploy/.env up -d --build

# 3. 查看状态与日志
docker compose -f deploy/docker-compose.yml --env-file deploy/.env ps
docker compose -f deploy/docker-compose.yml --env-file deploy/.env logs -f api
```

预期行为：

1. `mysql` 健康检查通过后 `api` 启动；API 在 Production 下自动执行 MySQL 迁移（`Database.MigrateAsync`），首次建表。
2. `api` 首次启动创建 `admin` 账号：密码取 `SEED_ADMIN_PASSWORD`；若为空，在 `docker compose logs api` 中查找一次性的 `Generated a temporary admin password` 日志。
3. `api` 健康检查通过后 `collector` 启动，约 5–10 秒后设备变为在线、开始产生遥测。
4. API 仅发布到宿主机 `127.0.0.1:8080`，不对公网直接暴露；MySQL 未映射端口。

验证：

```bash
curl -fsS http://127.0.0.1:8080/health          # 应输出 Healthy
curl -fsS http://127.0.0.1:8080/api/meta
```

重置全部数据（危险，仅测试环境）：`docker compose ... down -v` 会删除 `mysql-data`、`api-logs`、`collector-data` 卷。

## 5. 手工部署（无 Docker）

```bash
# 1) MySQL 初始化（在 MySQL 服务器执行）
CREATE DATABASE IF NOT EXISTS devicevision CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
CREATE USER IF NOT EXISTS 'devicevision'@'%' IDENTIFIED BY 'change-this-db-password';
GRANT ALL PRIVILEGES ON devicevision.* TO 'devicevision'@'%';
FLUSH PRIVILEGES;
```

```bash
# 2) 发布
dotnet publish src/DeviceVision.Api/DeviceVision.Api.csproj -c Release -o /opt/devicevision/api
dotnet publish src/DeviceVision.Collector/DeviceVision.Collector.csproj -c Release -o /opt/devicevision/collector

# 3) 环境变量文件（权限 600）
cat > /etc/devicevision/api.env <<'EOF'
ASPNETCORE_ENVIRONMENT=Production
ASPNETCORE_URLS=http://127.0.0.1:8080
Database__Provider=MySql
ConnectionStrings__Default=Server=127.0.0.1;Port=3306;Database=devicevision;User=devicevision;Password=change-this-db-password
Jwt__Key=replace-with-openssl-rand-base64-48
Collector__ApiKey=replace-with-random-collector-key
Seed__AdminPassword=replace-with-strong-admin-password
Seed__DemoData=false
EOF
chmod 600 /etc/devicevision/api.env
```

systemd 单元示例（`/etc/systemd/system/devicevision-api.service`）：

```ini
[Unit]
Description=DeviceVision API
After=network.target mysql.service

[Service]
WorkingDirectory=/opt/devicevision/api
ExecStart=/usr/bin/dotnet /opt/devicevision/api/DeviceVision.Api.dll
Restart=always
RestartSec=5
EnvironmentFile=/etc/devicevision/api.env
User=devicevision

[Install]
WantedBy=multi-user.target
```

采集端单元（`/etc/systemd/system/devicevision-collector.service`）类似，`WorkingDirectory=/opt/devicevision/collector`，`ExecStart=/usr/bin/dotnet /opt/devicevision/collector/DeviceVision.Collector.dll`，环境变量文件包含 `Collector__ApiBaseUrl=http://127.0.0.1:8080` 与 `Collector__ApiKey`。

```bash
systemctl daemon-reload
systemctl enable --now devicevision-api devicevision-collector
journalctl -u devicevision-api -f
```

数据库脚本备选：DBA 可手工执行 `deploy/mysql/schema.sql`（幂等脚本，包含迁移历史记录），API 启动时检测到已应用迁移后不会重复执行。

## 6. 首次登录与账号安全

1. 浏览器访问管理后台，使用 `admin` + `SEED_ADMIN_PASSWORD` 登录。
2. 立即修改管理员密码（使用 admin 令牌调用）：

```bash
TOKEN=$(curl -s -X POST https://your-domain/api/auth/login -H "Content-Type: application/json" \
  -d '{"userName":"admin","password":"<初始密码>"}' | jq -r .token)

# 查看用户列表，找到 admin 的 id（通常为 1）
curl -s https://your-domain/api/users -H "Authorization: Bearer $TOKEN" | jq

# 修改密码（同时保留 Admin 角色）
curl -s -X PUT https://your-domain/api/users/1 -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -d '{"displayName":"系统管理员","role":"Admin","isActive":true,"newPassword":"<新强密码>"}'
```

3. 为视觉工位创建专用 Operator 账号（不要共用管理员）：

```bash
curl -s -X POST https://your-domain/api/users -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -d '{"userName":"vision-a","displayName":"视觉工位A","password":"<强密码>","role":"Operator"}'
```

4. 将视觉上位机 `appsettings.json` 的 `Api.UserName / Password` 改为该账号，`Api.BaseUrl` 改为 `https://your-domain`。
5. 生产环境默认不会创建 `operator / viewer` 演示账号，也不会灌入演示数据（`Seed:DemoData=false`）。

## 7. Nginx 与 HTTPS

```bash
sudo cp deploy/nginx/device-platform.conf /etc/nginx/conf.d/device-platform.conf
# 修改 server_name 与证书路径
sudo nginx -t && sudo systemctl reload nginx
```

使用 Let's Encrypt 示例（certbot 已安装）：

```bash
sudo certbot certonly --webroot -w /var/www/certbot -d your-domain \
  --email ops@example.com --agree-tos --non-interactive
sudo certbot renew --dry-run
```

安全组/防火墙仅放行 22、80、443；不要放行 3306、8080 到公网。Nginx 已配置 `X-Forwarded-For/Proto` 与 HSTS；API 启用了 `UseForwardedHeaders`，限流与审计日志可获取真实客户端 IP。

## 8. 视觉上位机部署

1. 在 Windows 工作站发布：`dotnet publish src/DeviceVision.Vision.App/DeviceVision.Vision.App.csproj -c Release -o D:\DeviceVision\Vision`（或复制 `bin\Release\net10.0-windows\publish`）。
2. 编辑发布目录下的 `appsettings.json`：
   - `Api.BaseUrl`：`https://your-domain`；`Api.UserName/Password`：上一步创建的 Operator 账号。
   - `Plc.Mode`：`Simulated`（默认）或 `ModbusTcp`；`Host/Port/UnitId/ResultRegister/ValueRegister/ValueScale` 按实际 PLC 配置。
   - `Onnx.ModelPath`：模型文件路径（相对于程序目录或绝对路径）；`Labels` 按模型输出顺序配置；无模型时留空/不存在即可。
3. 启动 `DeviceVision.Vision.App.exe`；首次启动会在程序目录的 `samples/` 生成三张样例图并加载 `sample-ok.png`。
4. 上传失败时结果保存在 `data/pending-inspections.json`，下次上传自动补传。

## 9. 备份、恢复、升级与回滚

**备份（逻辑备份，推荐每日定时）**：

```bash
cd DeviceVisionPlatform
docker compose -f deploy/docker-compose.yml --env-file deploy/.env exec -T mysql \
  sh -c 'exec mysqldump -uroot -p"$MYSQL_ROOT_PASSWORD" --single-transaction --routines --triggers "$MYSQL_DATABASE"' \
  > backup-$(date +%F).sql
```

**恢复**：

```bash
cat backup-2026-12-21.sql | docker compose -f deploy/docker-compose.yml --env-file deploy/.env exec -T mysql \
  sh -c 'exec mysql -uroot -p"$MYSQL_ROOT_PASSWORD" "$MYSQL_DATABASE"'
```

**卷备份**（整库冷备，需短暂停写）：备份 `devicevision_mysql-data` 卷；`collector-data` 仅含离线队列，一般无需备份。

**升级**：

1. 完成数据库备份。
2. 更新代码（`git pull` 或覆盖发布包）→ `docker compose -f deploy/docker-compose.yml --env-file deploy/.env up -d --build`。
3. API 启动时自动执行新增迁移；观察 `logs -f api` 与 `/health`；冒烟验证：`scripts/smoke-test.ps1`（或 curl 登录/看板）。

**回滚**：

1. `docker compose ... down`（保留卷）。
2. 恢复上一版本代码并重新构建，或恢复旧镜像；若新版本已执行不兼容迁移，用第 9 节备份恢复数据库后再启动旧版本。
3. 升级前务必在预发环境验证迁移与核心流程。

## 10. 监控与日志

- 健康检查：`GET /health`（含数据库连通性）；Docker 镜像自带 `HEALTHCHECK`，compose 中 `collector` 依赖 `api` 健康。
- 日志：`docker compose logs -f api` / `collector`；API 同时写入卷 `api-logs` 下的 `api-YYYYMMDD.log`（保留 14 天）。
- 审计：Admin 登录后台「审计日志」查看关键操作。
- 建议接入：云监控进程/磁盘告警、`/health` 拨测、MySQL 备份任务失败告警。

## 11. 上线检查清单

- [ ] `deploy/.env` 中所有密码、`JWT_KEY`、`COLLECTOR_API_KEY` 已替换为强随机值，文件权限 600。
- [ ] `SEED_ADMIN_PASSWORD` 已设置，首次登录后已修改 admin 密码。
- [ ] `Seed__DemoData=false`，未创建演示账号与演示数据。
- [ ] `curl http://127.0.0.1:8080/health` 返回 Healthy；`/swagger` 在生产不可访问。
- [ ] 安全组仅放行 22/80/443；8080 仅监听 127.0.0.1；MySQL 未暴露公网。
- [ ] HTTPS 证书有效，HTTP 已 301 跳转 HTTPS。
- [ ] 已创建视觉工位专用 Operator 账号并配置到上位机。
- [ ] 已配置 MySQL 每日备份并演练一次恢复。
- [ ] 已确认日志目录磁盘空间与滚动策略。
- [ ] 已在预发环境跑通：登录 → 设备在线 → 遥测/告警 → 指令闭环 → 视觉上传 → 看板统计。

## 12. 故障排查

| 现象 | 可能原因 | 处理 |
|---|---|---|
| API 启动即退出 | 缺少 `Jwt__Key`（<32 字符）/ `Collector__ApiKey` / 连接字符串；生产用了 dev 密钥 | 查看容器日志中的 `InvalidOperationException` 提示，补齐环境变量 |
| API 启动报数据库连接失败 | MySQL 未就绪、密码含特殊字符未转义、数据库未创建 | 等待 MySQL 健康；使用字母数字 `-_` 密码；compose 已自动建库 |
| 登录返回 401 | 密码错误、账号被停用、生产未创建演示账号 | 用 `SEED_ADMIN_PASSWORD` 登录 admin；生产账号需通过 `/api/users` 创建 |
| 登录返回 429 | 触发登录限流 | 等待 1 分钟；必要时调整 `RateLimit__LoginPermitPerMinute` |
| 采集端 401 | `Collector__ApiKey` 与 API 不一致 | 统一 compose/.env 中 `COLLECTOR_API_KEY` 后重启 collector |
| 设备一直离线 | collector 未启动或 API 地址不可达；设备被停用 | `docker compose logs collector`；检查 `Collector__ApiBaseUrl` 与 `IsEnabled` |
| 管理后台空白或 404 | 静态文件未发布或被反代拦截 | 确认 `wwwroot` 已包含在发布输出；Nginx `proxy_pass` 指向 8080 |
| 视觉上传失败 | 账号密码错误、API 地址不是 HTTPS、证书问题 | 查看上位机底部状态与 `UploadStatus`；先用 curl 验证 `/api/auth/login` |
| Modbus 写入失败 | PLC 未监听、端口/单元号/寄存器地址错误、超时 | 先用 Modbus Slave/调试工具确认；检查 `Plc` 配置；默认 1500 ms 超时 |
| 迁移未执行 | `Database__Provider` 不是 `MySql` | 生产环境必须为 `MySql`；查看启动日志 `Applying migration ...` |

## 13. 本次交付的验证边界

- 已在 Windows + .NET 10 SDK 环境完成：完整解决方案构建（0 警告 0 错误）、40 个自动化测试全部通过、SQLite 开发模式下 API + 采集端 + 冒烟脚本实测通过、管理后台与 Swagger 返回 200、MySQL 迁移与幂等脚本生成并检查。
- **未在本机实测**：Docker Compose 全栈启动与 MySQL 实连（构建环境无 Docker/MySQL 服务）、WPF 界面人工操作、真实 PLC/相机/ONNX 模型。请在预发环境按第 11 节清单完成一次完整验证后再上线。
