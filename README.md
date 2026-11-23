# AdvGen NoSQL Server — Agent-Native NoSQL Database for .NET

[![.NET CI](https://github.com/michaelleungadvgen/AdvGenNoSQLServer/actions/workflows/dotnet.yml/badge.svg)](https://github.com/michaelleungadvgen/AdvGenNoSQLServer/actions/workflows/dotnet.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE.md)
[![.NET 9](https://img.shields.io/badge/.NET-9.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/9.0)

**AdvGen NoSQL Server is an agent-native, MIT-licensed NoSQL document database for .NET 9.**
AI agents connect out of the box through a built-in **MCP (Model Context Protocol) server** and a
**secured OpenAPI REST contract** — no custom integration code. .NET applications use the TCP
client library, a REST API, or a single-file embedded engine (LiteDB-style, no server needed).

> **Prototype security warning:** this project contains "app created vibe" prototype code. It was built as part of a supermarket price-comparing app and is intended for development, experimentation, and demonstration only. Security was NOT a focus for this codebase — do NOT store any sensitive information (passwords, API keys, personal data, payment details, etc.) anywhere in this repository or in runtime configuration.
>
> If you intend to use or adapt this project, review and harden authentication, authorization, input validation, storage encryption, and secrets handling before any production use. See [ProductionReadiness.md](Documentation/ProductionReadiness.md) for the hardening record.

## What is AdvGen NoSQL Server?

AdvGen NoSQL Server is a prototype NoSQL document database written in C# / .NET 9, with server,
client, storage, network, and query-engine components. It was built for experimenting and building
a supermarket price comparison app. It is **agent-native**: a built-in MCP server and a secured
OpenAPI contract let AI agents discover and operate the database by default, while JWT
authentication, role-based access control (RBAC), and audit logging apply to every agent call.

## Why agent-native?

Most databases need glue code before an AI agent can use them. AdvGen NoSQL Server ships the
agent interfaces in the box:

- **Built-in MCP server** — 21 Model Context Protocol tools (collections, documents, users,
  attachments) over stdio or streamable HTTP. Works with Qoder, Claude Desktop, Cursor, and any
  MCP SDK client (Python, C#, TypeScript).
- **Secured OpenAPI contract** — machine-readable REST API description at `/openapi/v1.json`
  with JWT bearer security, operation IDs, and summaries, so agents can discover endpoints safely.
- **Same security path for agents and apps** — every MCP tool call goes through the authenticated,
  RBAC-enforced TCP protocol (`admin` / `readwrite` / `readonly`), with audit logging and metrics.
- **Runnable examples and E2E tests** — agent-facing surfaces are covered by self-hosting
  end-to-end suites, not just unit tests.

## Features

- **Agent-native by default**: built-in MCP server (`AdvGenNoSqlServer.Mcp`, 21 tools over stdio/HTTP) and a secured OpenAPI contract (`/openapi/v1.json`) so agents can discover and use the database out of the box
- **TCP Protocol**: Binary protocol for client-server communication
- **HTTP API**: REST API for web-based administration
- **Database Management**: Multiple database support with selectable databases
- **JWT Authentication**: Secure API access with JWT tokens
- **HTTPS/SSL**: Optional TLS encryption for HTTP API
- **Web Admin Dashboard**: Blazor WebAssembly-based management UI
- **Full-Text Search**: Built-in text indexing and search capabilities
- **User Management + RBAC**: Persistent user accounts (PBKDF2-hashed in `users.json`) with three built-in roles — `admin`, `readwrite`, `readonly` — enforced per TCP command when `RequireAuthentication` is enabled. Managed from the Admin UI Users page or the `createuser`/`setrole`/`setpassword`/`deleteuser`/`listusers`/`changepassword` commands.
- **Document Attachments**: attach binary files to documents over TCP (`uploadattachment`/`downloadattachment`/`listattachments`/`attachmentinfo`/`deleteattachment`/`totalstorage`, bytes base64-encoded, SHA-256 verified, size-capped by `MaxAttachmentSizeMB`). RBAC-gated (view/download = Read, upload/delete = Write). Managed from the Admin UI via a paperclip on each Documents row, with total storage on the Dashboard.

## Embedded mode (no server)

For local/desktop apps that don't need a server, **`AdvGenNoSqlServer.Embedded`** is a single-file, in-process, LiteDB-style document database built on the same Core/Storage/Query components — one `.agdb` file, WAL durability, secondary indexes, and a LINQ-style typed API:

```csharp
using var db = new AdvGenDatabase("prices.agdb");   // or ":memory:"
var items = db.GetCollection<Item>("items");
items.EnsureIndex(x => x.Barcode);
items.Insert(new Item { Name = "Milk 2L", Barcode = "93052001" });
var cheap = items.Find(x => x.Price < 3.0m && x.IsActive);
```

See [AdvGenNoSqlServer.Embedded/README.md](AdvGenNoSqlServer.Embedded/README.md) for the full quick start, query subset, and LiteDB migration guide.

## AI agent support (built-in)

AdvGenNoSQL Server supports AI agents by default — no extra services to install:

1. **MCP server** — `AdvGenNoSqlServer.Mcp` exposes the database as 21 Model Context Protocol
   tools (collections, documents, users, attachments) over stdio or streamable HTTP, using the
   same authenticated/RBAC-enforced TCP path as the .NET client. Setup and agent connection
   configs (Qoder, Claude, Cursor, Python/C# SDK clients):
   [AdvGenNoSqlServer.Mcp/README.md](AdvGenNoSqlServer.Mcp/README.md) and
   [Documentation/McpServer.md](Documentation/McpServer.md). E2E tests:
   `dotnet test AdvGenNoSqlServer.Mcp.E2ETests -c Release`.

2. **Secured OpenAPI** — the Host serves a machine-readable REST contract at
   `https://localhost:9192/openapi/v1.json` with a JWT bearer security scheme, per-operation
   security requirements, operation IDs, and summaries. Anonymous endpoints (health, login)
   are marked as such. In Development an interactive Swagger UI is available at `/swagger`;
   in Production the OpenAPI document itself requires a JWT and the Swagger UI is disabled.
   Agents authenticate with `POST /api/auth/login` and call the API with the returned token.

## Installation

Install the client library via NuGet:

```bash
dotnet add package AdvGenNoSqlServer.Client
```

Or via the Package Manager Console:

```powershell
Install-Package AdvGenNoSqlServer.Client
```

This will automatically install the required dependencies (`AdvGenNoSqlServer.Core` and `AdvGenNoSqlServer.Network`).

## Quick Start

See [Documentation/QuickStart.md](Documentation/QuickStart.md) for the full guide (server, client, REST, embedded mode, admin UIs, and all example apps). The basics:

- Build the solution (Windows / PowerShell):

```powershell
cd "E:\Projects\AdvGenNoSQLServer"
dotnet build AdvGenNoSqlServer.sln -c Release
```

- Run tests:

```powershell
cd "E:\Projects\AdvGenNoSQLServer"
dotnet test AdvGenNoSqlServer.Tests/AdvGenNoSqlServer.Tests.csproj -c Release
```

- Run the server:

```powershell
cd "E:\Projects\AdvGenNoSQLServer"
dotnet run --project AdvGenNoSqlServer.Host/AdvGenNoSqlServer.Host.csproj -c Release
```

- Run the Admin web UI (separate terminal):

```powershell
cd "E:\Projects\AdvGenNoSQLServer"
dotnet run --project AdvGenNoSqlServer.Admin/AdvGenNoSqlServer.Admin.csproj
```

The Admin app will print its local URL (e.g. `https://localhost:62959`). Open that in a browser and log in with `admin` and the `MasterPassword` from `appsettings.json`.

## Launcher scripts (Windows)

One-click batch scripts in the repo root build and launch the server plus a UI, each in its own console window. They trust the ASP.NET Core dev certificate automatically, wait for the app to be ready, then open the browser. All use Development settings with `admin` / `admin123` (demo only).

| Script | Launches | UI URL |
|--------|----------|--------|
| `run-server.bat` | Host only (TCP 9191, SSL off) | — |
| `run-admin-web.bat` | Host + WASM Admin (REST) | http://localhost:62960 |
| `run-admin-client.bat` | Host + AdminClient (TCP + SSL) | https://localhost:7210 |
| `run-server-and-admin.bat` | Host + AdminClient (older equivalent of `run-admin-client.bat`) | https://localhost:7210 |
| `run-todo-demo.bat` | Host + Blazor TodoApp demo (auto-login) | http://localhost:5090 |

Close the spawned console windows to stop the processes. If a port is already in use, close the previous run's window and run the script again.

## Configuration

### Server Configuration (`AdvGenNoSqlServer.Host/appsettings.json`)

All keys are flat (no nested sections):

```json
{
  "Host": "0.0.0.0",
  "Port": 9191,
  "MaxConcurrentConnections": 1000,
  "StoragePath": "./storage",
  "StorageMode": "Persistent",
  "MasterPassword": "admin123",
  "RequireAuthentication": true,
  "JwtSecretKey": "your-secret-key-change-in-production",
  "JwtIssuer": "AdvGenNoSqlServer",
  "JwtAudience": "AdvGenNoSqlClient",
  "TokenExpirationHours": 24,
  "EnableSsl": false
}
```

`JwtSecretKey` must be set to the same value on every restart. If omitted, a random key is generated at startup and all existing tokens are invalidated.

`StorageMode` selects how data is stored:
- `Persistent` (default) — in-memory + disk (the `HybridDocumentStore`), survives restarts.
- `Cache` — **memory-only, no persistence** (Redis-style). Documents, user accounts, attachments and audit events live only in RAM and are lost on restart; no storage directories or files are created. Set via `StorageMode` in config or the `NOSQL_STORAGE_MODE` environment variable.

### Port Mapping

| Service | Default Port | Protocol | Notes |
|---------|-------------|----------|-------|
| TCP Server | 9191 | Binary TCP | Client library connections |
| HTTPS API | 9192 | HTTPS REST | `AdminApiPort` / `NOSQL_ADMIN_HTTP_PORT` (independent of TCP port) |

The HTTPS API defaults to port 9192 and is configured separately from the TCP port. There is no plain-HTTP API endpoint by default.

### HTTPS / Dev Certificate

The Host uses the ASP.NET Core developer certificate for HTTPS. Trust it once per machine:

```bash
dotnet dev-certs https --trust
```

For production, set `CertificatePath` and `CertificatePassword` in `appsettings.json` to point at a PFX file.

## Admin Web Dashboard

`AdvGenNoSqlServer.Admin` is a Blazor WebAssembly application served by its own dev server. It connects to the Host's HTTPS API over `https://localhost:9192`.

### Running

Start the Host first, then the Admin in a separate terminal:

```powershell
# Terminal 1 — server
dotnet run --project AdvGenNoSqlServer.Host/AdvGenNoSqlServer.Host.csproj

# Terminal 2 — admin UI
dotnet run --project AdvGenNoSqlServer.Admin/AdvGenNoSqlServer.Admin.csproj
```

### Logging in

1. Open the Admin URL printed by `dotnet run` (e.g. `https://localhost:62959`)
2. Leave the Server URL field as `localhost:9191` (the TCP port — the app internally adds 1 for the HTTPS API)
3. Username: `admin`, Password: value of `MasterPassword` in `appsettings.json` (default `admin123`)

### Features

- **Database Management**: Create, delete, and switch between databases
- **Collection Management**: Create and delete collections
- **Document CRUD**: Browse, insert, edit, and delete documents
- **Query Executor**: Run queries with JSON results
- **Server Statistics**: View uptime, connection count, and memory usage

### Architecture note

Blazor WebAssembly runs in the browser and cannot open TCP sockets, so the Admin communicates exclusively via the HTTPS REST API (port 9192). The TCP binary protocol is for the `AdvGenNoSqlServer.Client` .NET library only.

### Blazor Server alternative (AdminClient)

`AdvGenNoSqlServer.AdminClient` is a second admin UI that runs as a Blazor Server app and talks to the Host over the binary TCP protocol directly (no REST/JWT layer). It adds document attachments and a raw command console. It coexists with the WASM Admin rather than replacing it. See [AdvGenNoSqlServer.AdminClient/README.md](AdvGenNoSqlServer.AdminClient/README.md), or launch it with `run-admin-client.bat`.

## HTTP API

All endpoints are on `https://localhost:9192`. Every endpoint except `/api/health` and `/api/auth/login` requires a `Bearer` token. The full machine-readable contract (JWT security scheme, operation IDs, summaries) is served at `/openapi/v1.json` — see [AI agent support](#ai-agent-support-built-in).

### Authentication

```bash
# Login (returns JWT token)
POST https://localhost:9192/api/auth/login
Content-Type: application/json

{
  "username": "admin",
  "password": "admin123"
}
```

### Database Management

```bash
GET    https://localhost:9192/api/databases
POST   https://localhost:9192/api/databases/{name}
POST   https://localhost:9192/api/databases/{name}/select
DELETE https://localhost:9192/api/databases/{name}
```

### Collection Operations

```bash
GET    https://localhost:9192/api/collections
POST   https://localhost:9192/api/collections/{name}
DELETE https://localhost:9192/api/collections/{name}
GET    https://localhost:9192/api/collections/{name}/documents?skip=0&take=50
POST   https://localhost:9192/api/collections/{name}/documents
PUT    https://localhost:9192/api/collections/{name}/documents/{id}
DELETE https://localhost:9192/api/collections/{name}/documents/{id}
```

## End-to-end (E2E) tests

Self-hosting E2E suites (xUnit) build and launch the real Host plus the app under test on
isolated ports with a fresh temp data directory, so no manual setup is needed. Browser UIs
are driven with Microsoft.Playwright (headless Chromium); the WPF client is driven with
Windows UI Automation. Together they cover the whole system end to end.

| Project | Target | Covers |
|---------|--------|--------|
| `AdvGenNoSqlServer.Host.E2ETests` | **Host server (TCP + REST)** | TCP auth/CRUD/collections/users/attachments/stats, REST health/login/stats/CRUD/users/metrics, cache mode no-disk |
| `AdvGenNoSqlServer.AdminClient.PlaywrightTests` | AdminClient (Blazor Server / TCP + SSL) | login/logout, dashboard, collections & documents CRUD, attachments, command console, users/RBAC, change password |
| `AdvGenNoSqlServer.Admin.PlaywrightTests` | WASM Admin (REST) | login/logout, dashboard, databases, collections & documents CRUD, query, users, settings |
| `AdvGenNoSqlServer.Examples.TodoApp.PlaywrightTests` | TodoApp demo | add/toggle/delete todos, persistence across reload |
| `AdvGenNoSqlServer.Examples.Messages.Wpf.E2ETests` | WPF messaging client (UI Automation) | connect, send, multiple messages, clear, cache no-disk, cross-client shared cache |
| `AdvGenNoSqlServer.Examples.Messages.Web.PlaywrightTests` | Blazor messaging web UI | connect, send, multiple messages, clear |

Run them (the WPF suite needs an interactive Windows desktop; the rest are headless):

```powershell
dotnet test AdvGenNoSqlServer.Host.E2ETests -c Release
dotnet test AdvGenNoSqlServer.AdminClient.PlaywrightTests -c Release
dotnet test AdvGenNoSqlServer.Admin.PlaywrightTests -c Release
dotnet test AdvGenNoSqlServer.Examples.TodoApp.PlaywrightTests -c Release
dotnet test AdvGenNoSqlServer.Examples.Messages.Wpf.E2ETests -c Release
dotnet test AdvGenNoSqlServer.Examples.Messages.Web.PlaywrightTests -c Release
```

The in-process `AdvGenNoSqlServer.Embedded` engine is covered by `AdvGenNoSqlServer.Embedded.Tests`
(full workflow, persistence, and crash-recovery tests); Core/Storage/Query/Network/Client are
covered by the unit/integration suite `AdvGenNoSqlServer.Tests`.

## Cache-mode performance

Measured against the real Host running in `StorageMode=Cache` over the TCP binary protocol
(`AdvGenNoSqlServer.Host.E2ETests` → `CacheModePerformanceTests`). Release build, localhost,
single machine — absolute numbers vary with hardware.

| Operation | ops/sec | avg (ms) | p50 (ms) | p95 (ms) | p99 (ms) |
|-----------|---------|----------|----------|----------|----------|
| SET (1000) | 4757.56 | 0.21 | 0.18 | 0.39 | 0.82 |
| GET (1000) | 5110.31 | 0.20 | 0.15 | 0.27 | 0.60 |
| DELETE (500) | 6215.19 | 0.16 | 0.13 | 0.22 | 0.49 |

Concurrent writes: **25,921 ops/sec** (4 clients × 500 sets).

Because cache mode keeps everything in memory with no disk writes, per-operation latency is
sub-millisecond and throughput scales with concurrent clients. Reproduce with:

```powershell
dotnet test AdvGenNoSqlServer.Host.E2ETests -c Release --filter "FullyQualifiedName~CacheMode_ThroughputAndLatency"
```

## Where to look

- Network layer: `AdvGenNoSqlServer.Network` — `MessageProtocol.cs`, `TcpServer.cs`, `ConnectionHandler.cs`
- Core models & interfaces: `AdvGenNoSqlServer.Core`
- Storage engine: `AdvGenNoSqlServer.Storage`
- Server host: `AdvGenNoSqlServer.Host`
- Web Admin (WASM): `AdvGenNoSqlServer.Admin`
- Admin Client (Blazor Server): `AdvGenNoSqlServer.AdminClient`
- MCP server (AI agents): `AdvGenNoSqlServer.Mcp`
- Unit tests: `AdvGenNoSqlServer.Tests`
- E2E tests: `AdvGenNoSqlServer.*.PlaywrightTests`

## Development notes & coding standards

This project uses .NET 9, xUnit for tests, and follows the repo's internal coding standards (async method names ending with `Async`, PascalCase for types, underscore-prefixed private fields, etc.). See AGENTS.md for more details on build/test conventions, protocol spec, and testing guidelines.

## FAQ

### What does "agent-native database" mean?

An agent-native database ships the interfaces AI agents need as built-in features rather than
add-ons. In AdvGen NoSQL Server that means a built-in MCP server, a secured OpenAPI contract,
and per-call RBAC + audit logging for agent traffic — an agent can discover, authenticate, and
operate the database without custom integration code.

### How do AI agents connect to AdvGen NoSQL Server?

Two ways: (1) run `AdvGenNoSqlServer.Mcp` and add it to the agent host's MCP config (Qoder,
Claude Desktop, Cursor, or any MCP SDK client) — see
[Documentation/McpServer.md](Documentation/McpServer.md); (2) call the REST API directly using
the OpenAPI contract at `/openapi/v1.json`, authenticating via `POST /api/auth/login` for a JWT.

### Can I use it without a server?

Yes. `AdvGenNoSqlServer.Embedded` is an in-process, single-file document database (`.agdb`,
WAL durability, secondary indexes, LINQ-style typed API) — a LiteDB-style option for desktop
and local apps.

### Is AdvGen NoSQL Server production-ready?

It is prototype code. A substantial hardening pass is recorded in
[Documentation/ProductionReadiness.md](Documentation/ProductionReadiness.md) (authentication,
RBAC, TLS, durability, health/metrics, Docker), but it is not security-audited. Do not store
sensitive data; run single-node (clustering is not production-validated).

### What license is it under?

MIT — see [LICENSE.md](LICENSE.md). Dependencies are MIT/Apache-2.0/BSD only
([DEPENDENCIES.md](DEPENDENCIES.md)).

## License

This project is MIT-licensed. See LICENSE.md for details.

## Important — Security Reminder

This repository was created quickly for an app prototype. Repeated for emphasis: do NOT store any sensitive information here. Treat this code as untrusted until a security review and remediation pass is completed.
