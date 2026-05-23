# Tracker Requirements Elicitation

## 360 Painting Windows Application

## Overview

Tracker is a proposed Windows desktop application for 360 Painting. The purpose of the application is to replace day-to-day spreadsheet interaction with a clearer, more readable interface for viewing, editing, validating, calculating, importing, and exporting business workbook data.

The application is expected to be built as a .NET project written primarily in C#. The initial implementation should focus on preserving the existing workbook structure while moving spreadsheet formulas and manual workflows into named, testable application services.

## Primary Goals

1. Replace manual workbook navigation with purpose-built screens for jobs, schedules, estimates, close-rate information, dashboards, and settings.
2. Reduce spreadsheet formula breakage by moving calculations into C# services.
3. Preserve current reporting outputs and the financial logic represented by the existing fields.
4. Improve usability through filters, dashboards, validation, readable editing forms, and import review.
5. Support reliable import from and export to the current workbook format.

## Technology Direction

Recommended platform:

- Windows desktop application
- C# / .NET
- WPF or WinUI 3 for the user interface
- MVVM or similar separation of concerns
- SQLite for an initial single-user local version
- SQL Server or another shared database if simultaneous multi-user use is required

Suggested solution structure:

```text
Tracker.App
    Windows UI, views, controls, and view models

Tracker.Core
    Entities, business rules, calculation services, validation logic, and interfaces

Tracker.Data
    Database context, repositories, migrations, and persistence logic

Tracker.Import
    Excel import/export, workbook mapping, migration validation, and exception reporting

Tracker.Tests
    Formula parity tests, validation tests, import tests, and calculation tests
```

## Core Scope

The initial release should include:

- Workbook import
- Completed jobs view
- Scheduled jobs view
- Estimates view
- Close-rate view
- Dashboard summaries
- Data editing through readable forms or grids
- Formula-backed calculated fields
- Search and filtering
- Export back to Excel/CSV
- Validation and import review
- Backup and restore
- Formula parity testing against historical workbook data

The initial release should not attempt to replace the full CRM, payroll system, accounting system, inventory system, or a complete production scheduling platform unless those are approved as later scope additions.

## Important Data Constraint

The initial implementation should treat the existing workbook sheets and headers as the import/export data contract. The user interface may group, label, and present data more clearly, but the import/export layer should preserve the workbook's existing sheet-level and header-level structure.

This means the app can present fields in sections such as Job Info, Financials, Commission, COGS, and YTD Summary, while still mapping those fields to the original workbook columns.

## Primary Users

### Owner / Manager

Reviews revenue, profit, commissions, close rate, YTD totals, and problem jobs.

### Office / Admin

Enters and updates jobs, scheduled dates, paid status, certificate status, customer names, notes, and actual costs.

### Sales / Estimator

Reviews estimates, job statuses, won/new/proposed/declined counts, close rate, and sales commissions.

### Production / Crew Management

Reviews scheduled and completed job information, job amounts, labor/material performance, and production commission outcomes.

## Functional Requirements Summary

### FR-01: Workbook Import

The system shall import the business workbook and recognize the worksheets and columns as-is.

### FR-02: Completed Jobs View

The system shall provide a readable interface for completed job records using the existing completed-job data fields.

### FR-03: Scheduled Jobs View

The system shall provide a readable interface for scheduled job records using the existing scheduled-job data fields.

### FR-04: Estimates View

The system shall provide a readable interface for estimate records using the existing estimate data fields.

### FR-05: Close Rate View

The system shall display close-rate information and related summaries.

### FR-06: Data Editing

Authorized users shall be able to edit existing data fields without directly editing spreadsheet cells.

### FR-07: Calculated Fields

The system shall calculate values currently handled by spreadsheet formulas while retaining the same output fields.

### FR-08: Filtering and Search

The system shall support filtering by date/month, customer name, paid status, certificate status, job status, self-generated lead status, and relevant financial values where available.

### FR-09: Dashboards

The system shall provide dashboard summaries derived from existing fields without requiring manual spreadsheet navigation.

### FR-10: Export

The system shall export data to Excel/CSV using the same workbook-oriented structure unless a separate export format is approved.

### FR-11: Validation

The system shall validate common input errors such as invalid dates, negative job amounts, invalid percentages, blank customer names, and inconsistent status values.

### FR-12: Import Review

The system shall flag rows that cannot be imported cleanly and identify the worksheet, row number, column, value, and issue.

### FR-13: Formula Parity

The system shall provide a way to compare application-calculated values against imported spreadsheet values during migration testing.

### FR-14: Read-Only Historical Preservation

The system shall allow imported historical rows to be locked or marked read-only if 360 Painting chooses to preserve historical records.

### FR-15: Backup and Restore

The system shall support backup and restore of the application database and source import files.

## Proposed Screens

### Dashboard

Shows current month, scheduled work, completed work, YTD totals, commission summaries, and close-rate summaries.

### Completed Jobs

Allows review and editing of completed job records, job financials, paid/certificate status, commissions, margins, and related summaries.

### Scheduled Jobs

Allows review and editing of upcoming work, projected costs, projected commissions, projected margins, and scheduled month totals.

### Estimates

Allows review and filtering of customer, lead, estimate, job status, and job total data.

### Close Rate

Shows close-rate figures and related sales summaries.

### Settings

Allows configuration of application assumptions, rates, calculation settings, import mappings, and export behavior.

## Business Rule Areas

The spreadsheet formulas and manually entered values should be converted into named C# business rules. At minimum, implementation should investigate and test these areas:

1. Month and period totals
2. Labor calculations
3. Material calculations
4. COGS calculations
5. Royalty and fee calculations
6. Marketing calculations
7. Overhead calculations
8. Operating profit calculations
9. Production and sales commissions
10. Weekly/monthly commission summaries
11. Year-to-date summaries
12. Close-rate summaries

Suggested services:

- `WorkbookImportService`
- `JobProfitCalculator`
- `CommissionCalculator`
- `CloseRateCalculator`
- `ExportService`
- `ValidationService`

## Data Quality and Validation

The application should:

- Preserve exact imported values until recalculation or cleanup is approved.
- Flag blank or malformed required business fields such as dates, customer names, job amounts, and statuses.
- Retain source worksheet name and source row number internally during import review.
- Detect likely duplicate customers or jobs using available existing fields.
- Prevent accidental deletion by supporting archive or soft-delete behavior in the app database.
- Warn before saving invalid or suspicious financial values.

## Migration and Testing Requirements

1. Import each worksheet separately and preserve exact sheet and header mapping.
2. Create a column-mapping file or code table using the existing header names.
3. Run formula parity tests comparing selected workbook rows to application-calculated results.
4. Produce an import exception report listing worksheet, row, column, current value, problem, and suggested action.
5. Verify that exporting data from the app can recreate a workbook with the expected sheet/header structure.
6. Perform user acceptance testing with real completed jobs, scheduled jobs, and estimate rows before retiring the spreadsheet workflow.

## Acceptance Criteria

The initial application should be considered acceptable when:

- Workbook data imports without requiring manual header cleanup.
- Completed job records can be displayed, searched, filtered, edited, validated, and exported.
- Scheduled job records can be displayed, searched, filtered, edited, validated, and exported.
- Estimate records can be displayed, searched, filtered, edited where appropriate, validated, and exported.
- Close-rate information can be displayed in a readable form.
- Dashboard values are derived from imported data and application calculations.
- Calculated outputs match the workbook for a representative sample of rows or produce documented variances requiring business approval.
- Users can search and filter records without manually editing formulas.
- The application warns about common invalid values before saving.
- Backup and restore behavior has been tested.

## Open Questions

The following questions should be resolved during discovery or early implementation:

1. Are all workbook sheets active, or are some backup/scratch sheets?
2. Should historical completed jobs be editable after migration?
3. Which formulas should be considered authoritative if formula versions differ between rows?
4. Should commissions be calculated when a job is completed, when it is paid, or when payroll is processed?
5. Which users need access to financial fields, commission fields, and YTD totals?
6. Should scheduled jobs and completed jobs remain separate screens, or should the app also offer a unified job lifecycle view?
7. Should imported records remain exactly as-is until a user approves recalculation?
8. What export formats are required for sharing with third parties?
