# Lintel

**A multi-tenant SaaS starter for ASP.NET Core: workspaces, roles, plan limits, billing hooks, and a platform desk, in English and Arabic (RTL).**

> **About this repository.** This is the *showcase* of Lintel: architecture notes, screenshots, and a few selected code excerpts. The full solution is a commercial source product and is kept in a separate private repository. See [What is in this repo](#what-is-in-this-repo).

|  |  |
| --- | --- |
| **Stack** | C#, ASP.NET Core and Blazor on .NET 10, PostgreSQL 17, EF Core, ASP.NET Identity |
| **Status** | Version 0.1.2 of the full product. This repository: portfolio showcase |
| **Live demo** | Not published yet |
| **Author** | Alaa Daoud, [alaa.cs.94@gmail.com](mailto:alaa.cs.94@gmail.com), [LinkedIn](https://www.linkedin.com/in/aodaoud/) |

![Lintel landing page](docs/screenshots/01-landing.png)

## The problem

Every B2B SaaS needs the same plumbing before the first real feature: sign-up and sign-in, organizations with invited members, roles, plan limits, a way to charge money, and an operator view. Doing it quickly is easy. Doing it so that **one customer can never see another customer's data** is the part that goes wrong.

Lintel is a small, readable implementation of that plumbing. The running sample is a client-workspace product: organizations, members, projects, and plans. The tenant boundary is enforced in two places (reads and writes) and proven by tests against a real database.

## What the full product includes

- **Identity:** registration, email confirmation, login, password reset, lockout, and a seeded platform admin role
- **Organizations:** workspaces at `/w/{slug}`, email invites, and per-workspace Owner, Admin, and Member roles
- **Fail-closed tenancy:** an EF Core query filter plus a write guard, so a missing tenant means *no rows*, not all rows
- **Plans that mean something:** Free, Pro, and Team caps on members and projects, checked before the action
- **Billing:** an `IBillingProvider` abstraction with a fake provider (no merchant account needed) and a Polar.sh checkout with signature-verified webhooks
- **Idempotent billing events:** one writer for plan state, with a processed-webhook ledger
- **Platform desk:** workspaces, people, and subscriptions across all tenants for the operator
- **English and Arabic:** JSON localization, `lang` and `dir` set from the current culture, logical CSS so the layout flips for RTL
- **Operations:** Docker Compose (app, PostgreSQL, Mailpit), migrations applied on startup, health endpoint, security-headers middleware
- **Tests:** 25 test methods, unit tests plus PostgreSQL integration tests using Testcontainers, and a GitHub Actions workflow

It does not claim SSO or SCIM. Sign-in is email and password.

## Architecture

```mermaid
flowchart LR
    Browser["Browser (EN / AR, RTL)"] --> Web
    Polar["Polar.sh"] -- "signed webhook" --> Web

    subgraph Solution["Lintel solution"]
        Web["Lintel.Web<br/>Blazor UI, culture cookie,<br/>webhook endpoint"]
        App["Lintel.Application<br/>service contracts, billing messages,<br/>webhook verifier and parser"]
        Infra["Lintel.Infrastructure<br/>EF Core, Identity, email,<br/>billing, seeding"]
        Domain["Lintel.Domain<br/>entities, plan rules,<br/>slug rules, exceptions"]
        Web --> App
        Web --> Infra
        Infra --> App
        App --> Domain
        Infra --> Domain
    end

    Infra --> PG[("PostgreSQL 17")]
    Infra --> SMTP["SMTP (Mailpit in dev)"]
```

The dependency direction is inward: `Domain` knows nothing about the others, `Application` holds contracts and pure logic (such as webhook verification), and `Infrastructure` implements them. Each service opens a short-lived `AppDbContext` from `IDbContextFactory`, so a Blazor circuit never holds one context for its whole life.

### Tenant boundary

```mermaid
sequenceDiagram
    participant U as User
    participant P as Blazor page
    participant S as Application service
    participant DB as AppDbContext
    U->>P: open /w/acme/projects
    P->>S: ListAsync("acme")
    S->>DB: load organization by slug
    S->>S: require membership (else access denied)
    S->>DB: UseTenant(organizationId)
    S->>DB: query Projects
    Note over DB: query filter adds WHERE organization_id = tenant<br/>no tenant set = no rows
    DB-->>S: only this workspace's rows
    Note over DB: SaveChanges rejects any ITenantOwned row<br/>whose organization differs from the active tenant
```

Code: [`samples/tenancy/TenantGuard.cs`](samples/tenancy/TenantGuard.cs). Proof: [`samples/tests/TenantIsolationTest.cs`](samples/tests/TenantIsolationTest.cs).

### Billing flow

```mermaid
sequenceDiagram
    participant C as Checkout (fake or Polar)
    participant W as Webhook endpoint
    participant V as WebhookSignatureVerifier
    participant A as BillingApplier
    participant DB as PostgreSQL
    C->>W: POST event (webhook-id, timestamp, signature)
    W->>V: verify HMAC, tolerance window, constant-time compare
    V-->>W: ok or rejected (403)
    W->>A: ApplyAsync(webhook-id, event)
    A->>DB: seen this id? then stop (idempotent)
    A->>DB: update organization plan + subscription, record id
    Note over A,DB: the only writer of plan and subscription state
```

Code: [`samples/billing/`](samples/billing). Notes on the design decisions are in [`docs/architecture.md`](docs/architecture.md).

## Screenshots

Captured from the running application with its fictional demo data.

| | |
| --- | --- |
| ![Workspace overview](docs/screenshots/03-workspace-overview.png) | ![Plans and billing](docs/screenshots/04-plans-billing.png) |
| Workspace overview: usage against plan limits, role, billing provider | Plans: caps enforced before an invite or a project is created |
| ![Platform desk](docs/screenshots/05-platform-desk.png) | ![Arabic RTL](docs/screenshots/06-arabic-rtl.png) |
| Platform desk: every workspace, without opening its rooms | Arabic: the whole shell flips to RTL |

![Login](docs/screenshots/02-login.png)

## What is in this repo

| Path | Contents |
| --- | --- |
| `docs/architecture.md` | Design notes: layers, tenancy, plans, identity, billing, localization |
| `docs/screenshots/` | Screenshots of the running app |
| `samples/tenancy/` | The query filter and write guard, trimmed to the tenancy mechanics |
| `samples/billing/` | Webhook signature verification and the idempotent billing applier |
| `samples/tests/` | A tenant-isolation integration test and webhook verifier unit tests |

The samples are **excerpts** taken from the full solution. They are there to read, not to build: they depend on types and projects that are not included here.

## How to run

The showcase has nothing to run. The full solution runs with one command:

```bash
docker compose up --build
```

That starts the app, PostgreSQL 17, and Mailpit, applies the EF Core migrations, and seeds demo workspaces. It needs Docker, or the .NET 10 SDK and PostgreSQL. If you would like a walkthrough or access to the full source, get in touch at [alaa.cs.94@gmail.com](mailto:alaa.cs.94@gmail.com).

## Roadmap

- A hosted read-only demo of the running app
- Stripe as a second `IBillingProvider`, alongside Polar and the fake provider
- Audit log for sensitive actions (role changes, plan changes)
- Optional TOTP two-factor sign-in
- A published test report from CI

These are ideas, not commitments.

## Why it is built this way

- **Fail closed.** The cheapest tenant bug is a missing `Where(x => x.OrganizationId == ...)`. The filter makes that bug impossible to write, and the write guard stops a row from crossing tenants on save.
- **One writer for money state.** The fake checkout and the real webhook both go through `BillingApplier`, so both paths are tested by the same logic.
- **Verify before parsing.** The webhook endpoint checks the signature, timestamp tolerance, and constant-time comparison before it reads the body as an event.
- **Readable on purpose.** About 3,600 lines of C# outside migrations (tests included) and 35 Razor components. A buyer should be able to read all of it in an afternoon.

## License

Copyright (c) 2026 Alaa Daoud. All rights reserved. The contents of this repository are published for evaluation and review only. See [LICENSE](LICENSE). The full Lintel source is licensed separately.
