# ASP.NET Core access-control security lab

A small API security exercise built around **broken object-level authorization (BOLA)** and **SQL injection prevention**. The API stores records in SQLite and only returns a record when the authenticated subject and tenant both match its owner. The project targets .NET 10.

This is an educational implementation, not a production identity platform or a record of professional SAST/DAST experience.

## What is implemented

- JWT bearer authentication configured for an external OIDC issuer; signature, issuer, audience and expiration are validated.
- Owner-level and tenant-level authorization for record retrieval and search.
- Parameterized SQL and literal escaping of SQL LIKE metacharacters.
- Default-deny behavior for missing subject/tenant claims, plus uniform 404 responses for inaccessible records.
- Input length limits, simple fixed-window rate limiting, HTTPS redirection and two defensive HTTP headers.
- Unit and HTTP integration tests using synthetic accounts and an explicitly test-only authentication handler.

## Project layout

| Path | Responsibility |
| --- | --- |
| src/SecurityLab.Api/Program.cs | API routes, middleware and JWT validation |
| src/SecurityLab.Api/DocumentStore.cs | SQLite queries and owner filtering |
| src/SecurityLab.Api/DocumentScope.cs | Claims-based document scope |
| tests/SecurityLab.Tests/DocumentStoreTests.cs | Query and authorization regression tests |
| tests/SecurityLab.Tests/ApiSecurityTests.cs | HTTP 401/403/404 and object-scope tests |
| docs/security-review.md | Threat model, findings and verification plan |

## Build and test

Install the supported .NET 10 SDK, then run:

~~~bash
dotnet restore tests/SecurityLab.Tests/SecurityLab.Tests.csproj
dotnet test tests/SecurityLab.Tests/SecurityLab.Tests.csproj --configuration Release
~~~

These tests do not require an identity provider or network-exposed database. The test-only authentication scheme cannot be enabled through an HTTP header in the production API.

## Running the API

~~~bash
dotnet run --project src/SecurityLab.Api
~~~

The /healthz endpoint can be reached without authentication. /api/documents and /api/documents/{id} require a **real access token from a trusted OIDC provider** with an exact API audience and trusted sub and tenant_id claims.

The checked-in Authority value, https://issuer.example.invalid/, is intentionally unusable. Replace Authentication:Authority and Authentication:Audience using secure configuration, for example user-secrets or environment variables. Do not commit bearer tokens or signing keys. The API starts with an empty SQLite database; synthetic records are inserted by the test suite, not by a public write endpoint.

## Security test scenarios

| Scenario | Expected behavior |
| --- | --- |
| No bearer token | 401 |
| Missing tenant claim | 403 |
| User guesses someone else's record ID | 404 |
| User supplies another tenant's record ID | 404 |
| Search attempts to inject SQL | No scope bypass |
| User searches another user's title | Only own records returned |
| SQL LIKE query contains percent signs | Treated as literal input |

Run the tests to obtain actual results; do not infer passing results from this README.

## SAST and DAST

- **SAST:** Inspect the source and run a C# static-analysis tool (such as Semgrep or Checkmarx where licensed). Review hardcoded secrets, authorization checks, unsafe SQL and insecure configuration.
- **DAST:** Run the API with a dedicated test identity provider and synthetic records, configure an authenticated OWASP ZAP context, then test object-ID substitution, missing tokens, altered tenants and input probes. An unauthenticated scan alone will not exercise BOLA controls.

No Checkmarx, Qualys or OWASP ZAP report is included or claimed. See docs/security-review.md for evidence and remaining security gaps.

## Boundaries

The API does not provide provisioning, audit persistence, encryption-key management, production-grade distributed throttling or an administration interface. SQLite is used to make the access-control rules inspectable. For an enterprise deployment, add centralized audit evidence, authorization policy review, database migration controls, alerting, secret rotation and load testing.
