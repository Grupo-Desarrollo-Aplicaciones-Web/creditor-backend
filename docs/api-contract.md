# API contracts

Base URL for local development: `http://localhost:5188`. Full schemas and response resources are available at `/swagger/v1/swagger.json`; the interactive UI is `/swagger`.

For the new manual accounts, movements, economic-owner allocations and projects, see [Treasury API](treasury-api.md), under `/api/v1/treasury`. Existing purchase payments do not automatically create Treasury cash entries.

## Authentication and membership

| Method | Route | Access | Result |
| --- | --- | --- | --- |
| POST | `/api/v1/auth/register` | Public, rate-limited | 201, new business owner and bearer token. |
| POST | `/api/v1/auth/login` | Public, rate-limited | 200, bearer token; invalid credentials return 401. |
| GET | `/api/v1/auth/me` | Authenticated | Current account, business and role. |
| POST | `/api/v1/users` | Owner | 201, FinanceAdmin or Viewer in the owner's business. |

Registration body: `businessName`, `name`, `email`, `password`. Login body: `email`, `password`. Member creation body: `name`, `email`, `password`, `role`. The public registration endpoint always creates an Owner of a new business. It does not accept an existing business or a client-selected role.

Auth responses contain `accessToken`, `expiresAt`, and `user` with `id`, `businessId`, `name`, `email`, `role`. Pass `Authorization: Bearer <accessToken>` to protected endpoints. Tokens validate issuer, audience, signature, algorithm and expiry. No refresh endpoint is implemented; authenticate again after expiry.

## Suppliers, purchases and payments

| Method | Route | Access |
| --- | --- | --- |
| GET / POST | `/api/v1/suppliers` | Read: members. Create: Owner/FinanceAdmin. |
| GET | `/api/v1/suppliers/{id}` | Members of the same business. |
| GET / POST | `/api/v1/purchases` | Read: members. Create: Owner/FinanceAdmin. |
| GET | `/api/v1/purchases/{id}` | Members of the same business. |
| GET | `/api/v1/purchases/summary` | Members of the same business; separate PEN/USD summaries. |
| GET | `/api/v1/purchases/export` | Members of the same business; CSV. |
| GET / POST | `/api/v1/purchases/{purchaseId}/payments` | Read: members. Create: Owner/FinanceAdmin. |
| GET | `/api/v1/purchases/{purchaseId}/payments/{id}` | Members of the same business. |

Supplier creation: `name`, optional `email`, `taxId`, `phone`.

Purchase creation example, using the actual supplier ID returned by the API:

```json
{
  "supplierId": "00000000-0000-0000-0000-000000000001",
  "reference": "F001-0042",
  "description": "Wholesale inventory",
  "currency": "PEN",
  "amount": 100.00,
  "purchasedOn": "2026-10-01",
  "dueOn": "2026-11-01"
}
```

Payment creation: `amount`, `paidOn`, optional `note` and optional `currency`. The payment inherits the purchase currency; a supplied currency must match. Dates use ISO `YYYY-MM-DD`; JSON amounts are decimal major currency units, not cents. Monetary values must be between `0.01` and `9999999.99`, with at most two decimals. Purchase dates must be between `2000-01-01` and today's business date; due dates cannot precede the purchase or exceed `2100-12-31`; payment dates must fall between purchase date and today.

Purchase resources contain `id`, `organizationId`, `supplierId`, `reference`, `description`, `currency`, `amount`, `paidAmount`, `balance`, `purchasedOn`, `dueOn`, `status`, `createdAt`. Payment resources contain `id`, `organizationId`, `purchaseId`, `amount`, `currency`, `paidOn`, `note`, `createdAt`. `organizationId` is the response representation of the authenticated business ID, never an authorization input.

Lists return `{ items, page, pageSize, totalCount }`. Pagination is 1-based, with `pageSize` 1-100. Supplier search uses `query`. Purchase list/export filters: `query`, `supplierId`, `currency`, `status`, `dueFrom`, `dueTo`. Status values are `pending`, `dueSoon`, `overdue`, `settled`; a remaining balance of zero is settled, otherwise a past due date is overdue, a due date within seven days is dueSoon, and other purchases are pending. Different currencies are never silently summed or converted.

The purchase reference is unique within its business and supplier after trimming and case normalization. Duplicate references return 409. Overpayments and invalid payment fields return 422. A concurrent aggregate update returns 409; clients should reload before retrying. Resources from other businesses are reported as 404.

The CSV export applies the same business filters, uses invariant decimal formatting and neutralizes formula-leading text. At most 10,000 matching rows are exported. The exact-decimal status filter is currently evaluated in memory over the already business-scoped candidates, which is a scaling limit for larger datasets.

### Obligation summary

`GET /api/v1/purchases/summary` accepts the same search, supplier, currency, status and due-date filters as the list. It summarizes **all matching purchases**, independently of the requested list page. `page` and `pageSize` are validated if supplied but do not limit summary totals. Invalid filters return 400; missing authentication returns 401. An inaccessible supplier filter produces an empty scoped result, revealing no other business's data.

The response contains `asOfDate` (the business date used to determine status) and a `currencies` array in PEN/USD order. Both entries are returned, using zero for a currency with no matching records. There is no combined monetary total. Each entry has `currency`, `purchaseCount`, `outstandingCount`, `totalAmount`, `paidAmount`, `outstandingBalance`, `overdueBalance` and `dueSoonBalance`. Settled purchases contribute to total/paid amounts and purchase count, but not outstanding count or balances. With a status filter, only that status contributes to every field.

For a single overdue PEN purchase of 100.00 with a recorded payment of 30.00:

```json
{
  "asOfDate": "2026-11-02",
  "currencies": [
    { "currency": "PEN", "purchaseCount": 1, "outstandingCount": 1,
      "totalAmount": 100.00, "paidAmount": 30.00, "outstandingBalance": 70.00,
      "overdueBalance": 70.00, "dueSoonBalance": 0.00 },
    { "currency": "USD", "purchaseCount": 0, "outstandingCount": 0,
      "totalAmount": 0.00, "paidAmount": 0.00, "outstandingBalance": 0.00,
      "overdueBalance": 0.00, "dueSoonBalance": 0.00 }
  ]
}
```

The summary shares the status filter's current in-memory aggregate/scaling limit. It is a read-only obligation view; it is not a cash-account balance, transfer ledger or bank reconciliation.

## Private receipts and vouchers

| Method | Route | Result |
| --- | --- | --- |
| POST / GET | `/api/v1/purchases/{purchaseId}/receipt` | Upload / download one purchase receipt. |
| POST / GET | `/api/v1/purchases/{purchaseId}/payments/{paymentId}/voucher` | Upload / download one payment voucher. |

Uploads use `multipart/form-data` with the field `file`. Allowed formats: PDF, PNG, JPEG. Maximum file size: 2 MiB; request body limit: 3 MiB. Extension, declared MIME and signature must agree. Server-generated blob names are private, and uploaded names cannot select a disk path. POST is limited to Owner/FinanceAdmin; members can download files belonging to their own business. Duplicate uploads return 409 and preserve the existing document. Replacements are not implemented.

POST returns metadata and a protected download path, never an absolute filesystem path. GET returns `Content-Disposition: attachment` and `Cache-Control: no-store`. Both the purchase and payment are checked before voucher access. No `receiptUrl` or arbitrary remote URL is accepted.

## External service

`GET /api/v1/exchange-rates?baseCurrency=USD&targetCurrency=PEN` requires authentication. `/api/v1/exchange-rates/reference` is an alias. The response includes rate, base/target currency, observation date, retrieval time, source and attribution. The PEN/USD value is explicitly a reciprocal reference of the SBS USD/PEN sell rate, not an independently published buy rate. Historical purchases and payments are unaffected. See [provider details](external-service.md).

## Errors, language and health

Errors use `application/problem+json` with `status`, `title`, `detail`, `instance`, stable `code`, `traceId`, and optional `errors` keyed by field. English is the default. `Accept-Language: es-419` requests Spanish human-readable messages; field names and machine codes do not change. Internal exception details are never returned to clients.

`GET /health/live` indicates process liveness. `GET /health/ready` also verifies database access, a business-table query and pending PostgreSQL migrations. Public health endpoints do not disclose connection strings.
