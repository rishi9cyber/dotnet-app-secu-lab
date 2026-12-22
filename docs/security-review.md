# Security review: object-level authorization and SQL queries

## Scope

Reviewed surfaces: GET /api/documents/{id:guid}, GET /api/documents?q=..., JWT authentication configuration, and the SQLite data-access layer. All data in automated tests is synthetic. The project is a demonstration of review methodology, not evidence of employer experience or an external penetration test.

## Threat model

| Asset | Threat | Control | Evidence location |
| --- | --- | --- | --- |
| Document titles | Insecure direct object reference / BOLA | SQL WHERE clause includes tenant_id and owner_sub | DocumentStore.FindVisible |
| Search results | Cross-tenant data leakage | Same owner and tenant filtering applied before results | DocumentStore.SearchVisible |
| SQLite query | Injection through search text | Bound parameters; LIKE special characters escaped | DocumentStore.SearchVisible |
| API endpoints | Missing authentication | Authorization on /api route group | Program.cs |
| Token identity | Forged/untrusted subject | OIDC bearer validation of signature, issuer and audience | Program.cs |
| Availability | Simple request flooding | Fixed-window limiter (single instance only) | Program.cs |

## Finding SEC-001: object-ID substitution

**Risk:** If document retrieval queries by document ID only, any authenticated user who knows or guesses an ID could read another user's record.

**Implementation:** Both the document ID and the validated tenant and subject must match the stored record. A missing record and a record outside the caller's scope both return 404.

**Regression tests:** AnotherUserCannotReadDocumentByGuessingItsId, DifferentTenantCannotReadDocument, AnotherUserReceives404ForTheSameId and CrossTenantRequestReceives404.

## Finding SEC-002: SQL injection and LIKE wildcard manipulation

**Risk:** Concatenating the search term into a SQL statement can alter the query's meaning. Treating unescaped percent and underscore as LIKE wildcards can broaden searches.

**Implementation:** Parameterized SQLite commands bind every untrusted value. A separate escaping step treats LIKE wildcard characters literally. Query results are always filtered by trusted tenant and subject.

**Regression tests:** QuerySyntaxCannotBypassOwnerScope, LikeMetacharactersAreMatchedLiterally and InjectionLikeSearchDoesNotExposeForeignDocuments.

## Finding SEC-003: missing ownership claims

**Risk:** Authenticated tokens without expected claims can lead to mistaken implicit trust or unauditable access.

**Implementation:** Authorization requires a nonempty sub and tenant_id. A missing claim produces 403. The API cannot independently prove that the tenant claim was issued by a properly governed external identity provider; issuer configuration must establish that trust.

**Regression test:** MissingTenantClaimIsForbidden.

## SAST review workflow

1. Restore and build the solution; review compiler and dependency warnings.
2. Run a C# SAST rule set, prioritizing access controls, injection and hardcoded credentials.
3. Inspect findings against actual call paths and record whether each is confirmed, false positive or needs investigation.
4. Change the implementation and add a regression test; rerun the scan.
5. Capture tool version, rule set, timestamp, finding ID and before/after evidence.

## DAST validation procedure

1. Deploy only to an isolated lab with HTTPS and an actual test OIDC provider.
2. Provision two synthetic users in one tenant and a third user in another tenant. Seed matching synthetic documents through a non-public setup process.
3. In OWASP ZAP, configure an authenticated context and two test identities.
4. Test cross-user object-ID substitution, cross-tenant requests, empty or invalid bearer tokens, unexpected claims, SQL metacharacters and rate limits.
5. Export the scan report, manually verify the findings and document remediations.

## Limitations

No authenticated DAST scan, external vulnerability assessment or actual licensed Checkmarx/Qualys run is represented here. The test authentication handler is isolated to the test project. The API's SQLite connection is a lab choice, not a horizontally scalable persistence design. Shared authorization and tenant-claim verification would need deployment-specific review.
