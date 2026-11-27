# BOOKIA --- Backend Master Specification

## Master Instructions for Antigravity \| ASP.NET Core Web API + Microsoft SQL Server

**Document purpose:** This file is the single source of truth for
planning, implementing, testing, and documenting the Bookia backend.\
**Project type:** International e-commerce bookstore (physical books +
digital books).\
**Implementation scope:** Backend only. Do not build Flutter/mobile UI,
web frontend, or Admin Dashboard frontend in this project. Build the
APIs and backend capabilities those clients will consume.\
**Primary language of this specification:** English for precise
engineering instructions. The project owner communicates in Arabic;
explain important implementation decisions and progress in clear Arabic
when reporting to the owner.

------------------------------------------------------------------------

# 0. Instructions to Antigravity --- Read Before Coding

You are acting as a senior backend architect and ASP.NET Core engineer.
Build Bookia incrementally, with production-quality engineering
practices.

## Non-negotiable rules

1.  **Inspect before changing.** First inspect the workspace, existing
    files, SDKs, database tools, and repository state. Do not overwrite
    or delete existing work without explaining why and obtaining
    approval when the change is destructive.
2.  **Backend only.** Do not generate Flutter, React, Angular, Vue, HTML
    storefronts, or an Admin Dashboard frontend. API documentation pages
    such as Swagger UI or Scalar are allowed.
3.  **Use the latest supported LTS release available in the
    environment.** Target **.NET 10 LTS / ASP.NET Core 10** and the
    matching EF Core 10 packages when the installed SDK and package
    ecosystem support them. Do not use preview packages in production.
    If .NET 10 is unavailable, stop and report the environment issue
    rather than silently downgrading. Verify current stable package
    versions and provider compatibility before installing.
4.  **Database:** Microsoft SQL Server 2025 (17.x) is the preferred baseline; SQL Server 2022 (16.x) is an acceptable alternative. Use Microsoft's official `Microsoft.EntityFrameworkCore.SqlServer` provider matching EF Core 10. Verify the selected SQL Server version and compatibility level. Do not use MySQL/MariaDB providers and do not mix EF Core major versions.
5.  **Architecture:** Clean Architecture with clear dependency
    direction. Keep business rules out of controllers and persistence
    concerns out of Domain.
6.  **Build in phases.** Do not generate the entire system in one
    uncontrolled operation. Complete one phase, build, test, report, and
    wait for approval before proceeding to the next phase.
7.  **Never invent successful execution.** Run commands and tests where
    possible. Report actual results, warnings, blockers, and commands
    not run.
8.  **Security first.** Never store plaintext passwords, OTPs, refresh
    tokens, payment-card data, or digital-book files in public folders.
    Never log secrets or personal payment details.
9.  **No fake integrations.** External providers require real
    credentials and configuration. Implement interfaces and
    sandbox/test-mode adapters first; clearly identify what still
    requires merchant credentials.
10. **No hard-coded business data.** Countries, currencies, exchange
    rates, tax rules, shipping zones, payment availability, roles, and
    settings must be configurable or seeded through controlled reference
    data.
11. **No breaking API changes without versioning.** Use `/api/v1` and
    preserve backward compatibility where practical.
12. **Use asynchronous I/O**, cancellation tokens, structured logging,
    validation, pagination, and consistent error handling.
13. **Do not expose EF entities directly** from API endpoints. Use
    request/response DTOs.
14. **Do not trust client-calculated prices, discounts, tax, shipping,
    stock, order totals, payment status, or user roles.** Recalculate
    and authorize all sensitive operations on the server.
15. After every phase, provide a concise Arabic progress report: files
    created/changed, architecture decisions, commands executed,
    build/test outcome, and next phase.

## Required workflow at the beginning

Before writing code:

-   List the workspace files and identify whether this is an empty
    project or an existing solution.
-   Check `dotnet --info`, installed SDKs, Docker availability, and
    Microsoft SQL Server availability (including SQL Server Developer, Express, LocalDB, or a Docker instance) if possible.
-   Check Git status if the workspace is a repository.
-   Read this specification completely.
-   Produce a proposed solution structure and implementation plan.
-   Identify any ambiguity or incompatibility. Ask only questions that
    genuinely block implementation.
-   Do not start Phase 1 until the owner approves the plan.

------------------------------------------------------------------------

# 1. Product Overview

Bookia is an international online bookstore selling:

-   **Physical books:** shipped to customer addresses; require stock
    management, shipping, delivery tracking, and return/refund
    workflows.
-   **Digital books:** purchased online and accessed through secure,
    authorized downloads or reading access; require digital
    entitlements, protected file storage, and download controls.

The platform supports multiple countries, multiple currencies, multiple
languages in catalog content where available, and multiple payment
methods. The first client applications may be mobile apps, but this
backend must remain client-independent and expose documented REST APIs.

## 1.1 Confirmed business decisions

  -----------------------------------------------------------------------
  Area                                Confirmed requirement
  ----------------------------------- -----------------------------------
  Product                             Bookia international bookstore

  Market                              International / multiple countries

  Currency                            Multi-currency, including EUR, USD,
                                      SYP, and extensible currencies

  Catalog                             Physical and digital books

  Payments                            Cash on Delivery, bank cards,
                                      PayPal, digital wallets, bank
                                      transfer

  Authentication                      Email/password, Google Sign-In,
                                      Apple Sign-In

  Password recovery                   Email OTP flow, six digits

  Administration                      Complete Admin API: books,
                                      categories, users, orders, stock,
                                      coupons, analytics,
                                      roles/permissions

  Database                            Microsoft SQL Server 2025 (preferred) / 2022

  Backend                             ASP.NET Core Web API

  ORM                                 Entity Framework Core

  Architecture                        Clean Architecture

  API prefix                          `/api/v1`
  -----------------------------------------------------------------------

## 1.2 Reference UI screens

Use the supplied Bookia screen overview as a functional reference, not
as permission to invent UI requirements. The visible flows include:

-   Welcome / onboarding
-   Login and registration
-   Forgot password, OTP verification, reset password, password-changed
    confirmation
-   Home, best sellers, book details, search
-   Wishlist
-   Cart
-   Place order / checkout / payment selection
-   Order success
-   Profile, edit profile, change password
-   Notifications
-   Order history and order details

The accompanying `bookia.md` analysis also identifies FAQs, Contact Us,
Privacy Policy, Terms and Conditions, governorate-based delivery in its
original example, coupons, and admin CRUD. Because Bookia is
international, generalize governorates to **Countries,
Regions/States/Provinces, Shipping Zones, and Shipping Methods**. Keep
country-specific subdivisions configurable; do not assume every country
has governorates.

------------------------------------------------------------------------

# 2. Technology Stack and Engineering Standards

## 2.1 Required stack

  -----------------------------------------------------------------------
  Concern                             Technology / approach
  ----------------------------------- -----------------------------------
  Runtime / framework                 .NET 10 LTS, ASP.NET Core 10 Web
                                      API

  Language                            C# using the latest stable language
                                      version supported by .NET 10

  Database                            Microsoft SQL Server 2025 (preferred) / 2022

  ORM                                 EF Core 10

  SQL Server provider                  Microsoft.EntityFrameworkCore.SqlServer
                                      (official Microsoft EF Core provider;
                                      use the EF Core 10-compatible version)

  Authentication                      ASP.NET Core Identity

  API auth                            JWT access tokens + rotating
                                      refresh tokens

  Social login                        Google and Apple identity-token
                                      validation

  Validation                          FluentValidation

  Mapping                             Manual mapping or Mapster; avoid
                                      unnecessary abstraction

  API description                     OpenAPI + Scalar or Swagger UI

  Logging                             Serilog with structured logging

  Caching                             Redis, introduced only where useful

  Background processing               Hangfire or a maintained equivalent

  Email                               Provider abstraction (SMTP or
                                      transactional email service)

  File storage                        Private local storage for
                                      development; S3-compatible/object
                                      storage abstraction for production

  Tests                               xUnit, integration tests, test
                                      database strategy

  Containers                          Docker / Docker Compose

  Health checks                       ASP.NET Core health checks

  Observability                       Structured logs, health endpoints,
                                      correlation/request IDs
  -----------------------------------------------------------------------

Do not blindly install packages based on old tutorials. Before adding a
package, verify its current stable release, target framework,
maintenance status, license, and compatibility with EF Core 10 and the
official SQL Server provider.

## 2.2 Engineering conventions

-   Nullable reference types enabled.
-   Treat warnings as issues; do not suppress warnings without a
    documented reason.
-   Use `DateTimeOffset` and store timestamps consistently in UTC.
-   Use `decimal` for money, never `float` or `double`.
-   Use explicit precision for all monetary database columns.
-   Use strongly typed enums or value objects where appropriate; persist
    enums in a stable representation.
-   Use `Guid` identifiers for externally exposed entities unless a
    documented reason favors another key type.
-   Use database constraints and unique indexes in addition to
    application validation.
-   Use `AsNoTracking()` for read-only EF Core queries.
-   Use projections (`Select`) to DTOs and avoid loading entire entity
    graphs unnecessarily.
-   Use `CancellationToken` on I/O-bound operations.
-   Use transactions for checkout, inventory reservation/adjustment, and
    payment state transitions.
-   Avoid generic repository abstractions that merely duplicate EF Core.
    Add repositories only where they provide meaningful domain or query
    boundaries.
-   Keep controllers thin.
-   Use dependency injection and options/configuration validation.
-   Do not put secrets in source control or committed
    `appsettings.json`.

## 2.3 Microsoft SQL Server-specific requirements

- Use the official Microsoft EF Core provider package: `Microsoft.EntityFrameworkCore.SqlServer`, aligned exactly to EF Core 10. Configure the context with `UseSqlServer(...)`; do not install Pomelo, Oracle MySQL, MariaDB, or other MySQL providers.
- Preferred database baseline: Microsoft SQL Server 2025 (17.x). SQL Server 2022 (16.x) is an acceptable alternative when required by the owner's environment or hosting provider. Confirm the selected edition/version and compatibility level during Phase 0.
- SQL Server Developer Edition is for development/testing only. Choose an appropriately licensed SQL Server edition or Azure SQL deployment for production after evaluating workload, hosting, and licensing requirements.
- Use `Microsoft.Data.SqlClient` through the EF Core provider. Do not use the legacy `System.Data.SqlClient` package for new direct SQL client dependencies.
- Use SQL Server-native data types deliberately: `uniqueidentifier` for GUID keys, `nvarchar` for Unicode text, `datetimeoffset` for UTC-aware timestamps where appropriate, `decimal(p,s)` for money, and `rowversion` for optimistic concurrency tokens.
- Configure all string lengths and decimal precision explicitly. Avoid unbounded `nvarchar(max)` for fields used in indexes or frequent filtering.
- Choose and document database collation and case-sensitivity rules. Normalize email addresses, usernames, slugs, SKUs, ISBNs, and coupon codes in the application and enforce uniqueness with suitable indexes/constraints.
- Use filtered indexes where appropriate (for example, unique ISBN only when ISBN is not null), and verify generated SQL/migrations for correctness.
- Use `rowversion` or another explicit concurrency strategy for inventory and other high-contention records. Never rely only on an application-side read-then-write check to prevent overselling.
- Review SQL Server execution plans and index usage for critical catalog, cart, order, and reporting queries. Use parameterized EF Core queries; any raw SQL must be parameterized and justified.
- Configure connection resiliency with `EnableRetryOnFailure` where appropriate. Ensure explicit transactions and retry strategies are composed correctly; test checkout and payment transaction behavior under transient failures.
- Keep SQL Server-specific persistence details inside Infrastructure. Application and Domain must not depend on SQL Server types or provider APIs.

------------------------------------------------------------------------

# 3. Clean Architecture and Solution Structure

Create a solution similar to the following. Names may be adjusted
consistently, but responsibilities and dependency direction must remain.

``` text
Bookia/
├── Bookia.sln
├── src/
│   ├── Bookia.Domain/
│   │   ├── Common/
│   │   ├── Entities/
│   │   ├── Enums/
│   │   ├── ValueObjects/
│   │   ├── Events/
│   │   └── Exceptions/
│   ├── Bookia.Application/
│   │   ├── Abstractions/
│   │   │   ├── Persistence/
│   │   │   ├── Identity/
│   │   │   ├── Payments/
│   │   │   ├── Email/
│   │   │   ├── Files/
│   │   │   ├── Shipping/
│   │   │   ├── Currency/
│   │   │   └── Time/
│   │   ├── Common/
│   │   │   ├── Behaviors/
│   │   │   ├── Models/
│   │   │   ├── Errors/
│   │   │   └── Validation/
│   │   ├── Features/
│   │   │   ├── Auth/
│   │   │   ├── Users/
│   │   │   ├── Catalog/
│   │   │   ├── Categories/
│   │   │   ├── Home/
│   │   │   ├── Wishlist/
│   │   │   ├── Cart/
│   │   │   ├── Coupons/
│   │   │   ├── Checkout/
│   │   │   ├── Orders/
│   │   │   ├── Payments/
│   │   │   ├── Shipping/
│   │   │   ├── DigitalLibrary/
│   │   │   ├── Notifications/
│   │   │   ├── Reviews/
│   │   │   ├── Support/
│   │   │   └── Admin/
│   │   └── DependencyInjection.cs
│   ├── Bookia.Infrastructure/
│   │   ├── Persistence/
│   │   │   ├── BookiaDbContext.cs
│   │   │   ├── Configurations/
│   │   │   ├── Migrations/
│   │   │   ├── Seed/
│   │   │   └── Interceptors/
│   │   ├── Identity/
│   │   ├── Authentication/
│   │   ├── Payments/
│   │   ├── Shipping/
│   │   ├── Currency/
│   │   ├── Email/
│   │   ├── Files/
│   │   ├── BackgroundJobs/
│   │   ├── Caching/
│   │   └── DependencyInjection.cs
│   └── Bookia.Api/
│       ├── Controllers/
│       ├── Middleware/
│       ├── Filters/
│       ├── Extensions/
│       ├── Contracts/
│       ├── Configuration/
│       ├── wwwroot/                 # Only public, non-sensitive assets if needed
│       ├── Program.cs
│       └── appsettings*.json
├── tests/
│   ├── Bookia.Domain.Tests/
│   ├── Bookia.Application.Tests/
│   └── Bookia.Api.IntegrationTests/
├── docs/
│   ├── architecture/
│   ├── api/
│   ├── database/
│   └── decisions/
├── docker/
│   └── sqlserver/
├── docker-compose.yml
├── .editorconfig
├── .gitignore
├── README.md
└── BOOKIA_BACKEND_MASTER_SPECIFICATION.md
```

## 3.1 Dependency rules

-   `Domain` has no dependency on other Bookia projects or
    infrastructure frameworks.
-   `Application` depends on `Domain` and defines interfaces/ports.
-   `Infrastructure` implements Application abstractions and depends on
    `Application` and `Domain`.
-   `Api` is the composition root and depends on `Application` and
    `Infrastructure`.
-   `Domain` must not reference EF Core, SQL Server, ASP.NET Core, payment
    SDKs, or file-provider SDKs.
-   Controllers call application use cases/services; they do not contain
    business logic or query EF Core directly.

Use feature-oriented folders within Application. MediatR/CQRS is
optional, not mandatory. Do not introduce MediatR merely for fashion;
select it only if it improves use-case separation and the team accepts
the dependency.

------------------------------------------------------------------------

# 4. Domain Model and Database Design

Design a relational schema with explicit foreign keys, delete behavior,
indexes, unique constraints, and appropriate decimal precision. Create
EF Core Fluent API configurations for every entity. Use migrations as
the source of schema changes.

The following is the initial logical model. During Phase 1, produce an
ER diagram and a data dictionary before implementing all tables.

## 4.1 Identity and user accounts

### `Users` / ASP.NET Core Identity tables

Use a custom `ApplicationUser : IdentityUser<Guid>` with fields such as:

-   `Id`
-   `FullName`
-   `UserName`
-   `Email`
-   `EmailConfirmed`
-   `PhoneNumber`
-   `PhoneNumberConfirmed`
-   `ProfileImageKey` (private/object-storage key or safe public image
    reference)
-   `PreferredLanguage`
-   `PreferredCurrencyCode`
-   `CountryId` (nullable)
-   `IsActive`
-   `CreatedAtUtc`
-   `UpdatedAtUtc`
-   `LastLoginAtUtc` (nullable)

Use Identity-managed password hashes, lockout, security stamps, roles,
claims, and user tokens. Never create a custom plaintext password
column.

### Supporting identity tables

-   Identity tables for roles, user roles, claims, logins, and tokens.
-   `RefreshTokens`: hashed token value, user ID, token family/session
    ID, created time, expiry, revoked time, replaced-by token reference,
    device/client metadata where appropriate, and IP/user-agent only
    where justified by privacy policy.
-   `ExternalLogins` only if additional provider-linking metadata is
    required beyond Identity's external login tables.
-   `UserAddresses`: user ID, recipient name, phone, country,
    region/state, city, postal code, address lines, delivery
    instructions, default flag.
-   `PasswordResetOtps` or equivalent challenge table: user ID/email,
    hashed OTP, purpose, expiry, attempt count, consumed time, created
    time. Never store OTP in plaintext.
-   `UserSessions` only if session/device management needs a separate
    domain model.

## 4.2 Geographic, currency, and localization data

### `Countries`

-   `Id`, ISO 3166-1 alpha-2 code (unique), ISO alpha-3 code, localized
    names, phone prefix, default currency code, enabled flag.

### `Regions`

-   `Id`, `CountryId`, code, localized names, enabled flag.
-   Regions are optional because not every country has the same
    subdivision structure.

### `Currencies`

-   `Code` (ISO 4217 primary key, e.g. EUR, USD, SYP), display name,
    symbol, decimal digits, enabled flag.

### `ExchangeRates`

-   `Id`, base currency code, quote currency code, rate,
    provider/source, effective timestamp, fetched timestamp, active
    flag.
-   Unique or controlled uniqueness for currency pair and effective
    period.
-   Record rate provenance and timestamps. Do not silently overwrite
    historical rates used by orders.

### Localization

Support localized book/category/banner content using either translation
tables or a consistent JSON/localized-value strategy. Prefer normalized
translation tables for searchable catalog fields: - `BookTranslations`:
BookId, LanguageCode, Title, Description, optional SEO fields. -
`CategoryTranslations`: CategoryId, LanguageCode, Name, Description. -
Similar translation tables for banners/FAQ only if the feature needs
localization.

Do not assume every book is translated. Provide fallback language
behavior.

## 4.3 Catalog

### `Categories`

-   `Id`, `ParentCategoryId` nullable, `Slug`, `IsActive`,
    `DisplayOrder`, timestamps.
-   Use `CategoryTranslations` for localized names/descriptions.
-   Support hierarchical categories with validated parent relationships.

### `Authors`

-   `Id`, slug, optional biography and timestamps.
-   `AuthorTranslations` if localized author biography/name is required.

### `Publishers`

-   `Id`, name, website, country, timestamps.

### `Books`

-   `Id`, `Slug` unique, `ISBN13` nullable/unique when present,
    publisher ID nullable, category ID, product type, publication date,
    language code, page count nullable, weight in grams nullable,
    dimensions nullable, average rating, review count, sales count,
    active/published flags, timestamps.
-   Product type: `Physical`, `Digital`, or `PhysicalAndDigital` only if
    a single catalog listing intentionally sells both variants. Prefer
    explicit variants/SKUs when physical and digital versions have
    different pricing or stock.
-   Do not put all authors into a single string if multiple authors are
    supported.

### `BookAuthors`

-   BookId, AuthorId, author sort order; composite unique key.

### `BookVariants` / `BookOffers`

Represent sellable formats/SKUs: - `Id`, `BookId`, SKU unique, format
(Paperback, Hardcover, Ebook, PDF, EPUB, etc.), product type,
currency-specific price strategy, active flag. - A physical and digital
version may have different prices, stock, shipping requirements, and
fulfillment.

### `BookImages`

-   BookId, storage key/URL, alt text, display order, cover flag.

### `BookDigitalAssets`

-   VariantId, private storage key, file format, file size, checksum,
    version, uploaded time, active flag.
-   Store only private storage keys/metadata in the database. Do not
    expose raw private storage paths or public permanent URLs.
-   Downloads must be authorized and use short-lived signed URLs or a
    controlled streaming endpoint.

### `Inventory`

-   VariantId, warehouse/location ID, quantity on hand, quantity
    reserved, reorder threshold, concurrency token/version.
-   Available quantity is calculated consistently from on-hand minus
    reserved.
-   Use `InventoryTransactions` as an auditable ledger for receipts,
    reservations, releases, sales, returns, and manual adjustments.

### `Warehouses`

-   Id, name, country/region/address, active flag.

## 4.4 Home content

### `Banners`

-   Id, title, image storage key/URL, target type, target ID/URL subject
    to allow-list validation, display order, start/end time, active
    flag.
-   Do not allow arbitrary unsafe redirect URLs.

### Home sections

Best sellers and featured/new releases can initially be query-driven
from catalog data. Add configurable `HomeSections` only if admin needs
custom ordering/content.

## 4.5 Wishlist and cart

### `Wishlists`

-   Id, UserId, CreatedAtUtc; unique user relationship.

### `WishlistItems`

-   WishlistId, BookId or VariantId, AddedAtUtc; unique constraint
    prevents duplicates.

### `Carts`

-   Id, UserId nullable only if guest carts are deliberately supported,
    CurrencyCode, CreatedAtUtc, UpdatedAtUtc.
-   If guest carts are not part of the first release, require
    authentication for cart operations.
-   One active cart per user.

### `CartItems`

-   CartId, VariantId, Quantity, AddedAtUtc, UpdatedAtUtc.
-   Unique CartId + VariantId.
-   Validate quantity limits and product availability on every update
    and checkout.

Do not store client-supplied unit prices as trusted values. Return
server-calculated prices and totals.

## 4.6 Promotions and coupons

### `Coupons`

-   Id, normalized code (unique), description, discount type
    (percentage/fixed amount), value, currency code for fixed discounts,
    start/end UTC, minimum subtotal, maximum discount, total usage
    limit, per-user usage limit, usage count, active flag, eligible
    products/categories/countries as needed.
-   Define whether coupons apply to physical items, digital items,
    shipping, or selected subsets.
-   Validate coupon eligibility on the server.

### `CouponRedemptions`

-   CouponId, UserId, OrderId, discount amount, redeemed timestamp.
-   Use unique constraints where required to enforce per-user limits.

## 4.7 Checkout, orders, and fulfillment

### `Orders`

Store an immutable purchase snapshot: - Id, public order number (unique,
non-sequential/unguessable where appropriate), UserId, status, currency
code, exchange-rate snapshot if conversion was used, subtotal, discount
total, shipping total, tax total, grand total, billing/shipping address
snapshots, customer note, created/updated timestamps. - Store totals in
the order currency and preserve the exact amounts used at purchase
time. - Do not depend on current book prices, addresses, exchange rates,
or tax configuration to render historical orders.

### `OrderItems`

-   OrderId, VariantId nullable if product later removed, product title
    snapshot, SKU snapshot, format/type snapshot, quantity, unit price,
    discount amount, tax amount, line total, physical/digital
    fulfillment metadata as needed.
-   Preserve purchased product details and unit price at order time.

### `OrderStatusHistory`

-   OrderId, old status, new status, changed by user/admin/system,
    reason, timestamp.

### `Shipments`

-   OrderId, carrier, tracking number, tracking URL validated, shipment
    status, shipped/delivered timestamps, shipping method snapshot.
-   Support multiple shipments per order if physical items are fulfilled
    separately.

### `Returns` / `ReturnItems`

-   Return request, reason, status, quantities, inspection outcome,
    refund relationship.
-   Policy configuration must be country/product-type aware; do not
    invent legal return periods.

### `InventoryTransactions`

-   Variant/warehouse, transaction type, quantity delta, reference
    type/ID, note, actor, timestamp.
-   All stock changes must be auditable.

### `OrderAddressSnapshots`

May be embedded in Orders as structured snapshot fields or separate
tables. The order must preserve the address at purchase time even if the
user's saved address changes.

## 4.8 Payments and refunds

### `Payments`

-   Id, OrderId, provider, payment method type, provider
    payment/intent/reference ID, amount, currency, status,
    created/updated timestamps, idempotency key.
-   Never store card number, CVV, magnetic-stripe data, or raw payment
    credentials.

### `PaymentTransactions`

-   PaymentId, provider event/reference ID, transaction type, amount,
    currency, status, raw event reference or safely redacted payload,
    timestamp.
-   Unique provider event ID to prevent webhook replay/duplicate
    processing.

### `Refunds`

-   PaymentId, OrderId, amount, currency, reason, provider refund
    reference, status, created/updated timestamps.

Payment provider webhooks must be signature-verified. A browser/app
redirect is not proof of payment. Update payment/order state only from
verified provider responses or trusted server-side provider queries.

## 4.9 Digital product entitlements

### `DigitalEntitlements`

-   UserId, OrderItemId, VariantId, granted time, revoked time nullable,
    status.
-   Grant only after the configured payment/fulfillment condition is
    satisfied.
-   Entitlement controls access; possession of a guessed file URL must
    never grant access.

### `DigitalDownloadEvents`

-   UserId, entitlement ID, timestamp, outcome, limited security
    metadata, download count.
-   Apply configurable download limits/rate controls where appropriate.
-   Avoid invasive device fingerprinting.

## 4.10 Notifications and support

### `Notifications`

-   Id, UserId, type, title, message, optional image key, reference
    type/ID, read time, created time.
-   Support pagination and unread count.

### `NotificationPreferences`

-   UserId, channel, notification type, enabled flag.

### `Faqs`

-   Id, display order, active flag; localized FAQ translations.

### `ContactMessages`

-   Id, UserId nullable, name, email, subject, message, status, created
    time, admin response metadata.
-   Rate-limit anonymous submissions and validate content.

### `ContentPages`

-   Key/slug, localized title/body, version, published time, active
    flag.
-   Use for Privacy Policy, Terms and Conditions, and other static
    informational content. Content must be managed by authorized admins.

## 4.11 Reviews and ratings

Add a review feature only if approved as part of the product scope: -
`BookReviews`: UserId, BookId, rating, title/body, status,
created/updated timestamps. - Enforce one review per user/book unless a
deliberate multiple-review policy exists. - Consider verified-purchase
flag derived from completed order data. - Admin moderation endpoints.

## 4.12 Audit and system configuration

-   `AuditLogs`: actor, action, entity type/ID, timestamp, correlation
    ID, and carefully redacted change summary.
-   `AppSettings`: key/value or typed configuration with validation and
    admin permissions.
-   Never store secrets in `AppSettings`.
-   Prefer a dedicated configuration provider/secret store for
    credentials.

------------------------------------------------------------------------

# 5. International Commerce Rules

This is a critical part of Bookia. Do not treat international support as
merely changing a currency symbol.

## 5.1 Multi-currency strategy

-   Use ISO 4217 currency codes, not symbols, as identifiers.
-   Support EUR, USD, SYP, and future currencies through reference data.
-   Use `decimal` with explicit precision and currency-specific minor
    units.
-   Define a configured **catalog/base currency** and a clear pricing
    policy.
-   Decide whether prices are:
    1.  stored independently per currency, or
    2.  converted from a base price using a recorded exchange-rate
        source.
-   Prefer explicit per-currency price records for markets where the
    business wants stable localized prices. Use exchange-rate conversion
    only where configured.
-   Store order currency, exchange rate (if used), and
    price/tax/shipping snapshots on each order.
-   Never recalculate old orders using today's exchange rate.
-   Exchange rates must have source and effective timestamp; do not
    invent rates.
-   Rounding rules must be explicit and tested per currency.
-   API responses should include amount and currency code,
    e.g. `{ "amount": 19.99, "currency": "EUR" }`.

## 5.2 Countries, tax, and legal configuration

-   Use country-based checkout availability and address validation
    rules.
-   Model tax configuration so rates and tax behavior can vary by
    country/region and product type.
-   Store tax calculation snapshots on orders and order items.
-   Do not hard-code German VAT or assume one global tax rule.
-   Do not claim legal compliance automatically. Tax, VAT, invoicing,
    digital content, consumer rights, privacy, and return rules require
    jurisdiction-specific review by qualified professionals.
-   Support invoice metadata and tax IDs only when the business
    requirements and legal review define them.

## 5.3 Shipping

-   Shipping applies only to physical items.
-   Support shipping zones based on countries/regions/postal ranges.
-   Support shipping methods, delivery estimates, carrier metadata, and
    configurable rates.
-   Shipping fees can depend on destination, weight, dimensions, order
    value, and selected method.
-   Separate physical and digital fulfillment: a digital-only order
    should not be charged physical shipping.
-   For mixed carts, calculate shipping only for physical lines.
-   Preserve shipping method, fee, destination, and address snapshot in
    the order.
-   Do not assume one global carrier or a fixed governorate list.

## 5.4 Inventory and reservation

-   Reserve physical inventory during checkout/payment according to a
    documented reservation policy.
-   Reservations must expire/release when payment is not completed
    within the configured time.
-   Prevent overselling using database transactions and concurrency
    control.
-   Digital products generally do not use physical stock unless the
    business explicitly defines limited licenses.
-   Record every inventory movement in an immutable transaction ledger.
-   Return stock only after an authorized cancellation/return workflow
    confirms the applicable condition.

------------------------------------------------------------------------

# 6. Authentication, Authorization, and Account Security

## 6.1 Email/password registration and login

Registration: - Full name, email, password, confirm password,
acceptance/version of terms where required. - Normalize email and
enforce uniqueness. - Use ASP.NET Core Identity password hashing and
password policy. - Send email verification link or code according to
configuration. - Do not automatically grant privileged roles. - Create
cart and wishlist lazily or transactionally after registration; ensure
duplicates cannot occur.

Login: - Email/password. - Return short-lived access token and refresh
token/session details. - Return safe user profile and role/permission
claims required by the client. - Use generic failure messages to reduce
account enumeration. - Apply lockout and rate limiting.

## 6.2 JWT and refresh token rotation

-   Short-lived JWT access tokens.
-   Cryptographically random refresh tokens; store only a secure hash.
-   Rotate refresh token on every successful refresh.
-   Detect reuse of a revoked/replaced refresh token and revoke the
    affected token family/session.
-   Revoke refresh tokens on logout, password reset, and
    security-sensitive account changes.
-   Validate issuer, audience, signing key, expiry, and algorithm.
-   Keep signing keys in environment variables or a secret manager, not
    source control.
-   Support key rotation.
-   Never put secrets or unnecessary personal data in JWT claims.

## 6.3 Google and Apple sign-in

-   Client sends provider identity token to the API.
-   API validates signature, issuer, audience/client ID, expiry, nonce
    where applicable, and provider-specific requirements using trusted
    libraries/metadata.
-   Never trust decoded-but-unverified tokens.
-   Link accounts safely; do not merge accounts solely because
    unverified email strings match.
-   Support first-login account creation and existing-account linking
    flows.
-   Keep Google/Apple client IDs and configuration outside source
    control.
-   Provide clear setup documentation for mobile client developers.
-   Do not implement OAuth by accepting a client-supplied user ID or
    email as proof of identity.

## 6.4 Forgot password with six-digit OTP

Implement the UI flow: 1. Request password reset by email. 2. Return a
generic response whether or not the account exists. 3. Generate a
cryptographically secure six-digit OTP. 4. Store only a keyed hash or
secure hash of the OTP with user, purpose, expiry, attempts, and
consumed status. 5. Send the OTP through the configured email service.
6. Verify OTP with expiry, attempt limits, one-time use, and resend
cooldown. 7. On success issue a short-lived, single-use reset
token/challenge. 8. Reset password; invalidate reset challenge and
revoke active refresh sessions as policy requires. 9. Do not allow a
verified OTP to be reused. 10. Do not reveal whether an email address is
registered.

Use configurable OTP lifetime, resend cooldown, maximum attempts, and
rate limits. The five-minute lifetime suggested in the reference
analysis can be the initial development default, but make it
configurable.

## 6.5 Authorization model

Use role-based authorization plus fine-grained permissions.

Suggested roles: - `Customer` - `SupportAgent` - `CatalogManager` -
`OrderManager` - `InventoryManager` - `MarketingManager` -
`Administrator` - `SuperAdministrator`

Permissions should cover actions such as: - `Books.Read`,
`Books.Create`, `Books.Update`, `Books.Delete` - `Categories.Manage` -
`Orders.ReadAll`, `Orders.UpdateStatus`, `Orders.Cancel` -
`Inventory.Read`, `Inventory.Adjust` - `Users.Read`, `Users.Update`,
`Users.Suspend` - `Coupons.Manage` - `Shipping.Manage` -
`Payments.Read`, `Refunds.Create` - `Reports.Read` - `Roles.Manage`,
`Settings.Manage`

Enforce authorization in the backend. Never rely on hiding admin buttons
in a future frontend. Prevent customers from reading another customer's
cart, addresses, orders, notifications, or downloads.

Seed roles and permissions idempotently. Create the first
SuperAdministrator through a secure setup process or
environment-protected bootstrap command; never commit default production
credentials.

------------------------------------------------------------------------

# 7. Payments --- Provider-Agnostic Design

"Support all payment methods" means the backend must have an extensible
payment architecture. It does **not** mean every method can be activated
without a merchant account, provider approval, country support, or
credentials.

## 7.1 Payment methods to support

-   Cash on Delivery (COD), where enabled for the destination.
-   Bank cards (credit/debit) through a PCI-compliant payment provider.
-   PayPal through its official server-side integration.
-   Digital wallets supported by the selected provider and
    country/device (for example Apple Pay / Google Pay where eligible).
-   Bank transfer with instructions, reference number, and manual or
    provider-assisted reconciliation.
-   Future local payment providers through adapters.

## 7.2 Architecture

Create abstractions such as: - `IPaymentProvider` -
`IPaymentMethodResolver` - `IPaymentOrchestrator` -
`IPaymentWebhookVerifier` - `IRefundService`

Each provider adapter owns its provider-specific API calls and response
mapping. Application layer depends on abstractions, not SDKs.

Suggested flow: 1. Validate cart, currency, destination, stock,
shipping, tax, and coupon. 2. Create a pending order/payment attempt
using an idempotency key. 3. Initiate provider checkout/payment intent
server-side. 4. Return only the provider checkout URL/client secret
permitted by the provider's official integration model. 5. Receive
webhook. 6. Verify webhook signature and event authenticity. 7.
Deduplicate event using provider event ID. 8. Reconcile payment status
server-side. 9. Update order, inventory reservation, and digital
entitlement transactionally. 10. Trigger notification/email/background
work after commit.

## 7.3 Payment safety requirements

-   Never store PAN/card number, CVV, or raw card credentials.
-   Prefer hosted checkout or provider tokenization to reduce PCI scope.
-   Do not mark an order paid based on client redirect or client
    request.
-   Verify webhook signatures.
-   Use idempotency keys for payment creation and refund operations.
-   Handle pending, authorized, captured, failed, cancelled, expired,
    partially refunded, and refunded states as appropriate.
-   Prevent duplicate captures, duplicate refunds, and replayed webhook
    processing.
-   Record provider references and safe diagnostic metadata only.
-   COD and bank transfer must have explicit payment states; COD is not
    "paid" merely because the order was submitted.
-   Bank transfer orders remain awaiting payment verification until
    reconciled by an authorized workflow.

Provider selection (Stripe, PayPal, regional providers, etc.) must be
confirmed based on the merchant's registered country, supported customer
countries, currencies, business category, and provider terms. Keep
provider choice configurable.

------------------------------------------------------------------------

# 8. Digital Books and Secure Delivery

-   Digital book files must be stored in private object storage or a
    private file area outside the public web root.
-   Never return a permanent public file path.
-   Create entitlement only after payment is confirmed, or according to
    an explicitly configured free/complimentary policy.
-   Verify authenticated user owns an active entitlement before granting
    access.
-   Use short-lived signed download links or a controlled streaming
    endpoint.
-   Apply rate limits and configurable download limits.
-   Record download events.
-   Support file versioning and replacing a file without corrupting
    historic purchase records.
-   Store checksum and file metadata.
-   Prevent path traversal, unsafe file names, and unauthorized file
    type uploads.
-   Validate uploaded file size and content; do not rely only on file
    extension or client MIME type.
-   Consider PDF/EPUB delivery policy, watermarking, DRM, and regional
    licensing only after business/legal requirements are specified.
-   A digital purchase must appear in the user's library /
    `My Digital Books` API.
-   A physical order must not automatically grant digital access unless
    that SKU includes a digital entitlement.

------------------------------------------------------------------------

# 9. API Design and Endpoint Inventory

All endpoints use `/api/v1`. Use REST conventions, correct HTTP status
codes, DTOs, validation, pagination, and authorization.

## 9.1 Standard response and errors

Success response example:

``` json
{
  "success": true,
  "message": "Request completed successfully.",
  "data": {},
  "errors": null,
  "traceId": "..."
}
```

Error response example:

``` json
{
  "success": false,
  "message": "Validation failed.",
  "data": null,
  "errors": [
    {
      "code": "Validation.InvalidEmail",
      "field": "email",
      "message": "A valid email address is required."
    }
  ],
  "traceId": "..."
}
```

Use a consistent error contract. Consider RFC 9457 Problem Details
internally/externally, but do not return stack traces, SQL errors,
secrets, or internal exception details.

Pagination response should include items, page, pageSize, totalCount,
and totalPages (or a documented cursor model for high-volume endpoints).

## 9.2 Authentication --- `/api/v1/auth`

  Method   Endpoint                       Purpose
  -------- ------------------------------ ----------------------------------------
  POST     `/register`                    Create customer account
  POST     `/login`                       Email/password login
  POST     `/logout`                      Revoke current refresh session
  POST     `/refresh-token`               Rotate refresh token
  POST     `/verify-email`                Verify email challenge
  POST     `/resend-email-verification`   Resend verification
  POST     `/google`                      Validate Google identity token
  POST     `/apple`                       Validate Apple identity token
  POST     `/forgot-password`             Request OTP
  POST     `/verify-reset-otp`            Verify OTP and issue reset challenge
  POST     `/reset-password`              Reset password
  POST     `/change-password`             Change password for authenticated user

## 9.3 Profile and addresses

`/api/v1/profile` - GET `/` - PUT `/` - POST `/avatar` (multipart
upload, if avatar uploads are enabled) - GET `/addresses` - POST
`/addresses` - PUT `/addresses/{addressId}` - DELETE
`/addresses/{addressId}` - PUT `/addresses/{addressId}/default` - GET
`/sessions` - DELETE `/sessions/{sessionId}`

Users may access and modify only their own profile and addresses unless
an authorized admin/support workflow explicitly permits otherwise.

## 9.4 Home and catalog

`/api/v1/home` - GET `/` --- banners, featured sections, best sellers,
new releases, categories, and relevant localized content.

`/api/v1/books` - GET `/` --- search/filter/sort/paginate. - GET
`/{bookIdOrSlug}` --- book details, variants, authors, images,
availability, and safe wishlist state. - GET `/{bookId}/reviews` - GET
`/featured` - GET `/best-sellers` - GET `/new-releases`

`/api/v1/categories` - GET `/` - GET `/{categoryIdOrSlug}` - GET
`/{categoryId}/books`

Catalog query parameters may include: - `search` - `categoryId` -
`authorId` - `publisherId` - `format` - `productType` - `minPrice` -
`maxPrice` - `currency` - `language` - `inStock` - `sort` - `page` -
`pageSize`

Validate allowed sort fields and never concatenate untrusted input into
SQL.

## 9.5 Wishlist

`/api/v1/wishlist` (authenticated) - GET `/` - POST `/items` --- add a
book/variant. - DELETE `/items/{itemId}` - PUT `/items/{itemId}` only if
an update use case is needed. - POST `/items/{itemId}/move-to-cart`

Avoid ambiguous toggle operations when explicit add/remove endpoints
provide safer idempotent behavior.

## 9.6 Cart

`/api/v1/cart` (authenticated in first release) - GET `/` - POST
`/items` - PUT `/items/{itemId}` - DELETE `/items/{itemId}` - DELETE
`/` - POST `/validate` - POST `/apply-coupon` - DELETE `/coupon`

Cart response must show server-calculated line prices, currency,
discount, tax estimate where applicable, shipping estimate where
destination is known, and total estimate. Final amounts are recalculated
at checkout.

## 9.7 Countries, currencies, and shipping

`/api/v1/commerce` - GET `/countries` - GET
`/countries/{countryCode}/regions` - GET `/currencies` - GET
`/currencies/{code}` - GET `/exchange-rates` (only if rates are publicly
exposed and properly sourced) - GET
`/shipping/methods?countryCode=...&postalCode=...` - POST
`/shipping/quote`

Do not expose internal provider credentials or admin-only pricing
configuration.

## 9.8 Checkout and orders

`/api/v1/checkout` (authenticated) - POST `/quote` --- calculate
authoritative checkout quote. - POST `/place-order` --- create order and
initiate selected payment workflow.

`/api/v1/orders` (authenticated) - GET `/` - GET `/{orderId}` - POST
`/{orderId}/cancel` - POST `/{orderId}/return-requests` - GET
`/{orderId}/invoice` if invoicing is implemented and legally configured.

The checkout request must contain identifiers and user choices, not
trusted totals. Server computes: - Eligible cart lines and quantities. -
Current prices for selected currency. - Coupon eligibility and
discount. - Tax based on configured jurisdiction rules. - Shipping only
for physical items. - Payment method availability. - Final total. -
Inventory reservation.

Use a transaction and concurrency controls. Design idempotent order
placement so network retries cannot create duplicate orders.

## 9.9 Payments

`/api/v1/payments` - POST `/initiate` - GET `/{paymentId}` - POST
`/{paymentId}/cancel` where provider supports cancellation. - POST
`/webhooks/{provider}` --- anonymous at ASP.NET authorization level but
protected by provider signature verification and strict request
validation.

Do not expose a generic endpoint that lets a client mark its payment as
successful.

## 9.10 Digital library

`/api/v1/digital-library` (authenticated) - GET `/` - GET
`/{entitlementId}` - POST `/{entitlementId}/download` - GET
`/{entitlementId}/download-status`

All access must verify ownership and entitlement status.

## 9.11 Notifications

`/api/v1/notifications` - GET `/` - GET `/unread-count` - PUT
`/{notificationId}/read` - PUT `/read-all` - GET `/preferences` - PUT
`/preferences`

## 9.12 Support and content

`/api/v1/general` - GET `/faqs` - POST `/contact-us` - GET
`/content/{slug}` (terms, privacy policy, etc.)

## 9.13 Reviews

`/api/v1/books/{bookId}/reviews` - GET `/` - POST `/` - PUT
`/{reviewId}` - DELETE `/{reviewId}`

Only enable write operations when the review policy is approved. Admin
moderation is separate.

## 9.14 Admin API --- `/api/v1/admin`

All endpoints require explicit policies/permissions, audit logging,
pagination, and server-side validation.

### Dashboard and reports

-   GET `/dashboard/summary`
-   GET `/reports/sales`
-   GET `/reports/orders`
-   GET `/reports/top-books`
-   GET `/reports/inventory`
-   GET `/reports/customers`

Reports must support date range, currency, country, and relevant
filters. Clearly define whether values are reported in order currency or
normalized reporting currency.

### Catalog management

-   CRUD `/books`
-   CRUD `/books/{id}/variants`
-   CRUD `/categories`
-   CRUD `/authors`
-   CRUD `/publishers`
-   CRUD `/banners`
-   Upload/manage book images
-   Upload/replace digital book assets with private storage

### Users and access

-   GET `/users`
-   GET `/users/{id}`
-   PUT `/users/{id}/status`
-   GET `/roles`
-   POST/PUT role and permission management (SuperAdministrator-only)
-   Assign/revoke roles through protected workflows.
-   Never allow an administrator to grant a role above their own
    authority.

### Orders and fulfillment

-   GET `/orders`
-   GET `/orders/{id}`
-   PUT `/orders/{id}/status`
-   POST `/orders/{id}/shipments`
-   PUT `/shipments/{id}`
-   POST `/orders/{id}/refunds`
-   GET `/returns`
-   PUT `/returns/{id}/status`

### Inventory

-   GET `/inventory`
-   POST `/inventory/adjustments`
-   GET `/inventory/transactions`
-   CRUD `/warehouses`
-   Inventory adjustments require reason and audit record.

### Marketing and configuration

-   CRUD `/coupons`
-   GET `/coupon-redemptions`
-   CRUD `/shipping/zones`
-   CRUD `/shipping/methods`
-   CRUD `/shipping/rates`
-   CRUD `/countries` and `/regions` where appropriate
-   CRUD `/currencies` and controlled exchange-rate administration
-   CRUD `/faqs`
-   CRUD `/content-pages`
-   GET/PUT `/settings` with strict allow-list and no secret disclosure

### Audit

-   GET `/audit-logs` (permission restricted)
-   Filter by actor, action, entity, and date range.

------------------------------------------------------------------------

# 10. Validation, Errors, and API Conventions

-   Use FluentValidation for application request models.
-   Validate route/query/body input and uploaded files.
-   Normalize email, coupon codes, slugs, and currency codes.
-   Return 400 for invalid input, 401 unauthenticated, 403 forbidden,
    404 missing resource, 409 business/concurrency conflict, 429 rate
    limited, and 5xx for unexpected server errors.
-   Use global exception handling (`IExceptionHandler` where supported)
    and structured logging.
-   Map domain/application exceptions to stable error codes.
-   Do not return stack traces or raw exception messages in production.
-   Use a correlation/trace ID in responses and logs.
-   Avoid leaking whether a user/email exists in auth recovery flows.
-   Use consistent date/time format: ISO 8601 UTC.
-   Use decimal JSON numbers with explicit currency code.
-   Document nullability and optional fields in OpenAPI.
-   Apply maximum page size and maximum search length.
-   Set request body and upload size limits.


------------------------------------------------------------------------

# 10A. API Consumer Experience, Flutter Integration, and API Testing Deliverables

This backend is intended to be consumed by future Flutter applications and other approved clients. The API is a first-class product interface, not merely a set of controller routes. Build, document, publish, test, and version it professionally.

## 10A.1 Stable API base URLs and environments

Use one configurable base URL per environment. Never hard-code a deployment host in application code or documentation as if it were permanent.

Document the actual URLs discovered/configured for each environment:

| Environment | Base URL |
|---|---|
| Local development | `https://localhost:<configured-https-port>` |
| Development server | `https://<development-api-domain>` |
| Staging | `https://<staging-api-domain>` |
| Production | `https://<production-api-domain>` |

These are templates, not real deployed addresses. Replace placeholders only after the API is running or deployed and the owner confirms the host/domain.

All business endpoints use the versioned prefix `/api/v1`. Examples:
- `GET {BaseUrl}/api/v1/home`
- `POST {BaseUrl}/api/v1/auth/login`
- `GET {BaseUrl}/api/v1/books`
- `GET {BaseUrl}/api/v1/cart`
- `POST {BaseUrl}/api/v1/checkout/quote`
- `GET {BaseUrl}/api/v1/orders`
- `GET {BaseUrl}/api/v1/digital-library`

Do not claim these URLs are reachable until the API host is running and the endpoint has been verified. Local HTTPS certificate trust and port configuration must be documented.

## 10A.2 OpenAPI is the source of truth

- Generate an OpenAPI document from the actual ASP.NET Core endpoints and DTOs.
- Expose the OpenAPI JSON document in Development and other approved environments, for example `/openapi/v1.json`; confirm the exact route generated by the selected ASP.NET Core OpenAPI setup.
- Provide a browser-based API explorer using Scalar or Swagger UI. Choose one primary explorer and document its route, for example `/scalar/v1` or `/swagger`.
- Include XML documentation comments for public endpoints, request/response DTOs, authentication requirements, validation rules, status codes, and examples.
- Define JWT Bearer security in the OpenAPI document so authorized endpoints can be tested using an access token.
- Document anonymous endpoints, required permissions/roles, pagination, sorting, filters, idempotency headers, rate limits, and webhook signature requirements.
- Include representative success and error responses, including validation errors, unauthorized, forbidden, not found, conflict, and rate-limited responses.
- Keep OpenAPI accurate after every endpoint/DTO change. Do not manually maintain a second contradictory API specification.
- Do not expose internal admin-only schemas, secrets, or operational details to public API documentation in production. Public and internal/admin API visibility must be configured deliberately.

## 10A.3 Postman deliverables

Create and maintain these files in the repository:

```text
docs/
└── api/
    ├── openapi/
    │   └── bookia-v1.openapi.json
    ├── postman/
    │   ├── Bookia-API.postman_collection.json
    │   ├── Bookia-Local.postman_environment.json
    │   ├── Bookia-Development.postman_environment.json
    │   └── README.md
    ├── examples/
    │   ├── auth/
    │   ├── catalog/
    │   ├── cart-checkout/
    │   └── orders/
    └── FLUTTER_API_INTEGRATION.md
```

Requirements:
- Generate/import the Postman collection from the real OpenAPI document wherever possible, then add carefully maintained folders, descriptions, test scripts, and workflow ordering.
- Organize requests by feature: Health, Authentication, Profile, Catalog, Wishlist, Cart, Commerce, Checkout, Orders, Payments, Digital Library, Notifications, Support, and Admin.
- Use Postman variables such as `baseUrl`, `accessToken`, `refreshToken`, `userId`, `bookId`, `cartItemId`, `orderId`, and `paymentId` where applicable.
- Configure `baseUrl` separately in each environment. Do not put real production hosts or credentials into a committed example environment.
- Add Post-response scripts to capture tokens/IDs from successful responses where safe and useful. Do not print tokens or secrets to the Postman console.
- Add pre-request scripts only when needed; scripts must not bypass server-side validation or authentication.
- Add assertions for expected HTTP status, response content type, response envelope/schema, required fields, and important business invariants.
- Include a complete test workflow: register or use a seeded development account, login, capture token, call an authorized endpoint, refresh token, verify old refresh token cannot be reused, logout, and verify revoked access/session behavior according to the chosen token design.
- Include collection requests for negative/security cases: missing token, invalid token, insufficient permission, another user's resource ID, expired/invalid OTP, duplicate checkout/idempotency, and invalid input.
- Include sample request bodies with safe dummy data only.
- Never commit actual API keys, OAuth secrets, SMTP credentials, payment credentials, refresh tokens, user passwords, or real customer data.
- Keep Postman collection/environment JSON valid and importable. Validate the exported files before marking the deliverable complete.
- Provide instructions for importing the collection and environments into Postman and selecting the correct environment.
- Optionally provide Newman CLI commands for repeatable CI/local execution. Do not make Postman/Newman a runtime dependency of the API.

## 10A.4 Flutter integration handoff

The backend project must remain backend-only. Do not create the Flutter app in this repository unless the owner explicitly requests a separate Flutter project. Instead, deliver a clear integration guide named `docs/api/FLUTTER_API_INTEGRATION.md`.

The guide must include:
- Environment-specific base URL configuration and how to switch between local, development, staging, and production.
- Android emulator, iOS simulator, and physical-device localhost networking notes. Do not assume `localhost` on a phone points to the developer computer.
- HTTPS certificate requirements; never recommend disabling TLS validation in production.
- Authentication flow for email/password, Google, and Apple; token storage guidance for secure client-side storage; refresh and logout flow.
- Request/response examples for all major user journeys.
- Standard headers: `Accept`, `Content-Type`, `Authorization: Bearer <access-token>`, and `Idempotency-Key` where required.
- Pagination, filtering, sorting, localized content, currency selection, and error handling conventions.
- Multipart upload examples for profile/book assets where permitted.
- Payment provider handoff rules: Flutter must never treat a client redirect as proof of payment; the backend/provider webhook is authoritative.
- Digital book access flow and safe handling of short-lived download URLs.
- A recommended Flutter networking structure (for example Dio or `package:http`) without adding Flutter dependencies to the backend solution.
- Example Dart snippets for a typed API client, bearer-token interceptor, refresh handling, and safe error mapping. Mark snippets as illustrative and keep them synchronized with the real API contract.
- A feature-to-endpoint mapping table so Flutter screens can be connected to the appropriate APIs.

For native Flutter Android/iOS applications, CORS is generally not the mechanism that authorizes API access. Configure CORS only for browser-based clients such as Flutter Web or an approved web frontend. Never use unrestricted wildcard origins with credentials.

## 10A.5 API testing and quality gates

Use several complementary levels of verification:

1. **Interactive exploration:** Scalar or Swagger UI for developers.
2. **Manual functional testing:** Postman collection and environment files.
3. **Automated API integration tests:** xUnit integration tests against a real SQL Server test database and the running ASP.NET Core test host.
4. **Repeatable collection execution:** Newman in local/CI workflows when useful.
5. **Contract checks:** Validate that the generated OpenAPI document and Postman collection reflect the implemented routes and schemas.
6. **Security tests:** Verify authorization boundaries, IDOR protection, rate limits, token rotation, webhook verification, and safe error responses.

For every endpoint, verify as applicable:
- Correct HTTP method and route.
- Authentication and permission requirements.
- Valid and invalid request payloads.
- Success and failure status codes.
- Response schema and serialization.
- Database side effects and transaction behavior.
- Pagination and filtering.
- Duplicate/retry behavior and idempotency.
- Ownership/tenant boundaries.
- No sensitive values in logs or responses.

Do not use EF Core InMemory as a substitute for SQL Server integration tests. Do not mark an endpoint tested unless the request was actually executed and its response/result inspected.

## 10A.6 API readiness and delivery checklist

Before declaring the backend ready for Flutter integration, deliver:
- Verified local API base URL and health endpoint.
- Verified OpenAPI JSON URL.
- Verified Scalar/Swagger UI URL.
- Complete versioned endpoint inventory with HTTP methods and authentication requirements.
- Importable Postman collection and environment templates.
- Postman test workflow and execution instructions.
- `FLUTTER_API_INTEGRATION.md`.
- Example safe development account/bootstrap instructions, if a development account is needed. Never commit default production credentials.
- A clear list of endpoints/integrations not yet available or requiring provider credentials.
- A release note documenting API version and breaking/non-breaking changes.

A URL must be reported as **verified** only after a real HTTP request confirms it. If the project has not been deployed, provide the configured local URL and explicitly label remote development/staging/production URLs as pending configuration.


------------------------------------------------------------------------

# 11. Security Requirements

Implement and test the following:

1.  HTTPS in deployed environments.
2.  Strong Identity password policy and secure password hashing.
3.  JWT validation and refresh-token rotation/reuse detection.
4.  Role/permission-based authorization.
5.  Rate limiting for login, registration, OTP, social login, checkout,
    contact form, downloads, and sensitive admin endpoints.
6.  CORS allow-list for known clients; do not use unrestricted wildcard
    origins with credentials.
7.  Secure headers and appropriate production configuration.
8.  Input validation and output encoding where relevant.
9.  Parameterized EF Core queries; no unsafe raw SQL.
10. Upload validation, malware scanning integration point, file size
    limits, and private storage.
11. Payment webhook signature verification and replay protection.
12. Idempotency for checkout, payments, refunds, and webhook events.
13. Inventory concurrency control and transaction boundaries.
14. Audit logs for sensitive admin actions.
15. Secrets managed through environment variables or a secret manager.
16. PII minimization, retention rules, and redacted logs.
17. Account enumeration protections.
18. Prevent insecure direct object references (IDOR): always scope
    customer queries by authenticated user ID.
19. Avoid mass assignment: map only allowed DTO properties.
20. Production database account uses least privilege.
21. Backups and tested restore process.
22. Dependency vulnerability checks and regular updates.

Security-sensitive operations must have tests proving unauthorized users
cannot access other users' data.

------------------------------------------------------------------------

# 12. Performance and Reliability

-   Add indexes for common lookup paths: normalized email, slug, ISBN,
    SKU, category, product type, active/published flags, order number,
    user/order relationship, payment provider references, coupon code,
    and foreign keys.
-   Use composite indexes based on actual query patterns; verify with
    query plans.
-   Use projections and pagination.
-   Avoid N+1 queries.
-   Avoid unbounded `Include` graphs.
-   Cache public catalog/home data where useful; invalidate cache on
    admin updates.
-   Never cache user-specific or authorization-sensitive responses in
    shared cache without correct isolation.
-   Use background jobs for email, notifications, abandoned reservation
    cleanup, and non-critical reporting tasks.
-   Make background jobs idempotent and retry-safe.
-   Use outbox pattern or equivalent reliable event dispatch for
    important post-transaction events.
-   Configure database connection pooling and health checks.
-   Add readiness/liveness checks.
-   Establish backup, restore, and migration procedures.
-   Measure before optimizing; do not add Redis or complex
    infrastructure without a demonstrated need.

------------------------------------------------------------------------

# 13. Testing Strategy

## 13.1 Unit tests

Test: - Money and currency calculations/rounding. - Coupon rules and
eligibility. - Tax/shipping calculation policies. - Order total
calculation. - Inventory reservation/release. - Order status
transitions. - OTP expiry, attempts, and one-time use. - Refresh-token
rotation and reuse detection. - Permission policies.

## 13.2 Integration tests

Test against a real Microsoft SQL Server test instance or a compatible disposable SQL Server
container where feasible. Do not assume EF Core InMemory behaves like SQL Server.

Test: - Migrations from an empty database. - Identity
registration/login. - Unique email and SKU constraints. - Cart ownership
and isolation. - Checkout transaction rollback. - Concurrent stock
reservation / overselling prevention. - Duplicate checkout
idempotency. - Payment webhook signature and duplicate event handling. -
Customer cannot read another customer's order/address/download. - Admin
permission enforcement. - Digital download entitlement validation.

## 13.3 API contract and Postman tests

-   Validate status codes and response schema.
-   Validate OpenAPI document generation and JWT Bearer security metadata.
-   Validate pagination, filtering, sorting, and documented error responses.
-   Validate that Postman collection requests match implemented endpoints.
-   Import the collection and environment JSON files in Postman as a release check.
-   Run the collection against the local/test API and inspect actual results.
-   Use Newman in CI where useful; store test reports as build artifacts.
-   Detect unintended OpenAPI contract changes and require review for breaking changes.

Never claim tests pass unless they were executed and the output was
inspected.

------------------------------------------------------------------------

# 14. Configuration and Environments

Provide: - `appsettings.json` with non-secret defaults only. -
`appsettings.Development.json` for local development only and without
committed credentials. - Environment variables / secret manager for
connection strings, JWT signing keys, email credentials, payment keys,
OAuth client secrets, storage credentials, and webhook secrets. -
Strongly typed options with startup validation. - Separate Development,
Testing, Staging, and Production configuration. - Production must not
use developer exception pages or test payment credentials. - Do not
automatically apply destructive migrations at application startup in
production. Use a controlled deployment migration step.

Suggested configuration sections (placeholders only):

``` json
{
  "ConnectionStrings": {
    "BookiaDatabase": "Server=localhost,1433;Database=BookiaDb;User Id=...;Password=...;Encrypt=True;TrustServerCertificate=True;"
  },
  "Jwt": {
    "Issuer": "",
    "Audience": "",
    "AccessTokenMinutes": 10,
    "RefreshTokenDays": 30
  },
  "Otp": {
    "Length": 6,
    "LifetimeMinutes": 5,
    "ResendCooldownSeconds": 60,
    "MaxAttempts": 5
  },
  "Commerce": {
    "DefaultCurrency": "EUR",
    "DefaultLanguage": "en"
  },
  "Storage": {
    "Provider": "LocalPrivate"
  },
  "Email": {
    "Provider": ""
  },
  "Payments": {
    "DefaultProvider": ""
  }
}
```

The example values are development starting points, not final business
policy. Do not put actual secrets in this file.

------------------------------------------------------------------------

# 15. Database Migrations, Seed Data, and Data Integrity

-   Use EF Core migrations for every schema change.
-   Generate migrations with the SQL Server provider selected and inspect the generated T-SQL before applying them to shared or production databases.
-   Use the EF Core SQL Server provider's migration history table and a controlled deployment migration step. Do not use MySQL-specific migration commands, SQL syntax, or schema assumptions.
-   Test migrations against the same SQL Server major version and compatibility level intended for deployment. A SQLite or EF Core InMemory test database is not a substitute for SQL Server integration tests.
-   Generate and inspect migrations; do not edit production schema
    manually without a documented migration.
-   Keep migrations deterministic and reversible where practical.
-   Add database constraints for unique identifiers and valid
    relationships.
-   Seed only essential reference data: roles, permissions, currencies,
    countries if a trusted dataset is available, and initial settings.
-   Do not seed fake books or fake customer accounts in production.
-   Seed operations must be idempotent.
-   Do not hard-code changing exchange rates, tax rates, or shipping
    rates.
-   Include a documented first-admin bootstrap procedure.
-   Use restrictive delete behavior for orders, payments, inventory
    transactions, and audit history. Prefer soft deactivation or
    archival for catalog records referenced by historical orders.
-   Preserve order item snapshots even if catalog products are later
    changed or deactivated.

------------------------------------------------------------------------

# 16. Background Jobs and Notifications

Use a background processing abstraction for: - Email verification
messages. - OTP delivery. - Order confirmation email. - Payment status
notifications. - Shipment updates. - Digital entitlement
notifications. - Expired inventory reservation cleanup. - Abandoned cart
reminders only if explicitly approved. - Scheduled exchange-rate updates
from a configured trusted source. - Report generation where needed.

Requirements: - Jobs must be retry-safe and idempotent. - Do not enqueue
a job before the database transaction has committed unless using an
outbox. - Store job status/diagnostics without logging secrets. - Add
retry/backoff and a dead-letter/manual recovery process where
supported. - Email failure must not silently roll back a completed
payment/order; provide retry and monitoring.

------------------------------------------------------------------------

# 17. Observability and Operations

Implement: - Structured Serilog logging. - Request correlation IDs /
trace IDs. - Health endpoint such as `/health`. - Separate readiness
checks for SQL Server, Redis (if enabled), and critical dependencies. - Safe
exception logging with redaction. - Metrics for request duration,
errors, checkout failures, payment outcomes, and background job failures
where feasible. - No passwords, OTPs, access tokens, refresh tokens,
payment credentials, or full sensitive payment payloads in logs. -
Document local startup, migration, test, and deployment commands.

------------------------------------------------------------------------

# 18. Docker and Local Development

Provide a development `docker-compose.yml` for Microsoft SQL Server 2025 Developer Edition and optional Redis. Use the official image `mcr.microsoft.com/mssql/server:2025-latest` (or a pinned supported 2025 GA tag), named volumes, a persistent data volume, and a health check that waits for SQL Server readiness. Set `ACCEPT_EULA=Y` and `MSSQL_SA_PASSWORD` through environment variables/secrets; never commit the password. Map port `1433` only for local development and do not expose production database services publicly. If the owner uses SQL Server 2022, use the corresponding official 2022 image tag instead.

Include: - `.env.example` with placeholders only. - `.gitignore` for
secrets, local databases, build outputs, and uploaded private files. -
README with prerequisites, setup, migration, run, test, and
troubleshooting instructions. - A development-only storage location
outside the public web root. - A clear distinction between local
development setup and production deployment.

Do not require Docker if the owner chooses a locally installed Microsoft SQL Server
instance; document both supported workflows.

------------------------------------------------------------------------

# 19. Development Roadmap --- Strict Phase-by-Phase Execution

**Important:** Implement only the current phase. After the phase is
complete, run its verification steps, report results in Arabic, and wait
for the owner's approval before continuing. Do not jump ahead.

## Phase 0 --- Workspace inspection and architecture plan

Deliver: - Environment inspection. - Proposed solution tree. -
Package/provider compatibility report. - Initial ER diagram and domain
boundaries. - Open questions and explicit assumptions. - No large-scale
code generation yet.

Acceptance: - Owner approves architecture and project structure. -
The official `Microsoft.EntityFrameworkCore.SqlServer` provider is verified compatible with EF Core 10 and the selected SQL Server version.

## Phase 1 --- Solution foundation

Implement: - Solution and projects. - Project references following Clean
Architecture. - Nullable reference types and common build settings. -
Dependency injection registration. - API startup and basic health
endpoint. - OpenAPI/Scalar setup. - Global exception handling and
response contract. - README and initial `.gitignore`.

Acceptance: - `dotnet build` succeeds. - API starts locally. - Health
endpoint responds. - OpenAPI document is generated. - No database
business modules yet.

## Phase 2 --- Microsoft SQL Server and persistence foundation

Implement: - SQL Server connection-string configuration and `UseSqlServer` registration. - EF Core DbContext. -
Entity base types/auditing strategy. - Initial identity and reference
entities as approved. - Fluent API configurations. - First migration. -
Docker Compose SQL Server option using the official Microsoft container image. - Database health check.

Acceptance: - Clean database can be created through migration. - API
connects to Microsoft SQL Server. - Constraints and indexes are inspected. -
Integration test proves persistence works.

## Phase 3 --- Identity and authentication

Implement: - Custom Identity user and Identity schema. - Registration,
login, email verification. - JWT access tokens. - Hashed rotating
refresh tokens. - Logout and session revocation. - Forgot-password OTP,
verification, reset. - Rate limiting and auth validation. -
Role/permission seed and secure admin bootstrap.

Acceptance: - Auth integration tests pass. - OTP is never stored
plaintext. - Refresh-token reuse is detected. - Customer cannot access
protected admin endpoints.

## Phase 4 --- External identity providers

Implement: - Google token validation. - Apple token validation. -
Account linking rules. - Configuration and setup documentation. - Tests
using provider test tokens/mocks as appropriate.

Acceptance: - Invalid, expired, wrong-audience, and untrusted tokens are
rejected. - No provider secret is committed. - Real provider activation
is clearly marked as requiring owner credentials/configuration.

## Phase 5 --- Catalog and home APIs

Implement: - Categories, authors, publishers, books, variants, images. -
Localization structure. - Banners and home sections. - Search,
filtering, sorting, pagination. - Best sellers/new releases. - Public
catalog caching only if justified.

Acceptance: - Catalog endpoints work against Microsoft SQL Server. - Search and filters
are validated. - No EF entity is returned directly. - Admin catalog
permissions are enforced.

## Phase 6 --- Wishlist and cart

Implement: - Wishlist and item management. - Authenticated cart. -
Quantity validation. - Server-side price calculation. - Coupon
application/removal preview. - Cart ownership checks.

Acceptance: - User isolation tests pass. - Duplicate items are handled
correctly. - Client cannot manipulate prices or totals.

## Phase 7 --- International commerce foundation

Implement: - Countries, regions, currencies. - Currency pricing strategy
and exchange-rate snapshots. - Tax calculation
abstraction/configuration. - Shipping zones, methods, rates, and
quotes. - Address validation model. - Currency rounding tests.

Acceptance: - Multi-currency responses are consistent. - Historical
order calculation design is documented. - Digital-only carts do not
incur physical shipping. - No fabricated exchange rates or tax rules.

## Phase 8 --- Checkout, orders, and inventory

Implement: - Checkout quote. - Idempotent place-order workflow. - Order
and order item snapshots. - Inventory reservations and ledger. - Order
status history. - Cancellation rules. - Shipment model and admin
workflow.

Acceptance: - Checkout is transactional. - Concurrent requests cannot
oversell stock. - Failed checkout rolls back correctly. - Duplicate
requests do not create duplicate orders.

## Phase 9 --- Payment integrations

Implement: - Payment abstractions and state machine. - COD workflow. -
Bank transfer workflow and reconciliation. - Selected card provider
adapter. - PayPal adapter. - Supported wallet methods through configured
providers. - Webhook signature verification and idempotency. - Refund
workflow.

Acceptance: - No client action can mark payment paid. - Duplicate
webhooks are safe. - Payment failure does not grant digital
entitlement. - Real payment methods remain disabled until merchant
credentials and provider approval are configured.

## Phase 10 --- Digital books

Implement: - Private digital storage abstraction. - Digital asset
metadata and versioning. - Entitlement creation/revocation. - Secure
download/streaming. - Download rate/limit controls and event logs.

Acceptance: - Unauthorized users cannot access a file even if they know
its ID. - Expired/revoked entitlements are denied. - No permanent public
file URL is returned.

## Phase 11 --- Profile, notifications, support, and content

Implement: - Profile updates and avatar storage. - User addresses. -
Notifications and preferences. - FAQs, contact form, content pages. -
Email/background jobs.

Acceptance: - Users can access only their own private data. -
Email/background failures are logged and retryable. - Content is
localized where configured.

## Phase 12 --- Admin APIs and analytics

Implement: - Admin catalog, users, roles/permissions, orders, inventory,
coupons, shipping, content, settings. - Dashboard summary and reports. -
Audit logs. - Strict policy checks.

Acceptance: - Every admin endpoint has explicit authorization. -
Privilege escalation tests pass. - Sensitive actions create audit
entries. - Reports define currency conversion semantics.

## Phase 13 --- Hardening and release readiness

Implement: - Full unit/integration/contract tests. - Security review. -
Dependency vulnerability scan. - Performance review and query indexes. -
Production configuration and deployment documentation. - Backup/restore
runbook. - OpenAPI review and final README.

Acceptance: - Release build succeeds. - Tests execute and results are
recorded. - No secrets in repository. - Deployment and rollback steps
are documented. - Known limitations and integrations requiring
credentials are listed.



## Phase 14 --- API publication, Postman, and Flutter handoff

This phase is mandatory before declaring the backend ready for integration by the Flutter application. It does not create the Flutter frontend; it prepares and verifies the backend contract and integration assets.

Implement and deliver:
- Final OpenAPI v1 document generated from the implemented API.
- Scalar or Swagger UI with JWT Bearer authorization support.
- Complete endpoint catalogue with methods, routes, request DTOs, response DTOs, auth requirements, and permissions.
- Importable Postman collection organized by feature.
- Local and Development Postman environment templates with placeholders and no secrets.
- Postman scripts for token/ID capture and meaningful assertions.
- Positive and negative API test workflows.
- Optional Newman execution command and CI integration.
- `docs/api/FLUTTER_API_INTEGRATION.md` with environment/base URL guidance, device networking notes, authentication, token refresh, error handling, pagination, uploads, payments, digital downloads, and Dart examples.
- API release notes and versioning policy.
- Verified local health, OpenAPI, and API explorer URLs. Remote URLs are included only after deployment and HTTP verification.

Acceptance:
- OpenAPI JSON is valid and reflects the actual running API.
- Postman collection and environments import successfully.
- Core user journeys execute successfully against the test environment.
- Security/negative tests demonstrate that unauthorized access is rejected.
- SQL Server integration tests pass against the configured SQL Server version.
- Flutter integration guide matches the actual API contract.
- Every reported URL is labeled verified or pending; no invented live URLs.
- Owner receives the exact files, commands, and steps needed to test the APIs and connect Flutter.

------------------------------------------------------------------------

# 20. Definition of Done for Every Phase

A phase is complete only when all applicable items are satisfied:

-   Code follows the agreed architecture.
-   Build succeeds with no unexplained errors.
-   Tests are written and executed.
-   API contract is documented and OpenAPI is updated.
-   Relevant Postman requests/tests are updated when endpoints change.
-   Validation and authorization are implemented.
-   Database changes are represented by migrations.
-   No secrets or sensitive data are committed or logged.
-   Error handling is consistent.
-   Files changed are listed.
-   Commands executed and actual outcomes are reported.
-   Remaining limitations are disclosed.
-   Owner has reviewed and approved moving to the next phase.

Do not mark a feature "complete" merely because files were generated.

------------------------------------------------------------------------

# 21. Initial Assumptions and Items Requiring Later Business Decisions

Do not block the architecture on details that can be configured later.
Record these as decisions to confirm before enabling the relevant
feature:

1.  Legal business entity and merchant account country.
2.  Supported countries at launch and restricted destinations.
3.  Whether prices are independently maintained per currency or
    converted from a base currency.
4.  Currency conversion source and update schedule.
5.  Tax calculation provider/rules and invoice requirements by
    jurisdiction.
6.  Shipping carriers, zones, rates, and delivery estimates.
7.  Card payment provider and PayPal merchant setup.
8.  Which local digital wallets are required in each country.
9.  Bank transfer verification process.
10. COD availability by country/region and risk policy.
11. Digital file formats, licensing rights, DRM/watermarking policy, and
    download limits.
12. Returns/refunds policy for physical and digital goods, reviewed for
    each applicable jurisdiction.
13. Supported UI/content languages and fallback rules.
14. Review moderation policy.
15. Guest checkout/cart support (first release assumes authenticated
    cart and checkout unless owner approves otherwise).

Use configurable abstractions and feature flags so these decisions do
not require a complete redesign.

------------------------------------------------------------------------

# 22. Final Instruction

Start with **Phase 0 only**. Inspect the workspace and environment,
verify .NET 10 / EF Core 10 / Microsoft SQL Server provider compatibility, propose the
solution structure, and prepare the initial ER diagram and architecture
decisions.

Then stop and present the findings in Arabic for approval.

**Do not begin Phase 1 or generate the full codebase until the owner
explicitly approves Phase 0.**

The goal is a secure, maintainable, testable, international Bookia
backend---not the maximum number of generated files.

After all implementation phases are approved and completed, Phase 14 must produce the verified API handoff package: OpenAPI, Scalar/Swagger access, Postman collection/environments, and the Flutter API integration guide. Do not invent deployed URLs; verify every URL with an actual HTTP request and clearly label anything not yet deployed as pending.

Maintain API documentation and the Postman collection incrementally as endpoints are implemented; do not wait until the end to document undocumented routes.
