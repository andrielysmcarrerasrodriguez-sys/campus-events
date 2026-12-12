CEMS Lesson 3 — Working Traceability Evidence
Date: 2026-11-21
Project: Campus Events Management System (.NET 10 / ASP.NET Core MVC / EF Core / SQL Server LocalDB)
Git branch: lesson-03
Environment: Windows; local Development environment. Manual pagination used private disposable database CampusEventsLesson03Practice.
Commit reference: PENDING — fill in the SHA after committing.
Requirement / Reference	Implementation / Artifact	Verification / Evidence	Status	Notes
UC-001	EventsController.Index; retained Details View	Browser displayed catalog and published Event Details; combined filters and clearing tested	VERIFIED FOR LESSON SLICE	Broader application acceptance is outside this slice
FR-SRH-001–002	EventsController.Index	SQL Server-backed test suite passed; published upcoming records shown in chronological order	VERIFIED FOR LESSON SLICE	17 passing tests in the current solution; retain baseline behavior
FR-SRH-003	Details action and View	Published Event Details and missing Event response were checked in browser in earlier verification	VERIFIED FOR LESSON SLICE	Missing event returned HTML HTTP 404
FR-SRH-004 / FR-SRH-008	Retained Details behavior	Not fully reverified in this lesson	PARTIAL	Do not infer broader Details acceptance
FR-SRH-005–006	Index search and Category query, GET form	Library + Academic returned one matching event; Library + Career returned no matches; selected size retained	VERIFIED FOR LESSON SLICE	Browser observations
FR-SRH-007	Empty-state View	No published upcoming events match your current criteria. displayed	VERIFIED FOR LESSON SLICE	HTTP response for this particular empty-state interaction was not separately captured
FR-SRH-009	Count, page-size selection, bounded paging and page links	Sizes 10/25/50 showed expected selector; with temporary 52 practice events and two seeds, page 1/6 had Next/Last, middle page had all four links, page 6/6 had First/Previous	VERIFIED FOR LESSON SLICE	Multiple-page checks observed for size 10; user reported completion of size 25/50 page checks
SRS §11	Input normalization and malformed page-size handling	page=0, page=-3, page=999, page=abc displayed page 1/1; pageSize=abc returned HTML HTTP 400 with Invalid Page Size	VERIFIED FOR LESSON SLICE	Other malformed sizes beyond abc not individually observed in browser
NFR-PER-002	SQL bounded retrieval	Implementation and automated checks use SQL Server; no independent timing benchmark performed	PARTIAL	Do not claim performance measurements
NFR-ACC-001–003 / NFR-COM-002	Razor Views and responsive CSS	Error page examined at a 375-pixel viewport; keyboard navigation previously tested	PARTIAL	Full accessibility evaluation not performed
AC-001 / AC-010	Catalog acceptance and verification	Build succeeded, 17 tests passed, manual catalog and pagination checks completed	PARTIAL	Full-system acceptance remains outside the lesson slice


Automated test execution
- Command: dotnet test CampusEvents/CampusEvents.slnx
- Observed test run: 17 total, 17 passed, 0 failed, 0 skipped; test duration approximately 49.7 seconds.
- Observed build: successful (reported by the same terminal run).
- Fixture: tests/CampusEvents.Tests/IsolatedSqlServerDatabase.cs in the inner project; SQL Server LocalDB.
- Note: Red error indicators in the editor concern a separate outer tests/CampusEvents.Tests project; the inner project and solution were tested successfully. Do not count outer editor diagnostics as successful builds of that separate project.
Temporary pagination dataset and cleanup
- Database: CampusEventsLesson03Practice (private Development practice database, separate from normal database).
- Dataset: 52 Pagination Practice Workshop events plus two initial eligible events; 54 expected results when all are future and published.
- Manual evidence: 6 pages at size 10; first/middle/last navigation states checked in the browser. Page-size 25 and 50 cases were reported completed.
- Cleanup evidence: application terminal printed Limpieza completada: se eliminaron los 52 eventos temporales. after SaveChangesAsync.
- After cleanup: production-like Program.cs restored; search for Pagination Practice Workshop|Limpieza completada in Program.cs returned no matches; solution build succeeded.
Repository checkpoint
- Working branch: lesson-03.
- Required commit: Lesson 03: Implemented and Verified.
- Commit SHA: PENDING until git commit completes.
- Scope: stage lesson-03 source, test project, and this traceability record. Do not stage Program.cs.leccion03.bak, EventsControllerTests.cs.bak, or unrelated Lesson 01 documentation.
Evidence policy: Report only observed results. Preserve remaining partial requirements as partial rather than claiming full-system verification.