# UniqueServer

A single .NET 10 REST API that serves as the back end for several personal apps: a book library, a home inventory, a personal finance tracker, and an idle mining game.

## The problem

Each app needs accounts, sign-in, storage, sync, logging and deployment. Building and operating a separate back end for each one would repeat that work. UniqueServer provides it once, in one deployable service, while each domain keeps its own project and its own PostgreSQL database.

## Features

**Accounts**
- Email/password sign-up and Google sign-in
- JWT access tokens with rotating refresh tokens, one session per login, so several devices can stay signed in
- Password recovery by email, and a self-service page to delete the account and library data

**Library** (`/Bookshelf`)
- Books with reading status, score, comments and change history
- Incremental, paginated sync by last update; client-generated GUIDs make re-sends update instead of duplicate

**Home inventory** (`/Inventory`)
- Items with categories, subcategories, situation, acquisition and resale data
- Parent/child items, bulk creation, search and totals
- Up to two photos per item, with thumbnails for listings
- Change history for items, categories and subcategories
- AI-assisted registration from a photo (see [AI in the product](#ai-in-the-product))

**Personal finance** (`/Financial`)
- Accounts, categories, transactions (including installments) and recurring rules
- Sync-friendly upserts by GUID

**Ancestral Shards** (`/Shards`), a server-authoritative idle mining game
- Energy regeneration, mines with carts, a crafting workshop and skills
- Missions, daily missions with streaks, and weekly deposits with elemental combat

## Screenshot

<!-- Add the image at docs/screenshots/api-reference.png, using demo data only, then uncomment:
![API reference](docs/screenshots/api-reference.png)
-->
_Screenshot coming soon (demo data only)._

## Stack

| Area | Technology |
|---|---|
| Runtime | .NET 10, ASP.NET Core controllers, C# |
| Data | PostgreSQL, Entity Framework Core 10 (Npgsql) |
| Auth | JWT Bearer, Google sign-in |
| API docs | OpenAPI with Scalar UI |
| AI | Official Anthropic SDK for C# (vision, structured output) |
| Images | SkiaSharp |
| Logging | Serilog to rolling files and Grafana Loki |
| Tests | MSTest, Moq, EF Core InMemory and SQLite |
| Delivery | Gitea Actions, Linux systemd service |

## Architecture

A modular monolith: one host project exposes the HTTP API, and each domain lives in its own class library.

```mermaid
flowchart LR
    clients[Web and mobile clients] --> host["UniqueServer (host)<br/>controllers, auth, rate limiting, OpenAPI"]
    host --> users[UserManagement]
    host --> books[Bookshelf]
    host --> inventory[Inventory]
    host --> finance[Financial]
    host --> shards[Shards]
    inventory --> claude[ClaudeService]
    claude --> anthropic[(Anthropic API)]
    users --> udb[(users DB)]
    books --> bdb[(bookshelf DB)]
    inventory --> idb[(inventory DB)]
    finance --> fdb[(financial DB)]
    shards --> sdb[(shards DB)]
```

- Controllers stay thin; business rules live in the services, with data access behind repositories in most modules.
- Modules do not reference each other. `Shards` links to users only by id, so it could be moved to its own service.
- `BaseModels` holds types shared between modules, such as `IUserDataEraser`: each module implements it to delete its own data, and account deletion runs all of them.

### Related repositories

| Repository | What it is |
|---|---|
| [BookshelfMAUI](https://github.com/xpem/BookshelfMAUI) | .NET MAUI library app |
| [XPEMInventory](https://github.com/xpem/XPEMInventory) | Angular web client for the inventory |
| [InventoryMobile](https://github.com/xpem/InventoryMobile) | .NET MAUI inventory app |
| [XpemFinancial](https://github.com/xpem/XpemFinancial) | .NET MAUI finance app (Android) |
| [AncestralShards](https://github.com/xpem/AncestralShards) | Angular web client for the game |

## Technical highlights

### Security
- Passwords are hashed with PBKDF2-HMAC-SHA256 (210,000 iterations, random salt, constant-time comparison).
- Accounts created under the older reversible (AES) scheme are migrated to the hash on their next successful login, with no forced reset.
- Refresh tokens are random 256-bit values, stored only as SHA-256 hashes and rotated on every use. A short grace period covers a lost refresh response, and changing the password revokes all sessions.
- Google ID tokens are validated against the configured client id.
- Rate limiting: a fixed window shared by the general API, and a separate per-player limit for the game.

### Consistency under concurrency
- The game uses PostgreSQL's `xmin` column as an optimistic concurrency token and unique indexes for one-per-player rows. Conflicting commands are retried up to three times, then answered with `409`.
- Session rotation is a conditional update, so two simultaneous refreshes cannot both overwrite the same token.

### Game design as configuration
- Balance values live in `appsettings.json` and are validated at startup; the server refuses to start with an invalid setup.
- There are no background jobs: energy, carts and weekly offers are computed from timestamps when read.
- A [Python script](Shards/tools/simulate_economy.py) simulates the economy from that same configuration file to tune progression.

### Performance
- Paginated listings and `AsNoTracking` reads on the main inventory queries.
- Thumbnails are generated once, cached on disk and decoded at reduced size to save memory.
- Photos are rotated according to EXIF and downscaled before being sent to the model.
- Database contexts come from a factory, with retry on transient PostgreSQL failures.

### Testing
569 automated tests:

| Project | Tests | Focus |
|---|---|---|
| `ShardsTests` | 482 | Game rules and services, with a controllable clock and fixed randomness |
| `InventoryTests` | 61 | Items, categories, thumbnails, photo identification (no real API calls) |
| `UserManagementTests` | 17 | Sign-in, sessions (on SQLite), encryption and JWT |
| `BookshelfTests` | 9 | Books and history |

Known gaps: the finance module has no tests yet, and PostgreSQL-specific behavior such as `xmin` conflicts is not covered by the in-memory providers.

### Operations
- Merging a pull request into `main` on the self-hosted Gitea server publishes the app and restarts its service.
- A nightly workflow dumps all databases and copies the dump and uploaded photos to cloud storage.

## AI

### AI in the product

`POST /Inventory/item/identify` takes a photo and suggests a name, technical description, category and subcategory, along with a confidence level and points to double-check. It only suggests: the user reviews and saves the item.

- Uses Claude (`claude-haiku-5-5` by default, configurable) with a JSON schema, so the answer has a fixed shape.
- Category ids returned by the model are checked against the user's own categories.
- The system prompt tells the model to treat text inside the photo as part of the object, not as instructions.
- Cost controls: 20 attempts per user per 24 hours, a 60-second timeout with one retry, and token usage logged per call.
- Each attempt is stored with its photo, the model's answer and, once linked, what the user actually saved, as material for evaluating suggestions.
- Photos sent to this endpoint are stored on the server and sent to the Anthropic API.

### AI in development

I use Claude Code and GitHub Copilot for planning and design, writing code, and testing and review. I make the architecture decisions, review changes before committing them, and validate them with tests.

## Running locally

### Prerequisites
- .NET 10 SDK
- PostgreSQL (checked with version 17)
- EF Core CLI: `dotnet tool install --global dotnet-ef --version "10.*"`

### 1. Clone

```bash
git clone https://github.com/xpem/UniqueServer.git
cd UniqueServer
```

### 2. Configure

Create `UniqueServer/appsettings.Development.json` (ignored by git). Replace the `<...>` values:

```json
{
  "ConnectionStrings": {
    "UserManagementConn": "Host=localhost;Username=postgres;Password=<db-password>;Database=users",
    "BookshelfConn": "Host=localhost;Username=postgres;Password=<db-password>;Database=bookshelf",
    "InventoryConn": "Host=localhost;Username=postgres;Password=<db-password>;Database=inventory",
    "FinancialConn": "Host=localhost;Username=postgres;Password=<db-password>;Database=financial",
    "ShardsConn": "Host=localhost;Username=postgres;Password=<db-password>;Database=shards"
  },
  "JwtKey": "<random string, at least 32 characters>",
  "Encryption": {
    "Key32": "<exactly 32 characters>",
    "IV16": "<exactly 16 characters>"
  },
  "GoogleAuth": {
    "ClientId": "<google client id, or any text if unused>",
    "ClientSecret": "<google client secret, or any text if unused>",
    "CallbackUrl": "http://localhost:5022/User/Session/Google/Callback"
  },
  "SendEmailKeys": {
    "Host": "<smtp host>",
    "SenderEmail": "<sender address>",
    "SenderPassword": "<smtp password>",
    "Url": "http://localhost:5022"
  },
  "Grafana": {
    "Url": "http://localhost:3100",
    "Name": "uniqueserver",
    "User": "<any text if unused>",
    "Password": "<any text if unused>"
  }
}
```

`Grafana:Url` must be set for the app to start, but no Loki server needs to be running. Email settings only matter for password recovery.

For photo identification, also set the `Anthropic__ApiKey` environment variable. Without it, everything else works and that endpoint returns `503`.

### 3. Create the databases

Do this **before** the first run. In PowerShell (on bash, use `export ASPNETCORE_ENVIRONMENT=Development`):

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet ef database update --project UserManagement --startup-project UniqueServer --context UserManagementDbCtx
dotnet ef database update --project Bookshelf --startup-project UniqueServer --context BookshelfDbCtx
dotnet ef database update --project Inventory --startup-project UniqueServer --context InventoryDbCtx
dotnet ef database update --project Financial --startup-project UniqueServer --context FinancialDbctx
dotnet ef database update --project Shards --startup-project UniqueServer --context ShardsDbctx
```

EF logs a connection error for each database that does not exist yet, then creates it.

### 4. Run

```bash
dotnet run --project UniqueServer --launch-profile http
```

Open the API reference at <http://localhost:5022/scalar/v1>. Create a user with `POST /User`, sign in with `POST /User/Session`, and use the returned token as a Bearer token.

### 5. Test

```bash
dotnet test UniqueServer.sln
```

The tests need no database or API key.

## A note on language

Code identifiers are mostly in English. Comments, user-facing messages and the [game design notes](Shards/Docs/PLANO.md) are in Portuguese (Brazil).
