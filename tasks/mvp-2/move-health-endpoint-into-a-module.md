# Move the health endpoint into a module

## Goal
Map /api/health from a Health module under src/Health/, the way the other areas map their endpoints, so src/Program.cs no longer maps it inline.

## Acceptance criteria
- A Health module under src/Health/ maps GET /api/health with the same response as today.
- The endpoint stays anonymous and stays outside the /api group that requires the XSRF token, as today.
- src/Program.cs no longer maps the health endpoint itself. The hubs and the fallback routes stay where they are.
- The existing API tests pass unchanged.
- docs/ARCHITECTURE.md names the Health module in its code map.

## Kind
chore

## Area
src/Program.cs, src/Health/, docs/ARCHITECTURE.md

## Out of scope
Any change to the response, to other endpoints or to the tests.
