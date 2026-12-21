# API 参考

- **Base URL**：本地开发 `http://localhost:5080`；生产为 Nginx 暴露的 HTTPS 域名。
- **请求/响应**：JSON（UTF-8，camelCase）；枚举以字符串传输，不接受数字枚举值。
- **时间**：请求与响应中的时间均为 UTC ISO-8601（如 `2026-12-21T03:30:00Z`）。

## 1. 认证

| 方式 | 请求头 | 适用范围 |
|---|---|---|
| JWT | `Authorization: Bearer <token>` | 管理后台与运营接口 |
| API Key | `X-Api-Key: <Collector:ApiKey>` | `/api/telemetry/batch`、`/api/collector/*` |

获取令牌：

```bash
curl -s -X POST http://localhost:5080/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"userName":"admin","password":"Admin@12345"}'
```

```json
{
  "token": "eyJhbGciOiJIUzI1NiIs...",
  "expiresAtUtc": "2026-12-21T11:30:00Z",
  "user": { "id": 1, "userName": "admin", "displayName": "系统管理员", "role": "Admin", "isActive": true }
}
```

## 2. 错误格式

业务错误、校验错误、401/403/429 均返回 `application/problem+json`：

```json
{
  "type": "https://httpstatuses.io/409",
  "title": "资源冲突",
  "status": 409,
  "detail": "设备存在遥测、告警或指令历史，无法删除；请改为停用设备。",
  "instance": "/api/devices/3",
  "traceId": "0HNQ..."
}
```

模型校验失败示例：

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "errors": { "Station": ["工位不能为空"] },
  "traceId": "0HNQ..."
}
```

常见状态码：`200` 成功、`201` 已创建、`204` 无内容、`400` 参数/业务规则错误、`401` 未认证、`403` 无权限、`404` 不存在、`409` 冲突、`429` 登录限流、`500` 服务器错误。

## 3. 分页

列表接口统一返回：

```json
{ "items": [], "total": 0, "page": 1, "pageSize": 20, "totalPages": 0 }
```

`page` 从 1 开始；`pageSize` 超过上限时被截断（默认 20，最大 200；遥测默认 50）。

## 4. 枚举

| 枚举 | 取值 |
|---|---|
| UserRole | `Admin` / `Operator` / `Viewer` |
| AlarmSeverity | `Warning` / `Critical` |
| AlarmStatus | `Open` / `Acknowledged` / `Resolved` |
| CommandStatus | `Pending` / `Sent` / `Completed` / `Failed` |
| InspectionResult | `OK` / `NG` |

## 5. 接口清单

### 5.1 认证与用户

| 方法与路径 | 权限 | 说明 |
|---|---|---|
| `POST /api/auth/login` | 匿名（限流） | 登录，返回 JWT 与用户信息 |
| `GET /api/auth/me` | 已登录 | 当前用户信息 |
| `GET /api/users` | Admin | 用户列表 |
| `POST /api/users` | Admin | 创建用户：`userName`(3–64)、`displayName`、`password`(≥8 且含字母数字)、`role` |
| `PUT /api/users/{id}` | Admin | 修改 `displayName`、`role`、`isActive`、可选 `newPassword`；不能停用/降级最后一个启用管理员 |

### 5.2 设备分组与设备

| 方法与路径 | 权限 | 说明 |
|---|---|---|
| `GET /api/device-groups` | 已登录 | 分组列表（含设备数） |
| `POST /api/device-groups` | Admin/Operator | 创建分组：`name` 唯一、`description` 可选 |
| `PUT /api/device-groups/{id}` | Admin/Operator | 修改分组 |
| `DELETE /api/device-groups/{id}` | Admin/Operator | 分组下有设备时返回 409 |
| `GET /api/devices` | 已登录 | 查询参数：`groupId`、`status`(online/offline/disabled)、`keyword`、`page`、`pageSize` |
| `GET /api/devices/{id}` | 已登录 | 设备详情（含最新值、状态） |
| `POST /api/devices` | Admin/Operator | 创建设备：`code` 唯一（字母数字 `_.-`）、`name`、`groupId`、`unit`、`warningThreshold`、`criticalThreshold`（严重 ≥ 预警）、`isEnabled`、`model`、`location` |
| `PUT /api/devices/{id}` | Admin/Operator | 修改设备（同上字段） |
| `DELETE /api/devices/{id}` | Admin/Operator | 存在遥测/告警/指令历史时返回 409，否则 204 |
| `GET /api/devices/{id}/telemetry/latest?limit=50` | 已登录 | 最新 N 条遥测（1–200，倒序） |

设备对象示例：

```json
{
  "id": 1, "code": "IM-01-TEMP", "name": "注塑机 1# 温度", "groupId": 1, "groupName": "注塑车间",
  "model": "HT-160", "location": "A 区 1 线", "unit": "℃", "warningThreshold": 180, "criticalThreshold": 200,
  "isEnabled": true, "status": "Online", "lastSeenAtUtc": "2026-12-21T03:30:12Z",
  "latestValue": 172.551, "latestCollectedAtUtc": "2026-12-21T03:30:10Z",
  "createdAtUtc": "2026-12-21T03:20:00Z", "updatedAtUtc": "2026-12-21T03:20:00Z"
}
```

### 5.3 遥测

| 方法与路径 | 权限 | 说明 |
|---|---|---|
| `POST /api/telemetry/batch` | API Key | 批量上报，单次 1–500 条 |
| `GET /api/telemetry` | 已登录 | 查询参数：`deviceId`、`fromUtc`、`toUtc`、`page`、`pageSize`（默认 50） |

批量上报请求：

```json
{
  "samples": [
    { "deviceId": 1, "value": 190.5, "quality": "good", "collectedAtUtc": "2026-12-21T03:30:00Z", "sampleId": "IM-01-TEMP-0001" },
    { "deviceId": 1, "value": 191.2, "sampleId": "IM-01-TEMP-0002" }
  ]
}
```

响应：

```json
{ "accepted": 2, "duplicates": 0, "rejected": 0, "alarmsCreated": 1, "errors": [] }
```

规则：设备不存在/停用、数值非有限、采集时间晚于当前 5 分钟或早于 30 天 → 计入 `rejected` 并在 `errors` 说明；相同 `(deviceId, sampleId)` 重复 → 计入 `duplicates`；`collectedAtUtc` 省略时取服务端当前时间。

### 5.4 采集端专用（API Key）

| 方法与路径 | 说明 |
|---|---|
| `GET /api/collector/devices` | 启用设备列表（id/code/name/groupId/unit/阈值） |
| `GET /api/collector/devices/{deviceId}/commands/next` | 取最早 `Pending` 指令并置为 `Sent`；无指令返回 204 |
| `POST /api/collector/commands/{id}/result` | 回报执行结果：`{ "success": true, "message": "..." }`；已完成/失败时幂等返回；`Pending` 状态回报返回 409 |

### 5.5 指令（管理端）

| 方法与路径 | 权限 | 说明 |
|---|---|---|
| `GET /api/commands` | 已登录 | 查询参数：`deviceId`、`status`、`page`、`pageSize` |
| `GET /api/commands/{id}` | 已登录 | 指令详情 |
| `POST /api/devices/{deviceId}/commands` | Admin/Operator | 下发指令：`type` ∈ `set_interval`/`calibrate`/`reboot`；`set_interval` 必须带 `payload.intervalSeconds`（1–3600 整数）；其它类型 `payload` 为可选 JSON 对象（≤2000 字符） |

```json
{ "type": "set_interval", "payload": { "intervalSeconds": 9 } }
```

### 5.6 告警

| 方法与路径 | 权限 | 说明 |
|---|---|---|
| `GET /api/alarms` | 已登录 | 查询参数：`status`、`severity`、`deviceId`、`page`、`pageSize` |
| `POST /api/alarms/{id}/ack` | Admin/Operator | 确认（Open → Acknowledged）；已解决返回 409 |
| `POST /api/alarms/{id}/resolve` | Admin/Operator | 解决（→ Resolved，同时补齐确认信息）；重复解决幂等 |

### 5.7 检测记录

| 方法与路径 | 权限 | 说明 |
|---|---|---|
| `POST /api/inspections` | Admin/Operator | 上传检测记录 |
| `GET /api/inspections` | 已登录 | 查询参数：`result`(OK/NG)、`station`（模糊）、`fromUtc`、`toUtc`、`page`、`pageSize` |
| `GET /api/inspections/{id}` | 已登录 | 单条记录 |
| `GET /api/inspections/stats?days=7` | 已登录 | 统计（1–90 天）：总数、OK/NG、良率、平均耗时、每日趋势、Top 10 缺陷 |

上传请求示例：

```json
{
  "station": "视觉工位-A",
  "productCode": "PRD-1001",
  "batchNo": "B20261221",
  "result": "OK",
  "defectType": null,
  "confidence": 0.98,
  "measuredWidthMm": 30.01,
  "measuredHeightMm": 18.0,
  "standardWidthMm": 30.0,
  "toleranceMm": 0.1,
  "durationMs": 25,
  "imagePath": "C:\\samples\\sample-ok.png",
  "source": "Vision",
  "notes": "尺寸合格",
  "inspectedAtUtc": "2026-12-21T03:30:00Z"
}
```

规则：`station` 必填；`NG` 且未填 `defectType` 时归一为 `未分类`；`confidence` ∈ [0,1]；`inspectedAtUtc` 不能晚于当前 5 分钟或早于 365 天。

统计响应示例（节选）：

```json
{
  "days": 7, "total": 85, "ok": 78, "ng": 7, "yieldRate": 91.76, "averageDurationMs": 34.5,
  "daily": [ { "date": "2026-12-15", "total": 12, "ok": 11, "ng": 1, "yieldRate": 91.67 } ],
  "defects": [ { "defectType": "表面划痕", "count": 3 } ]
}
```

### 5.8 看板、审计与运维

| 方法与路径 | 权限 | 说明 |
|---|---|---|
| `GET /api/dashboard/summary` | 已登录 | 设备在线统计、24h 遥测数、告警统计、今日检测/良率、近 7 天趋势、最新告警/检测 |
| `GET /api/audit-logs` | Admin | 查询参数：`action`（模糊）、`fromUtc`、`toUtc`、`page`、`pageSize` |
| `GET /health` | 匿名 | 数据库健康检查（200 Healthy / 503） |
| `GET /api/meta` | 匿名 | 服务名、版本、环境 |
| `GET /swagger` | Development | Swagger UI（Production 不注册） |

看板响应字段：`deviceTotal/deviceOnline/deviceOffline/deviceDisabled/groupCount/telemetryLast24h/alarmsOpen/alarmsAcknowledged/alarmsCriticalOpen/alarmsLast24h/inspectionsTodayTotal/inspectionsTodayOk/inspectionsTodayNg/inspectionsTodayYieldRate/dailyTrend/recentAlarms/recentInspections`。

## 6. 调用示例

```bash
TOKEN=$(curl -s -X POST http://localhost:5080/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"userName":"operator","password":"Operator@12345"}' | jq -r .token)

# 查询设备
curl -s "http://localhost:5080/api/devices?status=online&pageSize=5" -H "Authorization: Bearer $TOKEN"

# 创建指令
curl -s -X POST http://localhost:5080/api/devices/3/commands \
  -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -d '{"type":"set_interval","payload":{"intervalSeconds":9}}'

# 采集端上报（API Key）
curl -s -X POST http://localhost:5080/api/telemetry/batch \
  -H "X-Api-Key: dev-collector-api-key-change-me" -H "Content-Type: application/json" \
  -d '{"samples":[{"deviceId":1,"value":190.5,"sampleId":"demo-001"}]}'

# 视觉检测上传（operator JWT）
curl -s -X POST http://localhost:5080/api/inspections \
  -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -d '{"station":"视觉工位-A","result":"OK","measuredWidthMm":30.01,"durationMs":25}'
```
