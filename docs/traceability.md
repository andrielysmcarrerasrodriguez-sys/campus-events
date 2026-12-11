
# CEMS — Requirements Traceability

## Lesson 02 — Relational Data and the Public Event Catalog

Date: November 20, 2026

Environment: Windows, .NET 10, SQL Server LocalDB

### Verification Evidence

- Application build: PASSED
- Automated SQL Server tests: 2 passed, 0 failed, 0 skipped
- Public Events catalog: VERIFIED
- Published upcoming Events in chronological order: VERIFIED
- Published Event Details: VERIFIED
- Missing Event HTML page: VERIFIED
- Missing Event HTTP status: 404 Not Found
- HTML response type: text/html
- Browser viewport: 375 px, readable
- Keyboard navigation: VERIFIED
- Persistence after application restart: VERIFIED
- Database tables and InitialCemsCatalog migration: PRESENT
- Applied database constraints: NOT FULLY INSPECTED

### Requirements Traceability Matrix

| Requirement / Reference | Implementation / Artifact | Verification / Evidence | Status | Notes |
| --- | --- | --- | --- | --- |
| UC-001 | EventsController.Index, Details, Razor Views | Catalog and Details verified in browser | PARTIAL | Remaining acceptance requirements extend beyond this lesson. |
| FR-SRH-001 / BR-EVT-005 | EventsController.Index, Views/Events/Index.cshtml | SQL Server test passed; Published upcoming Events displayed | VERIFIED | Public eligibility filtering confirmed. |
| FR-SRH-002 | EventsController.Index | Automated chronological-order test passed | VERIFIED | Ordering includes Event ID as tie-breaker. |
| FR-SRH-003 | EventsController.Details, Views/Events/Details.cshtml | Published Details displayed; missing/Draft 404 test passed | VERIFIED | HTML error page and HTTP 404 confirmed. |
| FR-SRH-004 | Views/Events/Details.cshtml | Title, description, Category, location, schedule, Organizer and capacity displayed | PARTIAL | Full SRS acceptance remains broader than this lesson. |
| FR-SRH-008 | EventsController.Details | Cancelled direct-link behavior not separately verified | DEFERRED | Requires its own acceptance verification. |
| BR-EVT-001 / BR-EVT-003 / BR-EVT-004 | ApplicationDbContext, InitialCemsCatalog migration | Migration exists; applied constraints not fully inspected | IMPLEMENTED—UNVERIFIED | Database constraints require confirmation. |
| BR-CAT-001 | Category relational mapping | Case-insensitive uniqueness not verified here | DEFERRED | Addressed in later lessons. |
| BR-CAT-002 | Event–Category relationship | Restrict behavior configured; rejected-delete test not performed | IMPLEMENTED—UNVERIFIED | Applied foreign-key behavior not separately verified. |
| NFR-SEC-004–005 / NFR-ACC-002–003 / NFR-COM-002 | Configuration, Events Views, CSS | HTML error page, keyboard navigation and mobile layout checked | PARTIAL | Broader security and accessibility checks remain. |
| NFR-PER-001–002 | EventsController.Index | SQL filtering and ordering observed in EF Core logs | PARTIAL | Full performance acceptance not established. |
| AC-001 / AC-005 / AC-008–011 / AC-013 | MVC, relational models, migrations, tests | Build, SQL Server tests, browser and persistence checks | PARTIAL | Remaining acceptance checks belong to the wider project. |

### Test Execution Summary

Automated tests:

1. Index_ReturnsPublishedUpcomingEventsInChronologicalOrder — PASSED
2. Details_DraftOrMissing_ReturnsEventNotFoundWith404 — PASSED

Total: 2
Passed: 2
Failed: 0
Skipped: 0

The automated tests use isolated SQL Server databases and the application's EF Core migrations.

### Manual Verification Summary

The public catalog displayed Library Research Night followed by Career Networking Lunch.

The Published Event Details page displayed the expected Event information.

The missing Event page displayed "Event Not Found" and returned HTTP 404 with an HTML response.

Both Published Events remained visible after restarting the application, with no visible duplicates.

The interface was checked at a 375-pixel viewport, and keyboard navigation worked correctly.

Verification statuses distinguish confirmed results from requirements that have not yet been fully tested.
