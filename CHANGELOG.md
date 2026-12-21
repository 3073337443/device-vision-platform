# Changelog

All notable changes to DeviceVision are documented in this file.

## [1.0.0] - 2026-12-21

### Added

- **Web API (`DeviceVision.Api`)**
  - JWT authentication (HS256, PBKDF2 password hashing) with role-based authorization (`Admin`, `Operator`, `Viewer`).
  - `X-Api-Key` authentication scheme for collector / machine clients.
  - Device groups, devices, thresholds, online/offline/disabled status, latest telemetry.
  - Telemetry batch ingestion with per-device `sampleId` idempotency, alarm generation with duplicate suppression, alarm acknowledgement and resolution.
  - Device command workflow: create (`set_interval`, `calibrate`, `reboot`), collector poll/execute/report, status tracking.
  - Inspection records, 7-day yield statistics, defect distribution.
  - Dashboard summary, admin-only audit logs, admin-only user management with last-admin protection.
  - RFC 7807 ProblemDetails error handling, request logging (Serilog), rolling file logs, login rate limiting, health checks, CORS allow-list, security headers.
  - Static single-page admin console served from `wwwroot` (login, overview, devices, telemetry, alarms, commands, inspections, audit).
  - EF Core model, MySQL migrations (`Data/Migrations`), development SQLite database, deterministic demo seeding.
- **Collector (`DeviceVision.Collector`)**
  - Worker Service with simulated multi-device signal generation, batching, durable JSON offline queue, command polling/execution and result reporting.
- **Vision (`DeviceVision.Vision.Core` / `DeviceVision.Vision.App`)**
  - OpenCvSharp traditional vision inspector (threshold, contour, minimum-area rectangle, mm conversion, OK/NG judgement, annotated image).
  - Deterministic sample image generator (OK / NG / empty).
  - WPF workstation with image viewer, result panel, local history, platform upload, pending upload queue, simulated PLC and Modbus TCP client (FC06, two holding registers).
  - Optional ONNX Runtime adapter for classification-style models (skipped gracefully when no model is present).
- **Quality & delivery**
  - 40 xUnit tests (API integration, collector, vision, Modbus, API client).
  - Dockerfiles, docker-compose (MySQL 8 + API + Collector), Nginx reverse-proxy example, `.env.example`, idempotent MySQL schema script.
  - README, architecture, API, deployment, user guide and acceptance checklist.
