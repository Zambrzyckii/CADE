# Claushh in APSS

- `src/` holds the .NET 10 API (`src/Claushh.Api.csproj`), `tests/` the xUnit v3 tests, `web/` the Angular frontend.
- Build the backend with `dotnet build` in the repository root. Build the frontend with `npm ci` and then
  `npm run build` in `web/`.
- Do not run `dotnet test`. The API tests start PostgreSQL through Testcontainers, which needs Docker, and this
  sandbox has no Docker.
- Do not commit and do not push. Leave every change in the working tree. APSS commits and opens the pull request.
- Write code, comments and docs in English and follow the conventions of the files around your change.
- Change only what the task asks for.
