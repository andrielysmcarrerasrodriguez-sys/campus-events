# Campus Events Management System (CEMS)

Course Project #1: ASP.NET Core MVC/Razor, Identity, EF Core and SQL Server.
The authoritative project has a flat layout; run the commands below from the folder containing CampusEvents.slnx.

## Project layout

- CampusEvents.slnx: application plus the internal tests project.
- global.json: the stable SDK used locally and by CI.
- CampusEvents.csproj, Controllers/, Models/, Views/, Data/, Services/, Migrations/, wwwroot/.
- tests/CampusEvents.Tests/: xUnit tests using real Identity, cookies, antiforgery and disposable SQL databases.
- .github/workflows/cems-ci.yml and cems-deploy-azure.yml: prepared CI and manually gated CD.
- RTM.MD: current requirement/evidence matrix; docs/lesson-04-traceability.md retains the L04 record.

## Lesson 09 local hardening and operations

The working branch is `lesson-09`, based on `04e22d15184231f13ab449bea4e27c2dfd24c945` plus uncommitted local hardening. The remote [PR #2](https://github.com/andrielysmcarrerasrodriguez-sys/campus-events/pull/2) remains open. Its [CEMS CI run](https://github.com/andrielysmcarrerasrodriguez-sys/campus-events/actions/runs/48929016575) passed 166 tests against provisional PR merge `b9b9e662c8f62abd39d57c3a97e183cb8e3dd641`; it does not validate the later local changes.

Local L09 full-suite result: **176 executed, 176 passed, 0 failed and 0 skipped**, audited restore and Release build exit 0, zero warnings/errors. All 166 inherited test names remain present and passed. Evidence: `LOCAL_L09_EVIDENCE/final-suite.trx` and `final-suite-summary.json`. The initial Production check reproduced HTTP 200 on direct GET/POST `/Home/Error` (2 FAIL / 2 PASS); the minimal status correction passed all four cases. The controlled fault filter ships only in tests. The inherited generic shared Error view is retained.

Account Login/Register POSTs now have a per-route/resolved-IP fixed-window laboratory budget of **5 per minute**, no queue, and HTTP 429 with safe retry guidance and `Retry-After`. GETs and Event-registration rules retain their existing contracts. Production values may be configured through `AccountRateLimit:PermitLimit` and `AccountRateLimit:Window`; traffic, shared NAT, trusted proxies and multiple instances require an approved host policy. Identity retains `lockoutOnFailure: false`.

HTTP logging allows only method, canonical MVC route, final status and duration. Route values become `{id}` and unmatched/static paths are hidden; query strings, headers, bodies, cookies and form fields are excluded. Development explicitly enables the middleware category at Information. Production log destination, access and retention remain pending operator approval; HTTP-log evidence does not certify SQL, exception or infrastructure logs.

- [Project 1 traceability and L09 evidence](docs/Project1-Traceability.md), alongside the preserved [RTM](RTM.MD).
- [Production Readiness and control owners](docs/Production-Readiness.md).
- [Deployment Operations SOP](docs/Operations-SOP.md).
- [Recovery runbook and incident playbook](docs/Recovery-and-Incident-Response.md).

`LOCAL_L09_EVIDENCE` means the private sibling directory `../validation-evidence/lesson09-local-hardening-04e22d1/` from this repository root, not an automatically defined environment variable. It contains TRX, command logs, source hashes and sanitized HTTP evidence. Historical `EVIDENCE_ROOT` references below remain valid archive aliases. Neither archive is committed.

## Prerequisites and protected configuration

Use the stable .NET SDK **10.0.405** and SQL Server / SQL Server Express LocalDB on Windows. R1 verified this stable SDK is installed. `global.json` sets `rollForward: disable` and `allowPrerelease: false`, so every command from this root selects exactly 10.0.405. Install that SDK if it is missing; a different SDK produces a controlled selection failure. CI uses `actions/setup-dotnet@v6` with `global-json-file: global.json` to install the same version on `windows-2025`, regardless of other preinstalled SDKs. Future SDK updates require a deliberate version change and verification. Keep the EF CLI compatible with the existing EF Core 10.0.x migrations (record dotnet ef --version before use). No dependency upgrade is implied.

From this project folder, configure a private Development database via user secrets:
~~~powershell
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<private Development SQL connection>"
dotnet user-secrets set "SeedAccounts:Organizer:Email" "<approved Development email>"
dotnet user-secrets set "SeedAccounts:Organizer:Password" "<private Development password>"
dotnet user-secrets set "SeedAccounts:Administrator:Email" "<approved Development email>"
dotnet user-secrets set "SeedAccounts:Administrator:Password" "<private Development password>"
~~~

Placeholders must be replaced privately. Never paste real values into source, logs, videos or GitHub Actions.
Development seeding preserves existing identities/relationships and refuses ambiguous privileged-account collisions. It is disabled outside Development; it is not a production Administrator bootstrap mechanism.

## Restore, build and tests

~~~powershell
dotnet --version # expected: 10.0.405
dotnet restore .\CampusEvents.slnx -p:NuGetAudit=true -p:NuGetAuditMode=all -p:NuGetAuditLevel=low
dotnet build .\CampusEvents.slnx -c Release --no-restore
dotnet test .\CampusEvents.slnx -c Release --no-build --no-restore --logger "trx;LogFileName=CemsLocal.trx" --results-directory "<existing evidence folder outside the repository>"
~~~

The last F2 **local** Release verification on 10 December 2026 discovered and executed **166 tests: 166 PASS, 0 FAIL, 0 SKIP**. It preserved the 70 L01-L04/F1 tests and added 96 F2 cases. Tests use real Identity, cookies, antiforgery and isolated SQL; they check persisted rows from fresh contexts, including controlled concurrency scenarios. This result does not prove that GitHub Actions or Production passed. R1 repeated the local Release verification on 10 December 2026 with SDK 10.0.405: **166/166 PASS, 0 FAIL, 0 SKIP**, restore/build/test exit 0 and build with no warnings or errors. All F2 test names remain present. Consult RTM.MD for the historical and R1 evidence.

If an existing local host locks the normal Release DLL, use an isolated artifacts directory **under this source root**: the inherited HTTP fixtures locate the web project by walking up from test output. Keep logs/results outside Git. Run each next command only after the preceding command succeeds:

```powershell
$cemsArtifacts = Join-Path $PWD 'bin\lesson09-validation\artifacts'
$cemsEvidence = '<existing private evidence folder outside Git>'
dotnet restore .\CampusEvents.slnx -p:NuGetAudit=true -p:NuGetAuditMode=all -p:NuGetAuditLevel=low --artifacts-path $cemsArtifacts
dotnet build .\CampusEvents.slnx -c Release --no-restore --artifacts-path $cemsArtifacts
dotnet test .\CampusEvents.slnx -c Release --no-build --no-restore --artifacts-path $cemsArtifacts --logger "trx;LogFileName=CemsLocal.trx" --results-directory $cemsEvidence
dotnet publish .\CampusEvents.csproj -c Release --no-build --no-restore --artifacts-path $cemsArtifacts -o (Join-Path $cemsEvidence 'publish')
```

Before packaging, exclude `appsettings.Development.json` from the **generated** publication, check for private/test files, and zip the published contents. Record SHA-256, base commit and the actual source manifest. A local package built from uncommitted changes must be labelled as such; it is not the commit-addressed artifact consumed by GitHub CD. The final validation evidence records the exact commands and hashes actually used.

By default tests use (localdb)\MSSQLLocalDB and create unique CemsL02Test_<GUID> databases. The fixture disposes only its own new database. Do not manually delete preexisting databases matching that prefix. Tests are serial and override the web host connection in Testing. Leave CEMS_TEST_SQLSERVER unset unless an explicitly approved test server is available; if set it must target master, without AttachDBFilename, never an application database. Do not set the test connection to Azure production SQL.

## Migrations and local execution

Review the intended database and migration history before modifying any schema. Back up data and establish the restore/approval procedure for any non-disposable target.
~~~powershell
dotnet ef migrations list --project .\CampusEvents.csproj --startup-project .\CampusEvents.csproj
# Only after confirming the private Development target:
dotnet ef database update --project .\CampusEvents.csproj --startup-project .\CampusEvents.csproj
dotnet run --project .\CampusEvents.csproj --launch-profile http
~~~

Open the printed URL (the existing HTTP profile uses http://localhost:5275).
For the existing HTTPS profile, first trust the local development certificate when appropriate:
~~~powershell
dotnet dev-certs https --trust
dotnet run --project .\CampusEvents.csproj --launch-profile https
~~~
The HTTPS profile currently uses https://localhost:7106; the process output is authoritative.

Registration creates an ordinary account without automatically signing it in. Organizer/Administrator are separate memberships. Roster access is Organizer AND (owner OR Administrator). Hiding its link complements server authorization. Draft Details behavior is unchanged.

## Implemented behavior and verification boundary

- Account registration with visible confirmation and no automatic login; login, logout and accessible final HTTP 403 feedback.
- Organizer event creation/edit/publication/cancellation and eligible Draft deletion; ownership stays enforced even with Administrator membership. CreatedAt, initial Draft status and owner are assigned by the server.
- Participant registration only for eligible Published future events, with capacity and duplicate protection, own registrations and cancellation/reuse of a released place.
- Roster access using Organizer AND (owner OR Administrator); Administrator Organizer-role/category management, case-insensitive category uniqueness and referenced-category protection.
- Administrative oversight across owners/statuses with SQL pagination, stable ordering, 10/25/50 sizes, explicit invalid-size HTTP 400 and page-state retention after cancellation.

These behaviors have local HTTP/SQL coverage. Deployed UC-001-008 acceptance, browser compatibility/accessibility across all flows, restart persistence and the Details Draft/Capstone interpretation remain pending. Draft Details remains HTTP 404 without a new owner or Administrator exception.

## Prepared CI

cems-ci.yml supports pull requests to main, manual invocation and reuse by CD. It starts LocalDB on windows-2025, restores the real solution, builds/tests Release, retains TRX even on failure, and packages only a successful Release. The package name, manifest and SHA-256 identify the validated commit. Missing LocalDB fails the job; it never substitutes an in-memory provider or skips relational tests.

The package excludes Development settings and rejects obvious database, certificate, backup and credential-like configuration files. This is an additional check, not a complete secret audit. The project still inherits NuGetAudit=false, but the documented restore command and current CI explicitly override it with NuGetAudit=true, all dependencies and low severity. Record feed availability, warnings/advisories and execution date; a clean audit is a point-in-time result. No new lock file or byte-for-byte reproducibility claim is introduced.

## Prepared CD: disabled until separately authorized

Production URL: **PENDING — no deployment has been verified.**

The workflow has no push trigger. A default manual run executes CI only. Deployment additionally requires all of:
1. A separately authorized release from main, the manual deploy input set to true, and repository variable CEMS_DEPLOY_ENABLED=true. Leave it unset/false during this preparation.
2. An existing Production GitHub environment with required reviewers, prevention of self-review, administrator bypass disabled, and exactly one custom branch rule for main. The read-only preflight rejects absent/unreadable protection. GitHub plan/features and token access must be verified; do not bypass a failed gate.
3. Environment-scoped AZURE_CLIENT_ID, AZURE_TENANT_ID and AZURE_SUBSCRIPTION_ID plus AZURE_WEBAPP_NAME. These are configuration names, not values in this repository.
4. Azure OIDC federation matching this repository's actual issued subject for the **Production environment**, with permissions limited to the intended App Service. Adding an environment changes the branch-only subject used in the basic lesson example; do not guess it or replace OIDC with a long-lived client secret.

CD calls CI in the same workflow run, downloads its artifact by output name, verifies the same commit and ZIP digest, waits for Production approval, then authenticates and deploys that ZIP. A failed CI or protection check prevents deployment. The HTTPS catalog check does not replace full authenticated UC-001–008 acceptance.

No Actions run, environment rule, Azure resource, deployment or repository visibility change is performed merely by preparing these local files. Required reviewers need an approved reviewer other than the release initiator.

## Approved Azure prerequisites (Lesson 09 v2.6.0)

Before enabling CD, confirm the instructor-approved subscription, region and no-charge offer in the actual portal. The lesson path is Windows App Service / .NET 10 and Azure SQL; free-tier availability is not guaranteed. Do not accept a paid fallback without separate authorization.

- Configure HTTPS Only and ASPNETCORE_ENVIRONMENT=Production.
- Supply ConnectionStrings__DefaultConnection privately in App Service, using the limited SQL runtime identity, encrypted transport and TrustServerCertificate=False.
- Restrict SQL firewall access to approved migration clients and current App Service outbound addresses.
- Keep SQL runtime, migration authority, Azure deployment identity and CEMS Administrator distinct.
- Review an idempotent script from the existing migrations, confirm target/schema history and recovery, then apply it through the approved migration operator. CI/CD and application startup do not apply production migrations.
- Establish an approved initial CEMS Administrator procedure. Do not enable Development seeding in Production or add an unprotected bootstrap endpoint.
- Verify Data Protection key persistence, cookie/TLS/proxy settings, protected logs and backup/recovery procedures.
- Record deployment URL, source commit, package digest, schema version and authenticated persistence checks after refresh/restart in RTM.MD.

## Evidence, academic attribution and remaining work

The student reported on 10 December 2026 that Professor Bruckman discussed AI tools, including Codex, in person, emphasizing learning and defending the work in the final videos. The student authorized AI-assisted development, review, testing and documentation. This is recorded as the student's report, not an independently verified written professor permission. Codex assistance on F1/D1 covers the roster role guard, HTTP tests, workflows and documentation; the inherited implementation and earlier contributions are preserved. F2 assistance covered SQL coordination, server CreatedAt, administrative pagination and HTTP/SQL tests; R1 covers repository hygiene, SDK selection and documentation. The student must review and be able to explain these changes.

Local evidence is stored outside the repository; RTM.MD and docs/Project1-Traceability.md identify the actual runs and their limits. Remote CI passed for the base candidate in PR #2. The new local hardening is not pushed or remotely validated. The Draft Details/Capstone discrepancy, CD, production acceptance, recovery rehearsals and videos remain pending. There is no claim that the project is fully Accepted.

## Portable evidence and candidate hygiene

`EVIDENCE_ROOT` is a documentation alias for the operator's existing private evidence archive **outside this repository**. Paths such as `EVIDENCE_ROOT/CODEX-FINAL-F2-Evidence-2026-12-10/CODEX-FINAL-F2.trx` are archive-relative references, not files expected in a fresh clone or an automatically configured environment variable. The private R1 evidence index maps the alias to actual files and hashes. Historical evidence remains unchanged; add real CI run links and the approved Production URL only after observing them.

Keep source backups, SQL files, TRX/logs, certificates, private keys and local credential settings out of Git. `.gitignore` preserves the existing code backups on disk while excluding them from the candidate. `appsettings.json` and `appsettings.Development.json` remain legitimate versionable configuration and must contain no real credentials; use user secrets or private local/environment settings for sensitive values.
