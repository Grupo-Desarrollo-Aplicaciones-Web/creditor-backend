# AV2 backend traceability

Initial review: 2 November 2026. The status of backend verification and Vue integration was updated on 9 November 2026.

## Inspected sources

- Course statement: `C:/Users/migue/Downloads/upc-pre-202620-1asi0730-final_project-statement-abet_v1.pdf` (43 pages; SHA-256 `41C39DD51DCD3FA2A17A7DE0D0B672BBAA5885AE3FA7467076269606B75CD320`). Pages 2, 14, 18-20, 29-30 and 32-33 cover architecture/integration, technical stories, DDD, technologies, i18n and AV2 delivery.
- Full syllabus: `C:/Users/migue/Downloads/upc-pre-202620-1asi0730-syllabus_v1 (1).pdf` (SHA-256 `CCD1CFE855470DA63FCE1BD72712BB581F42DA3929A8FEAD86CAE0BB1DC7B345`). Unit 3, weeks 9-12 (pp. 6-8), covers REST/.NET, EF Core, Fluent API, transactions, queries, business layer, validation/errors, i18n, documentation, deployment and security. These are mapped to the backend evidence below.
- Related chat: **Ayuda Curso Aplicaciones Web**, thread `01a08b69-92bb-7f60-81dd-b0ee255685eb`. The recent AV2 review/backend work and older source-attachment history were read with pagination. The user-provided project source is the same final-project statement above. The partial-exam museum/coin rubric and unrelated Aula Match/Open Source documents are not used as AV2 criteria.
- Product report: sibling `upc-project-report/docs/03-requirements-specification.md`, including US-004-009, R-01-10 and TS-001-003; `docs/04-product-design.md`, sections 4.6-4.8; database design and implementation chapter.
- Expanded financial product sources: sibling `creditor-web-app/docs/FINANCIAL_DEMO.md`, `src/finance/domain.js`, `src/finance/seed.js`, `tests/unit/finance.test.js`. The user's continued request authorizes the new Treasury vertical for manual accounts, movements and economic-owner/project attribution. These sources supply product behavior, not additional course scoring criteria. See [Treasury contract and limits](treasury-api.md).
- Existing backend: local `develop` at `97adac7`, initially clean, with no remote configured. Baseline verification rerun: 86 tests passed. Existing implementation was preserved and extended; no historical commit is claimed as work performed in this task.

The located project PDF is the course statement. No separate AV2 scoring sheet was identified in the inspected report, related chat attachment history or relevant downloaded filenames. This matrix does not invent scores or represent an academic evaluation. The syllabus bibliography references .NET 10 books, but its topics and the project statement do not mandate an SDK major version; the existing .NET 8 repository/installed SDK is retained. The syllabus has a generic Java reference in its methodology section, inconsistent with its C# introduction/unit and the explicit ASP.NET Core requirement; this implementation follows the project statement and the user's current .NET request.

## Course requirements

| Verifiable requirement | Local evidence | Status and limit |
| --- | --- | --- |
| Internal REST API (p. 2), ASP.NET Core/C#/EF Core (p. 29) | Four application layers and a separate MySQL migrations project in `src`, controllers under `/api/v1`, EF mappings and migrations. | Implemented locally. |
| PostgreSQL or MySQL (p. 29) | MySQL 8.4 target provider, independent migrations and idempotent SQL; historical PostgreSQL chain retained. | Live migration suite passed on PostgreSQL 16 with synthetic records. See [PostgreSQL verification](postgres-migration-tests.md). |
| OpenAPI via Swagger (p. 29) | `/swagger/v1/swagger.json`, `/scalar/v1`, financial request limits/examples and documented error responses. | Implemented; tested against the running HTTP test host. |
| DDD boundaries, aggregates, commands/queries (pp. 18-20) | [Architecture and decisions](architecture.md), rich Purchase aggregate, Money, repository/query ports, application orchestration. | Executable core model and local diagrams. Team EventStorming/session evidence is still a separate requirement. |
| English default and Spanish service messages (p. 29) | `Accept-Language: en-US` / `es-419`, localized Problem Details/field details. | Implemented and tested; machine codes/property names remain stable. Swagger documentation defaults to English. |
| External third-party service (p. 2) | Existing BCRPData adapter, attribution/date metadata, cache, timeout and failure handling. | Backend adapter and controlled-provider tests retained. No new live-provider verification is claimed. |
| GitFlow, Conventional Commits, SemVer/GitHub (p. 30) | Existing repository workflow and `CONTRIBUTING.md`. | Feature commits are integrated into local develop. Team review and publication remain pending. |
| First deployed Web Services; updated frontend/landing (p. 32) | Local run instructions and verification. | Deployment remains pending. |
| Integrated web app (p. 2) | Vue consumes the HTTP contracts for Identity, Accounts Payable and Treasury. | Verified locally with browser tests against ASP.NET Core and PostgreSQL. |
| Report, keynote, performance report, ZIP, videos and interviews (pp. 32-33) | This technical traceability/verification can support the next report update. | Not fabricated or marked complete. These require real team material, recordings, review and publication. |

## Product stories and rules

| Source | Implementation | Evidence |
| --- | --- | --- |
| US-004 | Purchase list/detail and new `GET /api/v1/purchases/summary`, with separate PEN/USD totals and upcoming/overdue balances. | `ObligationSummaryTests`, existing filters/pagination tests. |
| US-005 / TS-001 | Supplier and purchase endpoints, server-derived business, reference uniqueness. | Purchase validation, tenant isolation, role and contract tests. |
| US-006-007 / TS-002 | Atomic payment/history, derived balance and concurrency version. | Payment/persistence/concurrency integration tests; direct domain invariant tests. |
| US-008 | Vue sends identical filters for list, summary and CSV. | CSV filter/escaping and connected browser tests. |
| US-009 | Loan/LoanInstallment persistence, registration, listing and monthly schedule detail. | Loan API/domain validation, roles/tenant isolation, restart and migration tests. |
| Expanded financial request | Manual accounts, parties, projects, recorded inflows/outflows, append-only allocations, economic-owner positions and project summaries. | Pure Treasury domain tests, HTTP tenant/role/relationship tests, replay/restart tests and deterministic stale-writer rollback tests. |
| TS-003 | Actual OpenAPI schemas, examples, routes, request limits and HTTP errors. | `ApiContractTests`, including contract/error coverage. |
| R-01 | Scoped supplier lookup and composite business foreign keys. | Tenant-isolation tests. |
| R-02 | 0.01-9,999,999.99, at most two decimals. Previously the backend permitted 999,999,999,999.99; the November increment aligns it to the report. | Money/domain/HTTP boundary tests; new PostgreSQL check migration. |
| R-03 | Only PEN/USD; no conversion or total mixing. | Money, payment currency and summary tests. |
| R-04 | Trimmed reference 2-80, case-insensitive uniqueness per supplier; description 3-200. | Domain constructor, unique index, duplicate-reference tests. |
| R-05 | Purchase date 2000-01-01 through today's business date; due date between purchase date and 2100-12-31. | Domain and HTTP date-bound tests; static database checks. |
| R-06 | Existing private PDF/PNG/JPEG receipt/voucher storage, authenticated access, 2 MiB maximum. | Private-attachment tests. Report's '2 MB' is retained as the existing 2 MiB binary limit (2,097,152 bytes), explicitly stated in API documentation. |
| R-07-09 | Purchase-owned positive payment, same business/currency, date/note constraints, no overpayment, amount minus recorded payments. | Domain and complete HTTP integration scenarios. |
| R-10 | Failed operations return errors and roll back rather than reporting success. | HTTP rejection/concurrency tests. Preserving input/focus is a frontend responsibility and was not modified here. |

## Unresolved product decisions and scope

US-009 now records explicitly agreed monthly installment amounts and derives due dates. Annual rate is descriptive: no inferred amortization formula, fees, installment payments or automatic disbursement is implemented.

The expanded report/backlog still needs synchronization with the user's newer financial scope. Accounts, movements, parties, projects and third-party fund attribution are now implemented from the explicit request and inspected demo rules. Transfers, reconciliation, invoices, installment payments, promises and automatic linking to existing payable payments remain outside this vertical. A successful Treasury build does not establish that every frontend command is backed by an endpoint.

Existing role policy (Owner/FinanceAdmin write, Viewer read, owner-managed members), seven-day `dueSoon`, 10,000-row CSV limit and private-document policy are retained implementation conventions. They do not claim interview validation or regulatory compliance.

See [verification](local-verification.md) for executed checks and [architecture](architecture.md) for migration/data-preservation limits. No frontend integration, release or deployment is implied by a successful build.
