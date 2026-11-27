# Bookia API Postman Workspace

## Files
- `Bookia-API.postman_collection.json`: Main Postman Collection (v2.1.0), updated incrementally with every phase.
- `Bookia-Local.postman_environment.json`: Local ASP.NET Core environment (`http://localhost:5156` / `https://localhost:7109`).
- `Bookia-Development.postman_environment.json`: Remote development server template (placeholder until deployed).

## Import Instructions
1. Open Postman -> **Import**.
2. Select `Bookia-API.postman_collection.json`, `Bookia-Local.postman_environment.json`, and `Bookia-Development.postman_environment.json`.
3. Select the **Bookia - Local** environment in the top-right dropdown.
4. Start the API locally (`dotnet run --project src/Bookia.Api`) and run the **Health** folder.

## Automated Execution (Optional Newman)
```bash
newman run docs/api/postman/Bookia-API.postman_collection.json -e docs/api/postman/Bookia-Local.postman_environment.json
```
