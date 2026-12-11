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
dotnet restore .\CampusEvents.slnx
dotnet build .\CampusEvents.slnx -c Release --no-restore
dotnet test .\CampusEvents.slnx -c Release --no-build --no-restore --logger "trx;LogFileName=CemsLocal.trx" --results-directory "<existing evidence folder outside the repository>"
~~~

The last F2 **local** Release verification on 10 December 2026 discovered and executed **166 tests: 166 PASS, 0 FAIL, 0 SKIP**. It preserved the 70 L01-L04/F1 tests and added 96 F2 cases. Tests use real Identity, cookies, antiforgery and isolated SQL; they check persisted rows from fresh contexts, including controlled concurrency scenarios. This result does not prove that GitHub Actions or Production passed. R1 repeated the local Release verification on 10 December 2026 with SDK 10.0.405: **166/166 PASS, 0 FAIL, 0 SKIP**, restore/build/test exit 0 and build with no warnings or errors. All F2 test names remain present. Consult RTM.MD for the historical and R1 evidence.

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

The package excludes Development settings and rejects obvious database, certificate, backup and credential-like configuration files. This is an additional check, not a complete secret audit. NuGetAudit=false is inherited, so a successful restore/build is not a dependency-vulnerability clearance. A separate vulnerability assessment remains pending. R1 changes no NuGet package versions or audit settings; no lock files or byte-for-byte reproducible package claim are introduced.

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

Local evidence is stored outside the repository; RTM.MD identifies the real runs and limits. CI/CD remain unexecuted remotely. F2 supplied local business-rule and administrative-pagination evidence. The Draft Details/Capstone discrepancy, remote CI/CD, production acceptance and videos remain pending. There is no claim that the project is fully Accepted.

## Portable evidence and candidate hygiene

`EVIDENCE_ROOT` is a documentation alias for the operator's existing private evidence archive **outside this repository**. Paths such as `EVIDENCE_ROOT/CODEX-FINAL-F2-Evidence-2026-12-10/CODEX-FINAL-F2.trx` are archive-relative references, not files expected in a fresh clone or an automatically configured environment variable. The private R1 evidence index maps the alias to actual files and hashes. Historical evidence remains unchanged; add real CI run links and the approved Production URL only after observing them.

Keep source backups, SQL files, TRX/logs, certificates, private keys and local credential settings out of Git. `.gitignore` preserves the existing code backups on disk while excluding them from the candidate. `appsettings.json` and `appsettings.Development.json` remain legitimate versionable configuration and must contain no real credentials; use user secrets or private local/environment settings for sensitive values.
