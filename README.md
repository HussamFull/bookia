# Bookia Backend

International e-commerce bookstore backend built with **.NET 10 LTS**, **ASP.NET Core 10 Web API**, **Entity Framework Core 10**, and **Microsoft SQL Server** using **Clean Architecture**.

## Architecture

- `src/Bookia.Domain`: Domain entities, value objects (`Money`), domain exceptions, and guard primitives. The custom Identity user uses the lightweight Identity stores abstractions.
- `src/Bookia.Application`: Contracts (`ApiResponse<T>`, `PagedResult<T>`, `ErrorDetail`), configuration options, validation (`FluentValidation`), and use-case abstractions.
- `src/Bookia.Infrastructure`: Infrastructure implementations (SQL Server/EF Core 10, Identity, Payments, Storage, Email, Background Jobs added progressively per phase).
- `src/Bookia.Api`: ASP.NET Core composition root, `/api/v1` controllers, Serilog structured logging with redaction, `CorrelationIdMiddleware`, security headers, rate limiting, health checks, and OpenAPI/Scalar explorer.
- `tests/`: Unit and integration test suites (`Bookia.Domain.Tests`, `Bookia.Application.Tests`, `Bookia.Api.IntegrationTests`).

## Local Setup & Prerequisites

1. Install **.NET 10 SDK (x64)**.
2. Have **Microsoft SQL Server 2022/2025 Developer** (local instance or via `docker-compose.yml`).
3. Copy `.env.example` to `.env` or configure `dotnet user-secrets` for sensitive settings (never commit secrets). For example:
   ```bash
   dotnet user-secrets --project src/Bookia.Api init
   dotnet user-secrets --project src/Bookia.Api set "Jwt:SigningKey" "<YOUR_32_PLUS_CHAR_LOCAL_SIGNING_KEY>"
   ```
4. The Development connection string targets a local SQL Server instance with Windows authentication. Change `ConnectionStrings:BookiaDatabase` in `src/Bookia.Api/appsettings.Development.json` or set `ConnectionStrings__BookiaDatabase` for another local instance.

## Useful Commands

```bash
# Restore and build
dotnet restore Bookia.sln
dotnet build Bookia.sln

# Run tests
dotnet test Bookia.sln

# Apply the EF Core migrations (run before starting the API)
dotnet tool install --global dotnet-ef --version 10.0.15
dotnet ef database update --project src/Bookia.Infrastructure --startup-project src/Bookia.Api

# Run API locally
dotnet run --project src/Bookia.Api
```

The Development API startup seeds the `SuperAdmin`, `Admin`, and `Customer` roles, EUR/USD/SYP currencies, initial countries/regions, and non-secret application defaults. It does not create an administrator account or invent exchange rates.

The SQL Server integration tests use the configured local `BookiaDb` database and verify the applied migration, seeded reference records, and audit timestamps.

## Health Endpoints

- Liveness probe: `GET /health/live`
- Readiness probe (includes SQL Server): `GET /health/ready`
- Versioned health API: `GET /api/v1/health`
- OpenAPI v1 JSON: `GET /openapi/v1.json` (Development)
- Scalar API Explorer: `GET /scalar/v1` (Development)

## API Documentation & Postman

- OpenAPI specification snapshot: `docs/api/openapi/bookia-v1.openapi.json`
- Postman collection & environments: `docs/api/postman/`
