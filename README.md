# Clean Architecture Blazor Server Application Template

[![Build](https://github.com/neozhu/CleanBlazorServerPro/actions/workflows/dotnet.yml/badge.svg)](https://github.com/neozhu/CleanBlazorServerPro/actions/workflows/dotnet.yml)
[![CodeQL](https://github.com/neozhu/CleanBlazorServerPro/actions/workflows/codeql-analysis.yml/badge.svg)](https://github.com/neozhu/CleanBlazorServerPro/actions/workflows/codeql-analysis.yml)
[![Docker Image CI](https://github.com/neozhu/CleanBlazorServerPro/actions/workflows/docker-image.yml/badge.svg)](https://github.com/neozhu/CleanBlazorServerPro/actions/workflows/docker-image.yml)


> A production-ready Blazor Server application template built on Clean Architecture principles, offering advanced code generation, AI-assisted development workflows, and enterprise-grade capabilities for building scalable and maintainable systems.


## 🎯 Overview

This repository provides a **production-grade Blazor Server solution template** designed in strict accordance with **Clean Architecture principles** and modern **enterprise application standards**.

Built on **.NET 11**, the template demonstrates a **well-structured, scalable, and maintainable architecture** for developing complex business systems. It integrates **advanced code generation capabilities**, **AI-assisted development workflows**, and **specification-driven design patterns**, enabling teams to accelerate development while preserving architectural consistency and code quality.

The solution is intended to serve both as a **reference implementation** for Blazor Clean Architecture best practices and as a **ready-to-use foundation** for enterprise-level applications that require long-term maintainability, extensibility, and high development efficiency.




### Key Features

- **🏗️ Clean Architecture**: Strict layer separation with dependency inversion
- **🎨 Modern UI**: Beautiful, responsive interface built with MudBlazor
- **⚡ Real-time Communication**: SignalR integration for live updates
- **🔐 Enterprise Security**: Multi-factor authentication, role-based access control
- **🌐 Multi-tenancy**: Built-in tenant isolation and management
- **📊 Advanced Data Grid**: Sorting, filtering, pagination, and export capabilities
- **🎨 Code Generation**: Visual Studio extension for rapid development
- **🐳 Docker Ready**: Complete containerization support
- **📱 Progressive Web App**: PWA capabilities for mobile experience

## 🌟 Live Showcase

Experience the application in action:

[![Blazor Studio application demo](doc/blazor-studio-showcase.png)](https://www.youtube.com/watch?v=hCsHSNAs-70)

**Live Demo**: [architecture.blazorserver.com](https://architecture.blazorserver.com/)

### Featured Projects Built with This Template

[![Fabric Quotation](doc/fabric-quotation-showcase.png)](https://fabric-quotation.blazorserver.com/)

**Fabric Quotation** is a modern textile quotation management platform for coordinating product structures, price books, business partners, quotation workflows, and approvals in one place. Built with this Clean Architecture Blazor Server template, it demonstrates how the foundation can support a polished, data-rich business application.

**[Explore the Live Demo](https://fabric-quotation.blazorserver.com/)**

[![HSE Management System](doc/hse-management-showcase.png)](https://hse.blazorserver.com/)

**HSE Management System** is a workflow-driven operations platform for managing permits to work, visitor and gate-pass requests, access control, and task approvals.

**[GitHub](https://github.com/neozhu/workflow)** | **[Explore the Live Demo](https://hse.blazorserver.com/)**

[![Digital Product Passport](doc/digital-product-passport-showcase.png)](https://materialpassport.blazorserver.com/)

**EU Digital Product Passport** helps teams structure product material data, manage passport content, and prepare traceable digital product records through a clear, guided workflow.

**[Explore the Live Demo](https://materialpassport.blazorserver.com/)**

[![HR Cloud](doc/hrhub-marketing.png)](https://hrcloud.blazorserver.com/)

**HR Cloud (HRHub)** is a labor outsourcing HR service platform connecting employers, suppliers, and HR teams. It integrates employee management, device-based attendance tracking, shift-based work hours, and automated monthly billing in one workflow.

**[GitHub](https://github.com/neozhu/hrhub)** | **[Explore the Live Demo](https://hrcloud.blazorserver.com/)**

[![Visitor Training](doc/visitorTraining.png)](https://visitor-training-client.blazorserver.com/)

**Visitor Training** provides a visitor-facing training client and a management portal.

**[Training Client](https://visitor-training-client.blazorserver.com/)** | **[Management Portal](https://visitor-training.blazorserver.com/)**

## 🛠️ Technology Stack

| Layer | Technologies |
|-------|-------------|
| **Frontend** | Blazor Server, MudBlazor, SignalR |
| **Backend** | .NET 11, ASP.NET Core, Mediator, FluentValidation |
| **Database** | Entity Framework Core, MSSQL/PostgreSQL/SQLite |
| **Authentication** | ASP.NET Core Identity, OAuth 2.0, JWT |
| **Caching** | FusionCache, Redis |
| **Background Processing** | Hosted services, in-memory queues |
| **Testing** | xUnit, FluentAssertions, Moq |
| **DevOps** | Docker, GitHub Actions |

## 🏗️ Architecture Overview

The diagram shows runtime calls and domain model usage. Application calls Infrastructure implementations through Application-owned interfaces; these arrows do not represent compile-time project references.

![CleanBlazorServerPro architecture: Blazor UI, Application use cases, Domain models, and Infrastructure adapters](doc/architecture.svg)

[Download the interactive Archify diagram](doc/architecture.html) and open it locally to inspect source references, switch themes, and export images. 

### Layer Responsibilities

- **Domain**: Core business entities and rules (no dependencies)
- **Application**: Business logic, interfaces, and DTOs
- **Infrastructure**: External concerns (database, email, file system)
- **Server.UI**: Blazor components and user interface

## 🧩 Dynamic Fields Architecture

The dynamic-fields subsystem adds template-driven attributes to selected business entities without adding entity-specific columns for every custom field. `Product` is the reference implementation, and the same building blocks can be reused by future entities such as `Contract` or `Asset`.

### Model

```text
FieldGroupTemplate
└── FieldSection
    └── FieldSectionItem ──> FieldDefinition
                               (type, label, limits, regex, unit, picklist)

ExtensibleEntity
└── FieldGroupInstance ──> FieldGroupTemplate
    └── FieldValue ──────> FieldDefinition
```

The model separates field metadata from record values:

- `FieldDefinition` describes a reusable field and its validation metadata.
- `FieldGroupTemplate` organizes definitions into ordered sections and determines which fields apply to a business record.
- `FieldGroupInstance` binds one extensible business record to one template.
- `FieldValue` stores one normalized string value for one definition.
- `ExtensibleEntity` exposes the optional `DynamicFields` navigation used by supported business entities.

`ExtensibleEntity` uses EF Core table-per-type (TPT) mapping. `FieldGroupInstance.Id` is both its primary key and a foreign key to `ExtensibleEntity.Id`, which enforces at most one dynamic-field instance per business record while preserving normal EF navigation properties and referential integrity.

```csharp
public abstract class ExtensibleEntity : BaseAuditableEntity
{
    public FieldGroupInstance? DynamicFields { get; set; }
}

public class Product : ExtensibleEntity
{
    // Product fields...
}
```

### Layer Responsibilities and Data Flow

1. The business module selects a trusted template code, such as `ProductDynamicFields.DefaultTemplateCode`.
2. Application loads the complete template, including sections, items, and definitions.
3. `DynamicFieldsEditor` renders the template and delegates each typed control to `DynamicFieldInput`.
4. The command submits `FieldValueDto` values identified by `FieldDefinitionId`; submitted definition metadata and row IDs are not authoritative.
5. `FieldGroupInstanceSynchronizer` validates the complete value set against the database-loaded template, normalizes values, and updates the owner's entity graph.
6. The command handler saves fixed fields and dynamic fields in one `SaveChangesAsync` operation.

The reusable synchronizer does not select templates, query the database, start transactions, or save changes. Those responsibilities remain in the business command handler. It validates required fields, length and regex rules, numeric ranges, dates, Booleans, and single/multiple picklists before mutating the graph.

Supported values are stored in culture-independent formats:

| Field type | Stored representation |
|------------|-----------------------|
| String | Trimmed string or `null` |
| Integer | Invariant integer string |
| Number | Invariant decimal string |
| DateOnly | `yyyy-MM-dd` |
| DateTime | `yyyy-MM-dd HH:mm:ss` |
| Boolean | `true` or `false` |
| Single picklist | Selected option |
| Multiple picklist | JSON string array |

### Extending Another Entity

Use the following steps to add dynamic fields to another business entity. Keep template selection inside that entity's Application feature; do not add entity-specific foreign keys or type switches to `FieldGroupInstance`.

1. Inherit from `ExtensibleEntity`:

   ```csharp
   public class Contract : ExtensibleEntity
   {
       public string ContractNumber { get; set; } = null!;
       public DateOnly EffectiveDate { get; set; }
   }
   ```

2. Keep the entity's normal EF configuration and add a migration. The existing TPT and shared-primary-key configurations provide the dynamic-fields relationship.

3. Define the module-owned template policy:

   ```csharp
   public static class ContractDynamicFields
   {
       public const string DefaultTemplateCode = "contract-attributes";
   }
   ```

4. Create or seed the corresponding `FieldGroupTemplate`, sections, items, and definitions through the existing management module.

5. In create/update handlers, load the authoritative template and the owner's current dynamic values, then call the shared synchronizer before the handler's single save:

   ```csharp
   var result = new FieldGroupInstanceSynchronizer()
       .Synchronize(contract, template, request.DynamicFieldValues);

   if (!result.Succeeded)
       return await Result<int>.FailureAsync(result.ErrorMessage);

   await context.SaveChangesAsync(cancellationToken);
   ```

6. Reuse `GetFieldGroupTemplateByCodeQuery`, `FieldValueDto`, `DynamicFieldsEditor`, and `DynamicFieldInput` in the entity form. The reusable components contain no Product-specific template code.

7. Add tests for create, update, required/invalid values, foreign or duplicate definition IDs, template mismatch, and atomic persistence.

For the complete design decisions and Product example, see [Extensible Entity Dynamic Fields Design](docs/superpowers/specs/2026-08-22-extensible-entity-dynamic-fields-design.md) and [Product Dynamic Fields Editor Design](docs/superpowers/specs/2026-08-23-product-dynamic-fields-editor-design.md).

 
### 📋 Development Workflow

The project includes a comprehensive [Development Workflow](docs/) with:

- **Task Management**: Structured approach to feature development
- **Code Review Guidelines**: Quality assurance processes
- **Testing Strategies**: Unit and integration testing patterns
- **Deployment Procedures**: CI/CD pipeline configurations

## 🚀 Quick Start

### Prerequisites

- [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0)
- [Visual Studio 2026 (18.12 or later)](https://visualstudio.microsoft.com/) or [Rider](https://www.jetbrains.com/rider/)
- [Docker Desktop](https://www.docker.com/) (optional)

### Installation

1. **Install the Template**
   ```bash
   dotnet new install CleanArchitecture.Blazor.Solution.Template
   ```

2. **Create New Project**
   ```bash
   dotnet new ca-blazorserver-sln -n YourProjectName
   cd YourProjectName
   ```

3. **Setup Database**
   ```bash
   dotnet ef database update --project src/Migrators/Migrators.MSSQL
   ```

4. **Run the Application**
   ```bash
   dotnet run --project src/Server.UI
   ```

5. **Access the Application**
   - Navigate to `https://localhost:7152`
   - Login with default credentials (see documentation)

### 🐳 Docker Deployment

**Run with configured database provider (In-Memory removed)**:
```bash
docker run -p 8443:443 \
  -e DatabaseSettings__DBProvider=mssql \
  -e DatabaseSettings__ConnectionString="Server=127.0.0.1;Database=BlazorDashboardDb;User Id=sa;Password=<YourPassword>;MultipleActiveResultSets=true;Encrypt=false;TrustServerCertificate=false" \
  blazordevlab/cleanarchitectureblazorserver:latest
```

**Production Setup (docker compose)**:
```bash
docker-compose up -d
```

See [Docker Setup Documentation](#docker-setup-for-blazor-server-application) for detailed configuration.

## 📚 Documentation

- **[Architecture Guide](docs/)**: Detailed architecture explanation
- **[Development Workflow](docs/)**: Step-by-step development process
- **[API Documentation](docs/)**: Complete API reference
- **[Deployment Guide](docs/)**: Production deployment instructions
- **[Contributing Guidelines](CONTRIBUTING.md)**: How to contribute to the project

## 🔧 Code Generation

Accelerate development with the Visual Studio extension:

- **[CleanArchitecture CodeGenerator](https://github.com/neozhu/CleanArchitectureCodeGenerator)**
- Automatically generates layers for new entities
- Maintains architectural consistency
- Reduces boilerplate code by 80%

<div><video controls src="https://user-images.githubusercontent.com/1549611/197116874-f28414ca-7fc1-463a-b887-0754a5bb3e01.mp4" muted="false"></video></div>

## 🗄️ Database Support

| Database | Provider Name | Status |
|----------|---------------|---------|
| SQL Server | `mssql` | ✅ Fully Supported |
| PostgreSQL | `postgresql` | ✅ Fully Supported |
| SQLite | `sqlite` | ✅ Fully Supported |

Set `DatabaseSettings:DBProvider` in `appsettings.json`. The connection string contains the database password, so keep it out of `appsettings.json`. The app refuses to start without one.

For development, put it in user secrets:

```bash
dotnet user-secrets set "DatabaseSettings:ConnectionString" "Server=localhost;Database=TrdBxDbase;User Id=postgres;Password=<password>;Port=5432" --project src/Server.UI
dotnet user-secrets set "Wialon:Token" "<wialon-token>" --project src/Server.UI
```

User secrets are only read when `ASPNETCORE_ENVIRONMENT` is `Development` (the default with `dotnet run`). On a server, set the environment variables `DatabaseSettings__ConnectionString` and `Wialon__Token` instead (in Docker: `DB_CONNECTION_STRING` and `WIALON_TOKEN`, see `docker-compose.yml`).

### Integration tests

`tests/Application.IntegrationTests` needs a PostgreSQL server and **deletes every row in its database between tests**. It only runs on a database whose name ends with `_test`. Create the test login once; the tests create and migrate the database themselves:

```bash
sudo -u postgres psql -c "CREATE ROLE trdbx_test LOGIN CREATEDB PASSWORD 'trdbx_test'"
dotnet test tests/Application.IntegrationTests
```

To use another server, set `TRDBX_TEST_DatabaseSettings__ConnectionString`. The tests ignore the app's own `DatabaseSettings__ConnectionString`.

### Backup and restore

**Local Data → Backup & Restore** (`/pages/TrdBx/MyData/Local/RestoreBackup`) creates, restores and deletes PostgreSQL backups with `pg_dump` and `pg_restore`, which must be installed on the app server. The page needs the `Permissions.RestoreBackup.*` permissions (View, Backup, Restore, Delete), which the commands also check themselves.

- A restore asks you to type the backup name, checks the file, saves a safety backup named `PreRestore-<date>-<time>`, then restores in one transaction. If anything fails, the database keeps its current data. Afterwards the cache is cleared; reload open pages.
- A daily backup named `Daily-<date>-<time>` runs as the Hangfire job `daily-database-backup` (see `/jobs`).
- Automatic backups (`Daily-` and `PreRestore-`) older than `RetentionDays` are deleted, always keeping the newest `KeepAtLeast`. Backups you create by hand are never deleted automatically.
- Set `CopyToPath` to a folder on another disk or machine (a mounted network share or USB drive) to copy every new backup there. Deleting a backup on the page does not delete its copy.

```json
"DatabaseSettings": {
  "BackupSettings": {
    "Path": "Backups",
    "RetentionDays": 30,
    "KeepAtLeast": 3,
    "CopyToPath": "",
    "DailyBackupEnabled": true,
    "DailyBackupCron": "0 2 * * *"
  }
}
```

`DailyBackupCron` is a cron expression in the server's local time (the default is every day at 02:00).

## 🔐 Authentication Providers

Configure OAuth providers in `appsettings.json`:

- **Microsoft**: [Setup Guide](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/social/microsoft-logins)
- **Google**: [Setup Guide](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/social/google-logins)
- **Facebook**: [Setup Guide](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/social/facebook-logins)
- **Twitter**: [Setup Guide](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/social/twitter-logins)

## 🛰️ Wialon Integration

The `Wialon` section configures the Wialon CMS connection (`BaseUrl`, `Token`, keep-alive and retry settings). Keep `Token` in user secrets or the `Wialon__Token` environment variable (see Database Support above), not in `appsettings.json`. Monitor the session and change the token at runtime on **Online Data → Wialon Settings & Health** (`/pages/TrdBx/MyData/Online/WialonSettings`). That page requires the `Permissions.WialonSettings.View` permission, and changing the session or token requires `Permissions.WialonSettings.Manage`. Grant both to roles on the Roles page.

If Wialon rejects the token (for example `INVALID_AUTH_TOKEN`, error 8), the app stops retrying logins with it and alerts users who have the Manage permission. To renew the token automatically instead, set CMS credentials. Keep them in user secrets or environment variables, not in `appsettings.json`:

```bash
dotnet user-secrets set "Wialon:Username" "<cms-user>" --project src/Server.UI
dotnet user-secrets set "Wialon:Password" "<cms-password>" --project src/Server.UI
```

The app makes at most one renewal attempt every `Wialon:TokenRefreshCooldownMinutes` (default 10). A token changed on the page or renewed automatically is only used until the app restarts. To keep it, update `Wialon:Token` in user secrets or the environment.

### Passwords of new customer users

A new customer's Wialon user gets the password `<prefix><user name>`. The prefix is a secret: keep it in user secrets, or on a server in the `Wialon__CustomerPasswordPrefix` environment variable (in Docker: `WIALON_CUSTOMER_PASSWORD_PREFIX`), not in `appsettings.json`:

```bash
dotnet user-secrets set "Wialon:CustomerPasswordPrefix" "<prefix>" --project src/Server.UI
```

Restart the app after changing it. Without a prefix, new Wialon users are not created and the customer setup reports why; set it, then sync the customer to Wialon again. Existing Wialon users keep their passwords. Anyone who knows their own initial password can work out the prefix, so change each password in the Wialon CMS when handing the account over.

### Wialon access rights

**Online Data → Wialon Access Rights** (`/pages/TrdBx/MyData/Online/WialonAccessRights`) sets the rights customers' Wialon users get. It uses the same `WialonSettings` permissions (View to see it, Manage to change it). Apply the `WialonAccessRights` migration first; the presets and rules are seeded at startup.

- **Presets** are named access masks per item type (resource/account, user, unit, unit group, route). "No access" starts at 0 and "Full access" at Wialon's all-rights value; the others start without a mask. Set a mask by ticking the item type's standard and special access rights (the lists in `BLogic/AccessRightPresetMaskSet`, with the bit values from Wialon's `core/check_items_billing` documentation), or import it with **Import from Wialon**: the rights an existing user already has on an item (for example user `Auc.Con` on the account `AucCo`).
- **Rules** say which preset the parent's and children's users get on the account, the shared reports resource (`Wialon:SharedReportsResourceName`, default `0-Major-SharedReportsRes`), sub users, unit groups and units. A rule whose preset has no mask is skipped.

The rules are applied when a customer is set up on Wialon and whenever a unit is synced to Wialon (install, transfer, replace, reassign, Sync Unit). To apply changed rules to existing customers, use the **Apply** tab.

## 🌍 Translations

The English text is the key, and a text without a translation is shown in English. Every new text a user can read needs an entry in the `ar-LY` resource file:

- **Pages and handlers** use `IStringLocalizer<T>`. The file is `Resources/<namespace after the project name>/<Class>.ar-LY.resx` in the project that has the class.
- **Command results, validation messages, enum names and report text** use `AppText.Get("...")` and `value.GetLocalizedName()`. The file is `src/Application/Resources/Constants/AppText.ar-LY.resx`. Use `LocalizedText` for text kept in a shared cache.
- **MudBlazor's own text** is in `src/Server.UI/Resources/Components/MudBlazorText.ar-LY.resx`.
- **Emails**: `Resources/EmailTemplates/<template>_ar.cshtml` is used instead of `<template>.cshtml` when the current language is Arabic.
  Preview them in both languages with sample data on **System → Email Templates** (`/pages/system/email-templates`, permission `Permissions.EmailTemplates.View`).
- **Android SMS gateway**: `mobile/SmsGateway/app/src/main/res/values-ar`.

Excel import accepts column headers in English or in any supported language.

**Dates** are written `yyyy-MM-dd` in every language (`DateFormats` in `src/Application/Common/Constants`). The supported languages carry this as their short date, so a date without an explicit format follows it. Next to Arabic text, wrap a date in `<bdi dir="ltr">` or use `DateFormats.InText(...)`, otherwise its parts are shown in reverse order. Read dates from imported Excel rows with `DateFormats.ParseCell`.

**Right-to-left.** The page direction follows the language (`dir` in `App.razor`, `MudRTLProvider` in `MainLayout.razor`), so Arabic is shown right-to-left. In new markup use the classes `ms-*`/`me-*`/`ps-*`/`pe-*` instead of `ml-*`/`mr-*`/`pl-*`/`pr-*`, and `start`/`end` instead of `left`/`right` in CSS. Give icons that mean "next" or "back" the class `rtl-flip`. Time charts keep `dir="ltr"`.

## 🚚 Tracked asset numbers

The code, plate number and serial number of a tracked asset are optional, but two assets cannot have the same one. Blank values are saved as null, and an import is refused as a whole when any value is already used. The `UniqueTrackedAssetIdentifiers` migration (PostgreSQL) cleans the saved values and creates the unique indexes; it stops without changing anything if two assets still share a value, so correct those first.

A tracking unit's serial number (`SNo`) and a SIM card's number are required and also unique (migration `UniqueUnitAndSimCardNumbers`). Their imports skip numbers that are already saved, and refuse the whole file when a number is missing or repeated in it.

## 🔑 Login history

**Authorization → Login History** (`/pages/identity/loginaudits`, permission `Permissions.LoginAudits.View`, granted to the Admin role at startup) lists every sign-in and failed attempt with its time, IP address, browser and provider. Recording starts with the `LoginAudits` migration (PostgreSQL); earlier sign-ins are not known. An attempt with a user name that does not exist is shown as "Unknown user": what was typed is not saved, because people sometimes type their password there. Rows are kept until you delete them.

## 📱 SMS Gateway

SMS are sent and received through an Android phone running the SMS gateway app in [`mobile/SmsGateway`](mobile/SmsGateway/README.md), which has an HTTP API (`/status`, `/send`, `/inbox`, `/outbox`, `/webhook`). The `SmsGateway` section of `appsettings.json` only seeds the settings on first run; after that they live in the database and are changed on **SMS Gateway Settings** (`/pages/TrdBx/SmsGatewaySettings`, permission `Permissions.SmsMessages.UpdateSettings`). The API key and webhook secret are write-only there: leave a field empty to keep the saved value. The API key must match the one set in the phone app (Wi-Fi and USB settings each have one); with a key set the phone answers `401` to any call without it.

- **Receiving.** With *Check the phone's inbox regularly* on, a background service polls `/inbox` and also joins the parts of long SMS. Optionally the phone can push each message to `POST /api/sms/webhook`: set *Webhook URL* to a URL of this app the phone can reach, ending in `/api/sms/webhook`, and a *Webhook secret*. The phone must sign each call with an `X-Signature` header (hex HMAC-SHA256 of the body, keyed with the secret). Calls without a valid signature are refused, and without a saved secret the webhook is not registered with the phone. The phone app (targetSdk 35, no cleartext permission) can only call an `https` URL, and it does not retry a failed call, so keep polling on as the fallback.
- **Long SMS** are stored as parts and joined when every part has arrived within the *Assembly window*. Parts that never complete are deleted after the *Orphan threshold*, which must be at least the assembly window. Duplicates are recognised by the gateway's message id and the phone's timestamp, so a sender reusing a concatenation reference, or the gateway app being reinstalled, does not lose messages.
- **Sending** (**SMS Messages** page, and **Send config** on Tracking Units, which texts an SMS config template to the unit's SIM) stores the message, hands it to the phone and stores the outcome. *Accepted* means the phone took the message. The phone then reports *Sent* or *Failed*, and *Delivered* or *Failed* (not delivered) when the network returns a delivery report; the server reads these from `/outbox` while polling is on, and the phone also pushes them to the webhook. Messages sent through a gateway app older than this version stay *Accepted*. The SIM chosen when sending must exist on the phone, or the send fails. A *Failed* or *Unknown* message, or one stuck in *Queued* for 10 minutes, can be resent once; the retry is a new message linked to the original.

Apply the `SmsFixes` and `SmsDeliveryReports` migrations (PostgreSQL) before running this version. They change the duplicate-detection indexes, mark existing inbound messages as *Received*, and index the message reference that send results are matched on. Install the matching build of the phone app as well.

## 🚀 Docker Setup for Blazor Server Application

### Pull the Docker Image

```bash
docker pull blazordevlab/cleanarchitectureblazorserver:latest
```

### Run the Docker Container

For Development:
```bash
docker run -p 8443:443 -e ASPNETCORE_ENVIRONMENT=Development -e ASPNETCORE_HTTPS_PORTS=443 \
  -e DatabaseSettings__DBProvider=mssql \
  -e DatabaseSettings__ConnectionString="Server=127.0.0.1;Database=BlazorDashboardDb;User Id=sa;Password=<YourPassword>;MultipleActiveResultSets=true;Encrypt=false;TrustServerCertificate=false" \
  blazordevlab/cleanarchitectureblazorserver:latest
```

For Production (Persistent Database and SMTP Configuration):
```bash
docker run -d -p 8443:443 \
-e ASPNETCORE_ENVIRONMENT=Development \
-e ASPNETCORE_HTTP_PORTS=80 \
-e ASPNETCORE_HTTPS_PORTS=443 \
-e DatabaseSettings__DBProvider=mssql \
-e DatabaseSettings__ConnectionString="Server=127.0.0.1;Database=BlazorDashboardDb;User Id=sa;Password=<YourPassword>;MultipleActiveResultSets=true;Encrypt=false;TrustServerCertificate=false" \
-e SmtpClientOptions__User=<YourSMTPUser> \
-e SmtpClientOptions__Port=25 \
-e SmtpClientOptions__Server=<YourSMTPServer> \
-e SmtpClientOptions__Password=<YourSMTPPassword> \
-e Authentication__Microsoft__ClientId=<YourMicrosoftClientId> \
-e Authentication__Microsoft__ClientSecret=<YourMicrosoftClientSecret> \
-e Authentication__Google__ClientId=<YourGoogleClientId> \
-e Authentication__Google__ClientSecret=<YourGoogleClientSecret> \
-e Authentication__Facebook__AppId=<YourFacebookAppId> \
-e Authentication__Facebook__AppSecret=<YourFacebookAppSecret> \
blazordevlab/cleanarchitectureblazorserver:latest
```

### Docker Compose Setup

For easier management, use a docker-compose.yml file:

```yaml
version: '3.8'
services:
  blazorserverapp:
    image: blazordevlab/cleanarchitectureblazorserver:latest
    environment:
      - ASPNETCORE_ENVIRONMENT=Development
      - ASPNETCORE_URLS=http://+:80;https://+:443
      - ASPNETCORE_HTTP_PORTS=80
      - ASPNETCORE_HTTPS_PORTS=443
      - DatabaseSettings__DBProvider=mssql
      - DatabaseSettings__ConnectionString=Server=127.0.0.1;Database=BlazorDashboardDb;User Id=sa;Password=***;MultipleActiveResultSets=true;Encrypt=false;TrustServerCertificate=false
      - SmtpClientOptions__User=<YourSMTPUser>
      - SmtpClientOptions__Port=25
      - SmtpClientOptions__Server=<YourSMTPServer>
      - SmtpClientOptions__Password=<YourSMTPPassword>
      - Authentication__Microsoft__ClientId=<YourMicrosoftClientId>
      - Authentication__Microsoft__ClientSecret=<YourMicrosoftClientSecret>
      - Authentication__Google__ClientId=<YourGoogleClientId>
      - Authentication__Google__ClientSecret=<YourGoogleClientSecret>
      - Authentication__Facebook__AppId=<YourFacebookAppId>
      - Authentication__Facebook__AppSecret=<YourFacebookAppSecret>
    ports:
      - "8443:443"
    volumes:
      - files_volume:/app/Files

  mssql:
    image: mcr.microsoft.com/mssql/server:2022-latest
    environment:
      - ACCEPT_EULA=Y
      - SA_PASSWORD=YourStrongPassword!
    ports:
      - "1433:1433"
    volumes:
      - mssql_data:/var/opt/mssql

volumes:
  files_volume:
  mssql_data:
```

### SQL Server Database Migrations

Install the EF Core CLI version that matches the project:

```bash
dotnet tool install --global dotnet-ef --version 11.0.0
```

Create a migration and apply it to the configured SQL Server database:

```bash
dotnet ef migrations add <MigrationName> --project src/Migrators/Migrators.MSSQL/Migrators.MSSQL.csproj --startup-project src/Server.UI/Server.UI.csproj --context ApplicationDbContext --output-dir Migrations
dotnet ef database update --project src/Migrators/Migrators.MSSQL/Migrators.MSSQL.csproj --startup-project src/Server.UI/Server.UI.csproj --context ApplicationDbContext
```

## 🤝 Contributing

We welcome contributions! Please see our [Contributing Guidelines](CONTRIBUTING.md) for details.

1. Fork the repository
2. Create a feature branch
3. Make your changes
4. Add tests
5. Submit a pull request

## 📖 Learning Resources

### Video Tutorials

[![Adding Contact Entity](doc/create.png)](https://www.youtube.com/watch?v=X1b4hFLs4vo)
**Tutorial: Adding a Contact Entity**

[![Removing Customer Object](doc/remove.png)](https://www.youtube.com/watch?v=i3p-3I95YqM)
**Tutorial: Removing a Customer Object**

### Related Projects

- **[CleanAspire](https://github.com/neozhu/cleanaspire)**: Blazor WebAssembly version with .NET Aspire
- **[CleanArchitecture CodeGenerator](https://github.com/neozhu/CleanArchitectureCodeGenerator)**: Visual Studio extension

## 🌐 About the Creator

Visit my website for more Blazor resources and professional services:

**[BlazorServer.com](https://blazorserver.com)** - Blazor Development Services & Resources

## ❤️ Support This Project

If this project helps you, please consider supporting its development:

- **⭐ Star this repository**
- **🐛 Report issues**
- **💡 Suggest features**
- **💰 Sponsor**: [GitHub Sponsors](https://github.com/sponsors/neozhu) | [PayPal](https://paypal.me/hualinz)

Your support helps maintain and improve this project. Thank you! 🙏

## 📄 License

This project is licensed under the MIT License - see the [LICENSE](LICENSE) file for details.

---

<div align="center">

**Built with ❤️ using Clean Architecture principles**

[⭐ Star this repo](https://github.com/neozhu/CleanArchitectureWithBlazorServer) | [🐛 Report Bug](https://github.com/neozhu/CleanArchitectureWithBlazorServer/issues) | [💡 Request Feature](https://github.com/neozhu/CleanArchitectureWithBlazorServer/issues)

</div>
