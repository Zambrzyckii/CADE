# Read the test database from the environment

## Goal
Let the API tests use an external PostgreSQL database named by the environment variable CLAUSHH_TEST_DATABASE, so they can run where no Docker daemon exists. Without the variable the tests keep starting their own container.

## Acceptance criteria
- When CLAUSHH_TEST_DATABASE holds a connection string, ApiFactory uses it for ConnectionStrings:Claushh and neither builds nor starts a Testcontainers container. Testcontainers checks for a Docker daemon already when it builds a container.
- When CLAUSHH_TEST_DATABASE is unset or empty, ApiFactory behaves exactly as today.
- The variable never reaches the environment of a process the API starts. The tests that check the child environment still pass.
- docs/ARCHITECTURE.md, section "Tests", names the variable in one sentence.

## Kind
chore

## Area
tests/Claushh.Api.Tests/Support/ApiFactory.cs, docs/ARCHITECTURE.md

## Out of scope
Any change to the API itself, to other test files or to CI.
