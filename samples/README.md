# Samples

Excerpts from the full, private Lintel solution. They show how a few of the harder parts are written. They are **not** a buildable project: they reference domain types, services, and test fixtures that are not included in this repository.

| File | What it shows |
| --- | --- |
| `tenancy/TenantGuard.cs` | Fail-closed EF Core query filter, plus a write guard that rejects rows for another tenant |
| `billing/WebhookSignatureVerifier.cs` | Standard Webhooks and legacy HMAC verification, timestamp tolerance, constant-time compare |
| `billing/BillingApplier.cs` | The single writer of plan and subscription state, idempotent per webhook id |
| `tests/TenantIsolationTest.cs` | Integration test against real PostgreSQL proving tenants cannot see or write each other's rows |
| `tests/WebhookSignatureVerifierTests.cs` | Unit tests for accept, tamper, expiry, and missing-header cases (throwaway fixture secret) |

Reading order: `TenantGuard.cs`, then `TenantIsolationTest.cs`, then the two billing files.
