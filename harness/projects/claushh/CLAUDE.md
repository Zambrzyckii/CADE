# Claushh in CADE

- `src/` holds the .NET 10 API (`src/Claushh.Api.csproj`), `tests/` the xUnit v3 tests, `web/` the Angular frontend.
- Build the backend with `dotnet build` in the repository root. Build the frontend with `npm ci` and then
  `npm run build` in `web/`.
- Run `/harness/bin/cade-check <name>` for the check your change affects, `backend-build`, `backend-tests`, `web-tests` or `web-build`, and `/harness/bin/cade-check` once before you finish. The API tests use the PostgreSQL database named in `CLAUSHH_TEST_DATABASE`, which lives as long as this run.
- Do not start containers. This sandbox has no Docker.
- Do not commit and do not push. Leave every change in the working tree. CADE commits and opens the pull request.
- Write code, comments and docs in English and follow the conventions of the files around your change.
- Change only what the task asks for.
