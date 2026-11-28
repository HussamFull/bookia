# Bookia Backend

International e-commerce bookstore backend built with **.NET 10 LTS**, **ASP.NET Core 10 Web API**, **Entity Framework Core 10**, and **Microsoft SQL Server** using **Clean Architecture**.

## Architecture

- `src/Bookia.Domain`: Domain entities, value objects (`Money`), domain exceptions, and guard primitives. The custom Identity user uses the lightweight Identity stores abstractions.
- `src/Bookia.Application`: Contracts (`ApiResponse<T>`, `PagedResult<T>`, `ErrorDetail`), configuration options, validation (`FluentValidation`), and use-case abstractions.
- `src/Bookia.Infrastructure`: Infrastructure implementations (SQL Server/EF Core 10, Identity, Payments, Storage, Email, Background Jobs added progressively per phase).
- `src/Bookia.Api`: ASP.NET Core composition root, `/api/v1` controllers, Serilog structured logging with redaction, `CorrelationIdMiddleware`, security headers, rate limiting, health checks, and OpenAPI/Scalar explorer.
- `tests/`: Unit and integration test suites (`Bookia.Domain.Tests`, `Bookia.Application.Tests`, `Bookia.Api.IntegrationTests`).

## Quick Start (PowerShell)

1. Install **.NET 10 SDK (x64)**.
2. Start a local SQL Server 2022/2025 instance and create/configure the `BookiaDb` connection. The checked-in Development configuration uses Windows authentication to `localhost`.
3. Configure secrets with User Secrets; do not commit signing keys or administrator credentials:
   ```powershell
   dotnet user-secrets --project .\src\Bookia.Api init
   dotnet user-secrets --project .\src\Bookia.Api set "Jwt:SigningKey" "<your-unique-32-plus-character-local-key>"
   dotnet user-secrets --project .\src\Bookia.Api set "Seed:SuperAdmin:Email" "<your-admin-email>"
   dotnet user-secrets --project .\src\Bookia.Api set "Seed:SuperAdmin:Password" "<your-strong-unique-password>"
   ```
4. If your SQL Server connection differs, set it in User Secrets:
   ```powershell
   dotnet user-secrets --project .\src\Bookia.Api set "ConnectionStrings:BookiaDatabase" "Server=localhost;Database=BookiaDb;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True;MultipleActiveResultSets=True"
   ```
5. Apply migrations and start the API:
   ```powershell
   dotnet tool install --global dotnet-ef --version 10.0.15
   dotnet ef database update --project .\src\Bookia.Infrastructure --startup-project .\src\Bookia.Api
   dotnet run --project .\src\Bookia.Api --launch-profile http
   ```
   The API listens at `http://localhost:5156`. On first startup, reference data and the optional SuperAdmin account are seeded from configured settings.

## Useful Commands

```powershell
# Restore and build
dotnet restore .\Bookia.sln
dotnet build .\Bookia.sln

# Run tests
dotnet test .\Bookia.sln

# Apply the EF Core migrations (run before starting the API)
dotnet tool install --global dotnet-ef --version 10.0.15
dotnet ef database update --project .\src\Bookia.Infrastructure --startup-project .\src\Bookia.Api
dotnet ef migrations has-pending-model-changes --project .\src\Bookia.Infrastructure --startup-project .\src\Bookia.Api

# Run API locally
dotnet run --project .\src\Bookia.Api --launch-profile http
```

The Development API startup seeds the `SuperAdmin`, `Admin`, and `Customer` roles, EUR/USD/SYP currencies, initial countries/regions, and non-secret application defaults. A SuperAdmin account is created only when `Seed:SuperAdmin:Email` and `Seed:SuperAdmin:Password` are configured; do not use production credentials in local development.

The SQL Server integration tests use the configured local `BookiaDb` database and verify the applied migration, seeded reference records, and audit timestamps.

## Health Endpoints

- Liveness probe: `GET /health/live`
- Readiness probe (includes SQL Server): `GET /health/ready`
- Versioned health API: `GET /api/v1/health`
- OpenAPI v1 JSON: `GET /openapi/v1.json` (Development)
- Scalar API Explorer: `GET /scalar` (Development; redirects to the explorer root)

## API Documentation & Postman

- OpenAPI specification snapshot: [docs/api/openapi/bookia-v1.openapi.json](docs/api/openapi/bookia-v1.openapi.json)
- Postman collection and environments: [docs/api/postman/](docs/api/postman/)
- Flutter/Dio integration guide and complete route matrix: [docs/api/FLUTTER_API_INTEGRATION.md](docs/api/FLUTTER_API_INTEGRATION.md)
- Request and response examples: [docs/api/examples/](docs/api/examples/)
- Phase 10 final runtime/build/test report: [docs/api/runtime-validation-report.md](docs/api/runtime-validation-report.md)

The local Postman environment targets `http://localhost:5156`. The Development environment URL is an intentional `example.invalid` placeholder until deployment is provisioned. Set customer and admin tokens by running the corresponding login request; never store real credentials in the collection or commit them.
