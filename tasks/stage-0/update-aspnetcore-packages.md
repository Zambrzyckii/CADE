# Update ASP.NET Core packages to 10.0.16

## Goal
Fix the backend restore, which fails since CVE-2026-136581 because `TreatWarningsAsErrors` turns the NuGet audit
warning NU1902 into an error. The fix is in version 10.0.16.

## Acceptance criteria
- Every `Microsoft.AspNetCore.*` package reference in `src/Claushh.Api.csproj` and
  `tests/Claushh.Api.Tests/Claushh.Api.Tests.csproj` uses version 10.0.16.
- If restore then reports a package downgrade (NU1605), `Microsoft.EntityFrameworkCore.Design` moves to 10.0.16
  too. No other package changes.
- `dotnet restore` reports no NU1902 and no NU1605.
- `dotnet build` succeeds for the whole solution.
- `npm ci` and then `npm run build` in `web/` succeed. This checks that the sandbox can build the frontend too.

## Area
`src/Claushh.Api.csproj`, `tests/Claushh.Api.Tests/Claushh.Api.Tests.csproj`

## Out of scope
- Running `dotnet test`. The sandbox has no Docker.
- Any change to code, to `web/` or to other packages.
