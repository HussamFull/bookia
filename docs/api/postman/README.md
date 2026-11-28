# Bookia API Postman Workspace

## Files
- `Bookia-API.postman_collection.json`: Main Postman Collection (v2.1.0), updated incrementally with every phase.
- `Bookia-Local.postman_environment.json`: Local ASP.NET Core environment (`http://localhost:5156` / `https://localhost:7109`).
- `Bookia-Development.postman_environment.json`: Remote development server template (placeholder until deployed).

## Import Instructions
1. Open Postman -> **Import**.
2. Select `Bookia-API.postman_collection.json`, `Bookia-Local.postman_environment.json`, and `Bookia-Development.postman_environment.json`.
3. Select the **Bookia - Local** environment in the top-right dropdown.
4. Configure a local JWT signing key through User Secrets, start the API (`dotnet run --project .\src\Bookia.Api --launch-profile http`), and run the **Health** or **Authentication** folder.

The Authentication folder includes registration, login, refresh rotation, logout, OTP password reset, and Google/Apple sign-in and linking requests. Set a real email and password before running the collection. Provider flows require valid identity tokens and configured client IDs. See [AUTHENTICATION.md](../AUTHENTICATION.md) for token handling, email, provider, and rate-limit setup.

The collection saves access/refresh tokens and user/order IDs in the active environment. Login also saves an `Admin`/`SuperAdmin` token to `adminAccessToken`; the Administration folder uses only that variable. Configure a SuperAdmin account locally with `Seed:SuperAdmin:Email` and `Seed:SuperAdmin:Password` User Secrets. The Development environment URL is intentionally `example.invalid` until an endpoint is provisioned.

The Phase 10 contract-completeness test compares the collection against the checked-in OpenAPI snapshot and verifies coverage for all documented method/path operations. An anonymous admin-summary request asserts that protected admin access returns `401`.

## Automated Execution (Optional Newman; requires Node.js)
```bash
newman run docs/api/postman/Bookia-API.postman_collection.json -e docs/api/postman/Bookia-Local.postman_environment.json
```
