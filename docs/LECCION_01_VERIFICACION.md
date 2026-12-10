
# Lesson 01 — Verification and Validation

Project: Campus Events Management System (CEMS)

Date: November 20, 2026

## Automated Verification

- Solution: CampusEvents.slnx
- Framework: .NET 10
- Testing framework: xUnit
- Test: Index_ReturnsViewWithExpectedEventTitle
- Total tests: 1
- Passed: 1
- Failed: 0
- Skipped: 0
- Result: PASSED

## Manual Verification

| Test | Result |
| --- | --- |
| Home page loads correctly | PASSED |
| Privacy page loads correctly | PASSED |
| Events catalog loads correctly | PASSED |
| Shared navigation displays correctly | PASSED |
| CSS stylesheet loads correctly | PASSED |
| EventsController logs the request | PASSED |
| GET /Events returns HTTP 200 | PASSED |
| Response Content-Type is text/html | PASSED |
| Keyboard navigation works | PASSED |
| Mobile layout at 375px | PASSED |
| Invalid action returns HTTP 404 | PASSED |

## Notes

The Events page uses the database-backed catalog implemented in later lessons instead of the temporary preview from Lesson 01.

The automated test was adapted to verify the current EventsController behavior while preserving the expected Student Research Showcase title in test data.


## SRS Requirements Traceability Matrix

| SRS Reference | Implementation | Verification Evidence | Status |
| --- | --- | --- | --- |
| SRS 3.1-3.2 | ASP.NET Core MVC, .NET 10, Razor Views, custom CSS, xUnit and Git | Successful build, 1 automated test passed, manual interface verification | PARTIAL |
| SRS 9.2 | GET /Events, EventsController, Razor View and HTML response | HTTP 200 OK, GET request, text/html response | VERIFIED |

## Traceability Notes

SRS 3.1-3.2 remains PARTIAL because the test project, solution file and verification documentation are currently outside the original Git repository.

SRS 9.2 is VERIFIED because the Events page successfully responds to browser requests with server-rendered HTML.

The current application preserves the database-backed Events catalog developed in subsequent lessons.

## Final Verification Summary

- Application build: PASSED
- Automated tests: PASSED
- HTTP response verification: PASSED
- Keyboard accessibility: PASSED
- Responsive mobile layout: PASSED
- Invalid route HTTP 404: PASSED
- Git commit: COMPLETED LOCALLY
- GitHub synchronization: PENDING
- Repository organization: PENDING
