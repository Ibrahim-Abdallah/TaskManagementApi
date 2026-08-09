# Task Management API — Project Plan

## 1. Project Purpose

Build a portfolio-ready **ASP.NET Core REST API with JWT Authentication** that demonstrates practical backend development skills for freelance clients.

The project should showcase:

- REST API design
- Authentication and authorization
- JWT access tokens
- Refresh token rotation/revocation
- Role-based authorization
- Entity Framework Core
- SQL Server
- Validation
- Error handling
- Pagination, filtering, and search
- Swagger / OpenAPI
- Automated tests
- Clean, maintainable code
- Clear GitHub documentation

The application domain will be a **Task Management API**.

This is primarily a portfolio/demo application, but the implementation should follow production-oriented engineering practices where reasonable.

---

## 2. Technology Stack

Use:

- **.NET 10 LTS**
- **ASP.NET Core 10 Web API**
- **C#**
- **Entity Framework Core 10**
- **SQL Server**
- **JWT Bearer Authentication**
- **ASP.NET Core built-in OpenAPI** with an interactive API documentation UI
- **FluentValidation** for request validation
- **xUnit** for automated tests

Prefer framework-native functionality where possible.

Do not introduce libraries or architectural patterns unless they provide clear value.

---

## 3. Scope

The application will contain three primary areas:

1. Authentication
2. Task Management
3. Administration

---

# 4. Functional Requirements

## 4.1 Authentication

Implement the following endpoints:

```http
POST /api/auth/register
POST /api/auth/login
POST /api/auth/refresh-token
POST /api/auth/logout
```

### Register

A user can register with:

- First name
- Last name
- Email
- Password
- Confirm password

Requirements:

- Email must be unique.
- Normalize email before comparison/storage where appropriate.
- Password must be securely hashed.
- Never store or log plaintext passwords.
- Newly registered users receive the default `User` role.

Example request:

```json
{
  "firstName": "Ibrahim",
  "lastName": "Developer",
  "email": "ibrahim@example.com",
  "password": "StrongPassword123!",
  "confirmPassword": "StrongPassword123!"
}
```

---

## 4.2 Login

A user logs in using:

```json
{
  "email": "ibrahim@example.com",
  "password": "StrongPassword123!"
}
```

On successful authentication return:

```json
{
  "accessToken": "...",
  "refreshToken": "...",
  "expiresAt": "..."
}
```

The access token should contain useful claims such as:

- User ID
- Email
- Role

Do not include sensitive information in JWT claims.

---

## 4.3 JWT Access Token

JWT configuration must be stored in configuration.

Example:

```json
{
  "Jwt": {
    "Issuer": "...",
    "Audience": "...",
    "Key": "...",
    "AccessTokenExpirationMinutes": 15,
    "RefreshTokenExpirationDays": 7
  }
}
```

### Security requirements

- Do not hard-code signing secrets in source code.
- Development secrets should use environment variables or .NET user secrets.
- Validate issuer.
- Validate audience.
- Validate signing key.
- Validate token lifetime.
- Use UTC timestamps.

---

# 5. Refresh Tokens

Implement refresh tokens.

Suggested entity:

```text
RefreshToken
- Id
- TokenHash
- UserId
- CreatedAtUtc
- ExpiresAtUtc
- RevokedAtUtc
- ReplacedByTokenId
```

Requirements:

- Generate refresh tokens using a cryptographically secure random generator.
- Store a hash of the refresh token rather than the raw token.
- Refresh tokens expire.
- Refresh tokens can be revoked.
- Implement refresh-token rotation.
- Reusing an already rotated/revoked refresh token must fail.
- Logout revokes the relevant refresh token.

---

# 6. Authorization

Use JWT Bearer authentication.

Protected endpoints must require authentication.

Example:

```csharp
[Authorize]
```

Implement two roles:

```text
User
Admin
```

Admin-only functionality must use role-based authorization.

Example:

```csharp
[Authorize(Roles = "Admin")]
```

---

# 7. Task Management

Authenticated users can manage their own tasks.

Endpoints:

```http
GET    /api/tasks
GET    /api/tasks/{id}
POST   /api/tasks
PUT    /api/tasks/{id}
DELETE /api/tasks/{id}
```

Optional endpoint:

```http
PATCH /api/tasks/{id}/status
```

---

## 7.1 Task Entity

Suggested properties:

```text
TaskItem
- Id
- Title
- Description
- Status
- DueDateUtc
- CreatedAtUtc
- UpdatedAtUtc
- UserId
```

Avoid naming the entity simply `Task` because it conflicts conceptually with `System.Threading.Tasks.Task`.

Use:

```text
TaskItem
```

---

## 7.2 Task Status

Use an enum:

```text
Pending
InProgress
Completed
Cancelled
```

---

# 8. Ownership Security

This requirement is critical.

A logged-in user may only:

- Read their own tasks
- Create tasks for themselves
- Update their own tasks
- Delete their own tasks

A user must never be able to access another user's task by changing an ID in the URL.

Example:

```text
User A owns Task 10
User B requests GET /api/tasks/10
Result: 404 or appropriate access-safe response
```

Do not trust a `UserId` supplied by the client.

Always derive the current user ID from authenticated claims.

---

# 9. Task Querying

The task-list endpoint should support:

## Pagination

Example:

```http
GET /api/tasks?pageNumber=1&pageSize=10
```

Response should contain pagination metadata.

Suggested response:

```json
{
  "items": [],
  "pageNumber": 1,
  "pageSize": 10,
  "totalCount": 0,
  "totalPages": 0
}
```

Set a sensible maximum page size.

---

## Filtering

Example:

```http
GET /api/tasks?status=Completed
```

Optional:

```http
GET /api/tasks?dueBefore=2026-08-31
GET /api/tasks?dueAfter=2026-08-01
```

---

## Search

Example:

```http
GET /api/tasks?search=jwt
```

Search at least:

- Title
- Description

---

## Sorting

Support a small explicit whitelist rather than arbitrary dynamic property names.

Examples:

```http
GET /api/tasks?sortBy=createdAt&sortDirection=desc
GET /api/tasks?sortBy=dueDate&sortDirection=asc
```

---

# 10. Admin API

Implement an admin endpoint:

```http
GET /api/admin/users
```

Admin users can view a paginated list of users.

Do not expose:

- Password hashes
- Security secrets
- Refresh-token hashes

Potential future endpoints are out of scope unless explicitly requested.

---

# 11. Database Model

Core entities:

```text
User
- Id
- FirstName
- LastName
- Email
- PasswordHash
- Role
- CreatedAtUtc

RefreshToken
- Id
- TokenHash
- UserId
- CreatedAtUtc
- ExpiresAtUtc
- RevokedAtUtc
- ReplacedByTokenId

TaskItem
- Id
- Title
- Description
- Status
- DueDateUtc
- CreatedAtUtc
- UpdatedAtUtc
- UserId
```

Relationships:

```text
User 1 ---- * TaskItem
User 1 ---- * RefreshToken
```

Add appropriate:

- Primary keys
- Foreign keys
- Unique indexes
- Required fields
- Length constraints
- Database indexes for commonly queried fields

Email must have a unique index.

---

# 12. Entity Framework Core

Use:

- SQL Server provider
- `DbContext`
- Code First
- EF Core migrations
- Async database APIs

Create an initial migration.

Avoid unnecessary generic repository abstractions around EF Core.

Business rules and use cases should live in services rather than controllers.

---

# 13. Project Structure

Keep the structure easy for a client or reviewer to understand.

Suggested structure:

```text
TaskManagementApi/
|
├── Controllers/
│   ├── AuthController.cs
│   ├── TasksController.cs
│   └── AdminController.cs
│
├── Data/
│   ├── AppDbContext.cs
│   └── Configurations/
│
├── Entities/
│   ├── User.cs
│   ├── RefreshToken.cs
│   └── TaskItem.cs
│
├── Enums/
│   ├── UserRole.cs
│   └── TaskItemStatus.cs
│
├── DTOs/
│   ├── Auth/
│   ├── Tasks/
│   └── Admin/
│
├── Services/
│   ├── AuthService.cs
│   ├── TokenService.cs
│   └── TaskService.cs
│
├── Interfaces/
│   ├── IAuthService.cs
│   ├── ITokenService.cs
│   └── ITaskService.cs
│
├── Validation/
│
├── Middleware/
│
├── Common/
│   ├── Pagination/
│   └── Errors/
│
├── Extensions/
│
├── Program.cs
├── appsettings.json
└── appsettings.Development.json
```

Also create a test project:

```text
TaskManagementApi.Tests/
```

Do not split the solution into many projects unless there is a concrete reason.

The purpose is clean maintainability, not architecture for architecture's sake.

---

# 14. Controllers

Controllers must be thin.

Controllers should mainly:

1. Accept HTTP input
2. Trigger validation
3. Read route/query information
4. Call application services
5. Return HTTP responses

Do not put significant business logic in controllers.

---

# 15. DTOs

Do not expose EF Core entities directly from API endpoints.

Create request and response DTOs.

Examples:

```text
RegisterRequest
LoginRequest
RefreshTokenRequest
AuthResponse

CreateTaskRequest
UpdateTaskRequest
UpdateTaskStatusRequest
TaskResponse
TaskQueryParameters

UserResponse
```

---

# 16. Validation

Use FluentValidation.

Validate at minimum:

## Register

- First name required
- Last name required
- Valid email
- Password required
- Password strength
- Password confirmation matches

## Tasks

- Title required
- Title maximum length
- Description maximum length
- Valid status
- Reasonable date rules where applicable

Validation failures should return a consistent API response.

---

# 17. Error Handling

Use centralized exception handling.

Prefer ASP.NET Core's modern exception-handling / Problem Details mechanisms where appropriate.

Do not add repetitive `try/catch` blocks to every controller action.

Return correct HTTP status codes.

Examples:

```text
200 OK
201 Created
204 No Content
400 Bad Request
401 Unauthorized
403 Forbidden
404 Not Found
409 Conflict
500 Internal Server Error
```

Do not return stack traces to API consumers in production.

Use a consistent error format.

---

# 18. API Response Behavior

Follow normal HTTP conventions.

Examples:

### Register

```text
201 Created
```

### Login

```text
200 OK
```

### Create task

```text
201 Created
```

Prefer `CreatedAtAction` when appropriate.

### Delete task

```text
204 No Content
```

---

# 19. OpenAPI / Interactive API Documentation

Use ASP.NET Core's built-in OpenAPI support as the API document generator.

Add an interactive API documentation UI suitable for .NET 10 (for example Scalar or Swagger UI), without replacing the built-in OpenAPI document generation unless there is a clear technical reason.

Requirements:

- Document endpoints.
- Add JWT Bearer authentication support.
- The interactive API UI must allow entering a JWT Bearer token.
- Protected endpoints should show authentication requirements.
- Add useful endpoint summaries/descriptions where practical.

The expected demo flow is:

```text
Register
   ↓
Login
   ↓
Receive JWT
   ↓
Authorize in Swagger
   ↓
Call protected endpoints
```

---

# 20. Seed Data

Provide a safe development-only way to create an admin account.

Do not hard-code a real password in source control.

Use one of:

- User Secrets
- Environment variables
- Development seed configuration

Document the process in the README.

Avoid silently creating production admin credentials.

---

# 21. Logging

Use `ILogger<T>`.

Log useful application events.

Never log:

- Passwords
- JWT signing keys
- Raw access tokens
- Raw refresh tokens

Avoid excessive logging of personal data.

---

# 22. Testing

Create meaningful automated tests.

At minimum test:

## Authentication

- Register succeeds
- Duplicate email rejected
- Valid login succeeds
- Invalid password rejected
- Refresh token succeeds
- Expired refresh token rejected
- Revoked refresh token rejected

## Authorization

- Anonymous user cannot access protected task endpoints
- Normal user cannot access admin endpoints

## Task ownership

- User can retrieve their own task
- User cannot retrieve another user's task
- User cannot update another user's task
- User cannot delete another user's task

## CRUD

- Create task
- Update task
- Delete task
- Pagination/filtering basics

Prefer testing important behavior over chasing an arbitrary coverage percentage.

---

# 23. Security Checklist

Before declaring the project complete, verify:

- [ ] Passwords are hashed
- [ ] JWT signing key is not committed
- [ ] JWT issuer validated
- [ ] JWT audience validated
- [ ] JWT lifetime validated
- [ ] JWT signature validated
- [ ] Refresh tokens are cryptographically random
- [ ] Refresh tokens are stored hashed
- [ ] Refresh-token rotation implemented
- [ ] Revoked refresh tokens rejected
- [ ] User task ownership enforced server-side
- [ ] Client cannot choose another user's ID
- [ ] Admin endpoints require Admin role
- [ ] Sensitive data is not returned in API responses
- [ ] Sensitive tokens/passwords are not logged
- [ ] HTTPS redirection enabled
- [ ] Production errors do not leak stack traces

---

# 24. Code Quality Rules

Codex must follow these rules:

- Enable nullable reference types.
- Use async/await for I/O.
- Pass `CancellationToken` where useful in request/database flows.
- Use dependency injection.
- Prefer readable code over clever abstractions.
- Avoid generic repositories.
- Avoid unnecessary inheritance.
- Avoid premature abstractions.
- Avoid static service locators.
- Avoid business logic in controllers.
- Keep methods focused.
- Use clear naming.
- Add comments only when they explain *why*, not obvious *what*.
- Do not suppress compiler warnings without a documented reason.
- Project must compile with no errors.
- Resolve meaningful warnings where practical.

---

# 25. Configuration

`appsettings.json` may contain non-secret configuration.

Secrets must not be committed.

Expected configuration areas:

```text
ConnectionStrings
Jwt
AllowedHosts
Logging
```

Provide:

```text
appsettings.example.json
```

or document required environment variables in README.

---

# 26. README Requirements

Create a professional `README.md`.

It must include:

## Overview

Short explanation of what the API does.

## Features

Mention:

- ASP.NET Core REST API
- JWT Authentication
- Refresh Tokens
- Role-Based Authorization
- EF Core
- SQL Server
- Swagger/OpenAPI
- Pagination
- Filtering
- Search
- Validation
- Global Error Handling
- Automated Tests

## Tech Stack

List key technologies.

## Architecture / Project Structure

Explain the folder structure briefly.

## Database Setup

Explain:

```bash
dotnet ef database update
```

and prerequisite configuration.

## Running the Project

Provide exact commands.

## Authentication Demo

Explain:

```text
Register → Login → JWT → Swagger Authorize → Protected endpoints
```

## API Endpoints

Provide a concise endpoint table.

## Security Notes

Explain secrets/configuration.

## Testing

Explain:

```bash
dotnet test
```

## Screenshots

Reserve a section for Swagger screenshots.

---

# 27. GitHub Portfolio Presentation

Target repository structure:

```text
TaskManagementApi/
├── src/
├── tests/
├── screenshots/
├── README.md
├── PROJECT_PLAN.md
├── .gitignore
└── TaskManagementApi.slnx
```

The repository should be understandable without opening every source file.

---

# 28. Freelancer Portfolio Positioning

Suggested portfolio title:

> ASP.NET Core REST API with JWT Authentication & Role-Based Authorization

Suggested skills demonstrated:

```text
ASP.NET Core
REST API
C#
JWT
Authentication
Authorization
Entity Framework Core
SQL Server
Swagger
Backend Development
```

The portfolio should demonstrate that the developer can build secure backend APIs rather than only basic CRUD applications.

---

# 29. Definition of Done

The project is complete only when all of the following are true:

- [ ] Solution builds successfully
- [ ] Database migrations work
- [ ] User registration works
- [ ] Login works
- [ ] JWT authentication works
- [ ] Refresh token rotation works
- [ ] Logout/revocation works
- [ ] User role works
- [ ] Admin role works
- [ ] Task CRUD works
- [ ] Task ownership is enforced
- [ ] Pagination works
- [ ] Filtering works
- [ ] Search works
- [ ] Sorting works
- [ ] Validation works
- [ ] Global error handling works
- [ ] Swagger authentication works
- [ ] Automated tests pass
- [ ] Secrets are not committed
- [ ] README is complete
- [ ] Repository is ready for GitHub portfolio use

Run before completion:

```bash
dotnet restore
dotnet build
dotnet test
```

All commands must succeed.

---

# 30. Implementation Phases

Codex should NOT implement the entire project as one uncontrolled change.

Use the following phases.

## Phase 1 — Foundation

Preserve the existing Visual Studio solution and Web API project. The repository currently uses the modern `.slnx` solution format; do not create a duplicate `.sln` file unless explicitly requested.

Create or configure:

- Existing solution (`TaskManagementApi.slnx`)
- Existing Web API project
- Test project
- Folder structure
- Required NuGet packages
- Configuration models
- DbContext
- Entities
- Entity configurations
- Initial migration
- Basic Swagger/OpenAPI setup

Verify:

```bash
dotnet build
dotnet test
```

---

## Phase 2 — Authentication

Implement:

- Registration
- Secure password hashing
- Login
- JWT generation
- Authentication configuration
- Current-user claim handling

Add tests.

Verify build and tests.

---

## Phase 3 — Refresh Tokens

Implement:

- Secure refresh-token generation
- Hashed storage
- Refresh endpoint
- Rotation
- Revocation
- Logout

Add tests.

Verify build and tests.

---

## Phase 4 — Task CRUD & Ownership

Implement:

- Create
- Read
- Update
- Delete
- Authenticated-user ownership restrictions

Add ownership/security tests.

Verify build and tests.

---

## Phase 5 — Query Features

Implement:

- Pagination
- Filtering
- Search
- Sorting
- Paginated response model

Add tests.

Verify build and tests.

---

## Phase 6 — Administration

Implement:

- Admin role
- Admin authorization
- Paginated users endpoint
- Safe development admin seeding

Add tests.

Verify build and tests.

---

## Phase 7 — API Quality

Implement/refine:

- FluentValidation
- Problem Details / centralized exception handling
- Correct HTTP status codes
- Logging
- CancellationToken usage
- Swagger documentation

Verify all endpoints.

---

## Phase 8 — Portfolio Polish

Create/refine:

- README
- Endpoint documentation
- Setup instructions
- `.gitignore`
- `appsettings.example.json` or configuration documentation
- Screenshot placeholders
- Architecture overview

Run:

```bash
dotnet restore
dotnet build
dotnet test
```

Perform a final security and code-quality review.

---

# 31. Codex Working Rules

When Codex is executing this plan:

1. Read this entire file before making changes.
2. Inspect the existing repository first.
3. Preserve valid existing work.
4. Do not silently change the agreed scope.
5. Work one phase at a time.
6. Before coding a phase, state the files/components that will change.
7. After coding, run relevant build/tests.
8. Fix failures caused by the change.
9. Summarize what changed.
10. Mention unresolved issues explicitly.
11. Do not claim a command passed unless it was actually run successfully.
12. Do not commit secrets.
13. Do not replace secure implementation with shortcuts merely to make tests pass.
14. Keep the code understandable for a human reviewer and potential freelance client.

---

# 32. Out of Scope for Version 1

Do NOT add unless specifically requested later:

- Frontend UI
- Microservices
- Docker orchestration
- Kubernetes
- Redis
- Message queues
- CQRS/MediatR
- Event sourcing
- Generic repository pattern
- Social login
- OAuth authorization server implementation
- Email verification
- Forgot-password email flow
- Multi-tenancy
- File uploads
- Real-time SignalR
- Cloud deployment infrastructure

These can become future portfolio enhancements after Version 1 is complete.

---

# 33. Future Enhancements

Possible Version 2 improvements:

- Email verification
- Password reset
- Docker support
- CI workflow
- Rate limiting
- Health checks
- Structured observability
- API versioning
- Integration-test database containers
- Deployment to Azure
- Frontend client
- Audit logging

Do not implement these in Version 1 unless the project owner explicitly changes the scope.

---

# 34. Primary Goal

The final repository should make a freelance client quickly understand:

> This developer can design and build a secure, maintainable ASP.NET Core backend API with authentication, authorization, SQL Server, EF Core, testing, and professional API documentation.

That goal is more important than adding unnecessary features or architectural complexity.
