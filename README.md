# Task Management API

> ASP.NET Core REST API with JWT Authentication & Role-Based Authorization

## Overview

Task Management API is a portfolio REST API for account authentication and personal task management. Authenticated users can create, query, update, and delete only their own tasks; users in the `Admin` role can also access a paginated user list. The project demonstrates production-oriented backend practices without adding infrastructure or architectural complexity beyond the application's needs.

## Features

- ASP.NET Core REST API on .NET 10
- JWT Bearer authentication with issuer, audience, signature, and lifetime validation
- Cryptographically generated refresh tokens with hashed persistence, rotation, and revocation
- `User` and `Admin` role-based authorization
- Per-user task ownership enforced from authenticated claims
- Entity Framework Core with SQL Server and Code First migrations
- Built-in ASP.NET Core OpenAPI generation with Scalar interactive documentation
- Paginated task and admin-user lists
- Task filtering, search, and explicit-field sorting
- FluentValidation request validation
- Centralized RFC-style Problem Details and exception handling
- xUnit unit and integration tests

## Tech Stack

- .NET SDK 10.0.100 / ASP.NET Core 10 (`net10.0`)
- C# with nullable reference types enabled
- Entity Framework Core SQL Server and Design 10.0.10
- ASP.NET Core JWT Bearer 10.0.10
- ASP.NET Core OpenAPI 10.0.10 and Scalar.AspNetCore 2.16.16
- FluentValidation.DependencyInjectionExtensions 12.0.0
- SQL Server (LocalDB by default for local development)
- xUnit 2.9.3, ASP.NET Core MVC Testing 10.0.10, and EF Core InMemory 10.0.10

## Architecture / Project Structure

HTTP concerns stay in thin controllers, while services contain authentication, authorization-sensitive task operations, and query logic. Services use the EF Core `AppDbContext` directly; dependency injection connects the layers. Validation, JWT authorization, Problem Details, and OpenAPI are cross-cutting framework integrations.

```mermaid
flowchart LR
    Client --> Controllers
    Controllers --> Services
    Services --> AppDbContext["EF Core / AppDbContext"]
    AppDbContext --> SQLServer["SQL Server"]
    CrossCutting["JWT authorization · FluentValidation · Problem Details · OpenAPI"] -.-> Controllers
```

```text
TaskManagementApi/
├── src/TaskManagementApi/
│   ├── Common/             # Problem Details and pagination
│   ├── Configuration/      # JWT and admin-seed options
│   ├── Controllers/        # Auth, task, and admin HTTP endpoints
│   ├── Data/               # DbContext, entity mappings, and migrations
│   ├── DTOs/               # Request and response contracts
│   ├── Entities/           # User, task, and refresh-token models
│   ├── Interfaces/         # Service contracts
│   ├── Services/           # Application and persistence logic
│   ├── Validation/         # FluentValidation validators
│   └── Program.cs          # Dependency injection and HTTP pipeline
├── tests/TaskManagementApi.Tests/
├── screenshots/
├── PROJECT_PLAN.md
└── TaskManagementApi.slnx
```

## Prerequisites

- .NET 10 SDK (the repository requests SDK `10.0.100` and permits later feature bands through `rollForward: latestFeature`)
- SQL Server LocalDB on Windows, or another reachable SQL Server instance
- The `dotnet-ef` CLI tool compatible with EF Core 10

## Database Setup

The checked-in default connection string uses SQL Server LocalDB with Windows authentication and contains no password. Override `ConnectionStrings:DefaultConnection` through standard ASP.NET Core configuration when using another SQL Server instance.

Apply the existing migration from the repository root:

```powershell
dotnet ef database update --project .\src\TaskManagementApi\TaskManagementApi.csproj --startup-project .\src\TaskManagementApi\TaskManagementApi.csproj
```

## Configuration and Secrets

The important settings are:

| Key | Purpose | Checked-in default |
| --- | --- | --- |
| `ConnectionStrings:DefaultConnection` | SQL Server connection | LocalDB with integrated security |
| `Jwt:Issuer` | Expected token issuer | `TaskManagementApi` |
| `Jwt:Audience` | Expected token audience | `TaskManagementApi.Client` |
| `Jwt:Key` | HMAC signing key (minimum 32 UTF-8 bytes) | Empty; must be supplied securely |
| `Jwt:AccessTokenExpirationMinutes` | Access-token lifetime | `15` |
| `Jwt:RefreshTokenExpirationDays` | Refresh-token lifetime | `7` |
| `AdminSeed:*` | Optional development admin seed | Disabled unless explicitly configured |

Non-secret settings may live in `appsettings.json`. Never commit `Jwt:Key`, database passwords, or admin seed credentials. For local development, use .NET User Secrets (or equivalent environment variables):

```powershell
dotnet user-secrets set "Jwt:Key" "<YOUR-STRONG-JWT-SIGNING-KEY-AT-LEAST-32-BYTES>" --project .\src\TaskManagementApi\TaskManagementApi.csproj
```

Optional admin seeding is opt-in and runs only in the Development environment. Production does not seed an admin even if `AdminSeed:Enabled` is set. To enable it locally, supply every value through User Secrets using obvious local-only values:

```powershell
dotnet user-secrets set "AdminSeed:Enabled" "true" --project .\src\TaskManagementApi\TaskManagementApi.csproj
dotnet user-secrets set "AdminSeed:FirstName" "<LOCAL-ADMIN-FIRST-NAME>" --project .\src\TaskManagementApi\TaskManagementApi.csproj
dotnet user-secrets set "AdminSeed:LastName" "<LOCAL-ADMIN-LAST-NAME>" --project .\src\TaskManagementApi\TaskManagementApi.csproj
dotnet user-secrets set "AdminSeed:Email" "<LOCAL-ADMIN-EMAIL>" --project .\src\TaskManagementApi\TaskManagementApi.csproj
dotnet user-secrets set "AdminSeed:Password" "<LOCAL-ADMIN-PASSWORD>" --project .\src\TaskManagementApi\TaskManagementApi.csproj
```

Environment-variable keys use double underscores, for example `Jwt__Key` and `ConnectionStrings__DefaultConnection`.

## Running the Project

From a fresh clone at the repository root:

```powershell
dotnet restore
dotnet user-secrets set "Jwt:Key" "<YOUR-STRONG-JWT-SIGNING-KEY-AT-LEAST-32-BYTES>" --project .\src\TaskManagementApi\TaskManagementApi.csproj
dotnet ef database update --project .\src\TaskManagementApi\TaskManagementApi.csproj --startup-project .\src\TaskManagementApi\TaskManagementApi.csproj
dotnet run --project .\src\TaskManagementApi\TaskManagementApi.csproj --launch-profile https
```

In Development, open Scalar at `https://localhost:7183/scalar/v1`. The generated OpenAPI document is available at `https://localhost:7183/openapi/v1.json`. Both endpoints are Development-only. If the configured launch URL changes, use the base address printed by `dotnet run` with the same paths.

## Authentication Demo

1. Call `POST /api/auth/register` to create a `User` account.
2. Call `POST /api/auth/login` and copy the returned access token.
3. Open Scalar, choose the Bearer authentication option, and enter the access token.
4. Call the protected task endpoints.
5. When the access token expires, send the current refresh token to `POST /api/auth/refresh-token`.

A successful refresh revokes the submitted refresh token and returns a new access/refresh pair. Reusing an expired, revoked, or already rotated token fails. Logout revokes the submitted refresh token.

## API Endpoints

| Method | Route | Access | Purpose | Success |
| --- | --- | --- | --- | --- |
| `POST` | `/api/auth/register` | Anonymous | Register a user with the `User` role | `201 Created` |
| `POST` | `/api/auth/login` | Anonymous | Validate credentials and issue an access/refresh pair | `200 OK` |
| `POST` | `/api/auth/refresh-token` | Anonymous; valid refresh token required | Rotate a refresh token and issue a new token pair | `200 OK` |
| `POST` | `/api/auth/logout` | Anonymous; refresh token in body | Revoke a refresh token; repeated requests are idempotent | `204 No Content` |
| `GET` | `/api/tasks` | Bearer token | List the authenticated user's tasks | `200 OK` |
| `GET` | `/api/tasks/{id}` | Bearer token | Get an owned task | `200 OK` |
| `POST` | `/api/tasks` | Bearer token | Create a task owned by the current user | `201 Created` |
| `PUT` | `/api/tasks/{id}` | Bearer token | Replace the editable fields of an owned task | `200 OK` |
| `DELETE` | `/api/tasks/{id}` | Bearer token | Delete an owned task | `204 No Content` |
| `GET` | `/api/admin/users` | Bearer token + `Admin` role | List users without password or token data | `200 OK` |

### Task list query parameters

`GET /api/tasks` supports:

| Parameter | Behavior |
| --- | --- |
| `pageNumber` | 1-based page number; default `1`, minimum `1` |
| `pageSize` | Items per page; default `10`, range `1`–`100` |
| `status` | Optional `Pending`, `InProgress`, `Completed`, or `Cancelled` filter |
| `dueAfter` | Optional inclusive lower bound for `DueDateUtc` |
| `dueBefore` | Optional inclusive upper bound for `DueDateUtc`; cannot precede `dueAfter` |
| `search` | Optional title/description substring, maximum 200 characters |
| `sortBy` | `createdAt` (default), `dueDate`, `title`, or `status`; case-insensitive |
| `sortDirection` | `desc` (default) or `asc`; case-insensitive |

The response includes `items`, `pageNumber`, `pageSize`, `totalCount`, and `totalPages`. Every query is scoped to the authenticated user's ID before filters are applied.

### Admin user pagination

`GET /api/admin/users` accepts `pageNumber` (default `1`, minimum `1`) and `pageSize` (default `10`, range `1`–`100`). It requires the `Admin` role and returns pagination metadata with user DTOs only.

## Error Responses

The API uses ASP.NET Core Problem Details consistently. Request validation returns `400`; missing or invalid authentication returns `401`; insufficient role permission returns `403`; missing resources (including another user's task) return access-safe `404`; duplicate registration email returns `409`; and unexpected failures return a generic `500` without exception details. Problem responses include a `traceId` extension for correlation.

## Security Notes

- Passwords are hashed with ASP.NET Core's password hasher and are never returned.
- The JWT signing key is intentionally absent from source control and is validated at startup.
- Refresh tokens are generated with a cryptographically secure random source and persisted only as SHA-256 hashes.
- Refresh tokens expire and are rotated/revoked; replay of a rotated token is rejected.
- Task ownership comes from authenticated claims, never a client-supplied user ID.
- Task lookups, updates, and deletes include the owner ID; another user's task is hidden behind `404`.
- The user-list endpoint requires the `Admin` role and omits password hashes and token data.
- Admin seeding is Development-only, opt-in, validated, and expects credentials outside source control.
- JWT signing keys, raw tokens, passwords, password hashes, and refresh-token hashes are omitted from API responses.
- Unexpected production errors return a generic Problem Details response without exception or stack-trace disclosure.

## Testing

Run the complete unit and integration test suite from the repository root:

```powershell
dotnet test
```

The suite covers foundational configuration and persistence, registration/login, refresh-token lifecycle, endpoint authentication and authorization, task CRUD and ownership isolation, task query behavior, admin pagination/seeding, validation, status codes, and Problem Details responses.

## Screenshots

### API Overview

Scalar provides interactive OpenAPI documentation for the authentication, task-management, and administration endpoints.

![Scalar API overview](screenshots/scalar-overview.png)

### JWT-Authenticated Request

Protected endpoints use JWT Bearer authentication. The token is masked in the screenshot.

![JWT-authenticated task request](screenshots/jwt-authenticated-request.png)

### Task Pagination and Sorting

Task queries support pagination, filtering, search, and explicit-field sorting while remaining scoped to the authenticated user.

![Task pagination and sorting](screenshots/task-query-pagination.png)

### Admin User Listing

The Admin-only endpoint returns paginated user DTOs without exposing passwords or token data.

![Admin users endpoint](screenshots/admin-users-endpoint.png)
