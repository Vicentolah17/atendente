# Atendente

[![CI](https://github.com/Vicentolah17/atendente/actions/workflows/ci.yml/badge.svg)](https://github.com/Vicentolah17/atendente/actions/workflows/ci.yml)

Multi-tenant WhatsApp assistant for healthcare clinics, built with C# and .NET 10.

Each clinic gets a dedicated number on the official **WhatsApp Cloud API** and an AI agent that answers patients 24/7: it qualifies the lead, looks up the clinic's own procedures, prices and opening hours through tools (it never makes up a price), records appointment requests and hands the conversation over to the clinic's staff when a human is needed.

> **Status:** MVP complete (phases 0 to 6). Next: the first pilot clinic on a real number. See the [roadmap](#roadmap).

## Tech stack

| Area | Choice |
|---|---|
| Platform | .NET 10 (LTS), C# 14, ASP.NET Core with Controllers |
| Data | PostgreSQL 18, EF Core 10 with Npgsql |
| Messaging | WhatsApp Cloud API (official, by Meta) via typed `HttpClient` |
| AI | Anthropic Messages API (Claude) with tool use, behind an `ILlmClient` port |
| Background work | `BackgroundService` reading a PostgreSQL queue with `FOR UPDATE SKIP LOCKED` |
| Observability | Serilog structured logging, health checks |
| Tests | xUnit v3 on Microsoft.Testing.Platform, Testcontainers |
| Tooling | Docker (multi-stage, chiseled runtime image), Docker Compose, GitHub Actions, central package management |

## Architecture

```
  Patient's phone
        │
        ▼
  WhatsApp Cloud API ──── POST /webhooks/whatsapp (HMAC-SHA256 signed)
        ▲                          │
        │                          ▼
        │                ┌───────────────────┐  insert, 200 OK   ┌────────────────────┐
        │                │   Atendente.Api   │ ────────────────▶ │     PostgreSQL     │
        │                │   (Controllers)   │                   │ inbound queue +    │
        │                └───────────────────┘                   │ data per ClinicaId │
        │                                                        └─────────┬──────────┘
        │                                                                  │ FOR UPDATE SKIP LOCKED
        │                                                                  ▼
        │      send reply                                        ┌────────────────────┐  tool use  ┌──────────┐
        └─────────────────────────────────────────────────────── │       Worker       │ ◀────────▶ │  Claude  │
                                                                 └────────────────────┘            └──────────┘
```

The webhook only validates, stores and acknowledges. All the slow work (AI, sending) happens in the worker, so Meta never waits and retried deliveries are deduplicated by the message id (`wamid`).

Clean Architecture layers, with dependencies pointing inwards only:

```
Atendente.Api  ──▶  Atendente.Infrastructure  ──▶  Atendente.Application  ──▶  Atendente.Domain
(composition,       (EF Core, WhatsApp and         (use cases, ports,          (entities, rules,
 controllers)        Anthropic clients, worker)     prompt and agent tools)     conversation state machine)
```

Multi-tenancy uses a single database with a `ClinicaId` column on every tenant table, enforced by an EF Core global query filter and a `SaveChanges` interceptor.

### Domain glossary

Business terms are kept in Portuguese, the way clinics talk about them. Technical terms are in English.

| Code term | Meaning |
|---|---|
| `Clinica` | Clinic (the tenant) |
| `Paciente` | Patient |
| `Conversa` | Conversation |
| `Mensagem` | Message |
| `Procedimento` | Procedure or service offered, with its price |
| `HorarioFuncionamento` | Opening hours |
| `SolicitacaoAgendamento` | Appointment request, confirmed later by the front desk |
| `Handoff` | Transfer of the conversation to a human |

## Running locally

Prerequisites: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and [Docker](https://www.docker.com/).

1. Create your local environment file and change the password in it:

   ```bash
   cp .env.example .env
   ```

   If port 5432 is already taken by a local PostgreSQL, set `POSTGRES_PORT=5433` (or another free port) in `.env`.

2. Start the database:

   ```bash
   docker compose up -d
   ```

3. Store the secrets with [user secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets). The connection string uses the same password and port as `.env`:

   ```bash
   dotnet user-secrets set "ConnectionStrings:Postgres" "Host=localhost;Port=5432;Database=atendente;Username=atendente;Password=YOUR_PASSWORD" --project src/Atendente.Api
   ```

   The WhatsApp Cloud API settings are validated at startup, so the API does not start without them. Placeholder values are enough until you connect a real Meta app:

   ```bash
   dotnet user-secrets set "WhatsApp:VerifyToken" "any-random-string" --project src/Atendente.Api
   dotnet user-secrets set "WhatsApp:AppSecret" "YOUR_META_APP_SECRET" --project src/Atendente.Api
   ```

   `WhatsApp:GraphApiVersion` comes from `appsettings.json`. In production, use environment variables with a double underscore, such as `WhatsApp__AppSecret`.

   The Anthropic API key is validated at startup too. Create one in the [Claude Console](https://platform.claude.com/) under API keys. The worker answers every patient message with the agent, so a placeholder only works if no message reaches the app:

   ```bash
   dotnet user-secrets set "Llm:ApiKey" "YOUR_ANTHROPIC_API_KEY" --project src/Atendente.Api
   ```

   The admin API uses JWT, and the signing key is validated at startup too: at least 32 random characters. Create the first admin user as well. It is created at startup when no admin exists yet, and the settings can be removed afterwards. The password needs 12 to 128 characters:

   ```bash
   dotnet user-secrets set "Autenticacao:ChaveDeAssinatura" "AT_LEAST_32_RANDOM_CHARACTERS" --project src/Atendente.Api
   dotnet user-secrets set "AdminInicial:Email" "you@example.com" --project src/Atendente.Api
   dotnet user-secrets set "AdminInicial:Senha" "YOUR_ADMIN_PASSWORD" --project src/Atendente.Api
   ```

   Tokens last one hour (`Autenticacao:DuracaoDoToken`), and login allows 10 attempts per minute per IP (`Autenticacao:TentativasDeLoginPorMinuto`). In production, use `Autenticacao__ChaveDeAssinatura`, `AdminInicial__Email` and `AdminInicial__Senha`.

   The default model is `claude-haiku-5-5`. `Llm:Modelo`, `Llm:MaxTokens`, `Llm:Esforco` (reasoning effort), `Llm:TimeoutSegundos` and `Llm:Retentativas` are optional. In production, set the key as `Llm__ApiKey`.

   Optional: to estimate the AI cost per clinic, set the price per million tokens (in US dollars) of each model you use, from the provider's current pricing page. Prices are not in the repository because they change. Without them, tokens are still counted and the cost stays at zero, with a warning in the log:

   ```bash
   dotnet user-secrets set "PrecosDaIa:Modelos:claude-haiku-5-5:EntradaPorMilhao" "INPUT_PRICE" --project src/Atendente.Api
   dotnet user-secrets set "PrecosDaIa:Modelos:claude-haiku-5-5:SaidaPorMilhao" "OUTPUT_PRICE" --project src/Atendente.Api
   dotnet user-secrets set "PrecosDaIa:Modelos:claude-haiku-5-5:LeituraDoCachePorMilhao" "CACHE_READ_PRICE" --project src/Atendente.Api
   dotnet user-secrets set "PrecosDaIa:Modelos:claude-haiku-5-5:EscritaNoCachePorMilhao" "CACHE_WRITE_PRICE" --project src/Atendente.Api
   ```

   Use a dot as the decimal separator (for example `0.1`).

   Each clinic's phone number id and access token are not settings: they are stored in the database, with the token encrypted by [ASP.NET Core Data Protection](https://learn.microsoft.com/aspnet/core/security/data-protection/introduction). In development the encryption keys stay in your user profile. In production, set `DataProtection__DiretorioDasChaves` to a folder that survives deploys: losing the keys means every clinic token has to be registered again.

   Optional: to receive and answer messages on your phone, link the Meta test number to the development seed (see step 5). The ids are in the App Dashboard, under WhatsApp → API Setup:

   ```bash
   dotnet user-secrets set "Seed:NumeroDeTeste:PhoneNumberId" "YOUR_TEST_PHONE_NUMBER_ID" --project src/Atendente.Api
   dotnet user-secrets set "Seed:NumeroDeTeste:WabaId" "YOUR_WHATSAPP_BUSINESS_ACCOUNT_ID" --project src/Atendente.Api
   dotnet user-secrets set "Seed:NumeroDeTeste:AccessToken" "YOUR_META_ACCESS_TOKEN" --project src/Atendente.Api
   ```

   The temporary access token from API Setup expires after 24 hours. Set the new one and restart the API: the seed replaces the stored token.

   Optional: to try the admin API as clinic staff, set a password for the two seeded clinic users (`equipe@estetica-ficticia.example` and `equipe@fisioterapia-ficticia.example`):

   ```bash
   dotnet user-secrets set "Seed:SenhaDosUsuariosDasClinicas" "A_PASSWORD_FOR_LOCAL_TESTS" --project src/Atendente.Api
   ```

   Optional: to receive the front desk notice when a conversation is handed over to a human, set the WhatsApp that plays the aesthetics clinic's front desk (digits only, with the country code). With the Meta test number, it must be on the number's allowed recipient list:

   ```bash
   dotnet user-secrets set "Seed:TelefoneDaRecepcao" "YOUR_PHONE_WITH_COUNTRY_CODE" --project src/Atendente.Api
   ```

   The notice is a message template, so it must exist and be approved in the clinic's WhatsApp Business account. Create it in WhatsApp Manager with the name `aviso_de_handoff`, category Utility, language Portuguese (BR) and this body, using fictitious sample values:

   ```text
   Nova conversa transferida para a equipe.
   Paciente: {{1}}
   Telefone: {{2}}
   Interesse: {{3}}
   Resumo: {{4}}
   Responda ao paciente pelo número principal da clínica.
   ```

   Until it is approved, the notice fails and the handoff records the error. The patient is not affected.

4. Create the tables. The `dotnet-ef` version is pinned in `dotnet-tools.json`:

   ```bash
   dotnet tool restore
   dotnet ef database update --project src/Atendente.Infrastructure --startup-project src/Atendente.Api
   ```

5. Run the API and check its health:

   ```bash
   dotnet run --project src/Atendente.Api
   curl http://localhost:5052/health
   ```

   Expected response: `Healthy`.

   In the `Development` environment, startup also seeds two fictitious clinics, one aesthetics clinic and one physiotherapy clinic. Running it again creates nothing twice. Each clinic gets a fictitious WhatsApp number that cannot send messages; the Meta test number from step 3, when set, goes to the aesthetics clinic.

6. Log in to the admin API and use the token as a Bearer token:

   ```bash
   curl -X POST http://localhost:5052/auth/login -H "Content-Type: application/json" -d '{"email":"you@example.com","senha":"YOUR_ADMIN_PASSWORD"}'
   curl http://localhost:5052/auth/eu -H "Authorization: Bearer YOUR_TOKEN"
   ```

   Every route requires a token except the WhatsApp webhook, `/health` and the login. An admin can open any clinic (`/clinicas/{id}`); a clinic user only their own.

   To onboard a clinic as admin: create it, configure its agent, link its WhatsApp number and create a user for its staff:

   ```bash
   curl -X POST http://localhost:5052/clinicas -H "Authorization: Bearer YOUR_TOKEN" -H "Content-Type: application/json" -d '{"nome":"Example Clinic","nicho":"Estética"}'
   curl -X PUT http://localhost:5052/clinicas/CLINIC_ID/agente -H "Authorization: Bearer YOUR_TOKEN" -H "Content-Type: application/json" -d '{"nomeDoAgente":"Lia","linkDoAvisoDePrivacidade":"https://example.com/privacy"}'
   curl -X POST http://localhost:5052/clinicas/CLINIC_ID/numeros-whatsapp -H "Authorization: Bearer YOUR_TOKEN" -H "Content-Type: application/json" -d '{"phoneNumberId":"PHONE_NUMBER_ID","wabaId":"WABA_ID","accessToken":"META_ACCESS_TOKEN"}'
   curl -X POST http://localhost:5052/clinicas/CLINIC_ID/usuarios -H "Authorization: Bearer YOUR_TOKEN" -H "Content-Type: application/json" -d '{"email":"staff@example.com","senha":"A_PASSWORD"}'
   ```

   The agent configuration also holds two daily limits, counted in the clinic's time zone and checked before every AI call. `mensagensPorPacientePorDia` (50 by default) caps how many messages from one patient the AI answers per day. `gastoDiarioMaximoUsd` (US$ 10 by default) caps the clinic's estimated AI spend per day; past it, conversations are handed off to the staff until the next day, so no patient is left unanswered.

   A clinic's monthly report (conversations, leads, appointment requests, handoffs, average response time, messages by Meta category and estimated AI cost), with the month in the clinic's time zone:

   ```bash
   curl http://localhost:5052/clinicas/CLINIC_ID/relatorios-mensais/2026/11 -H "Authorization: Bearer YOUR_TOKEN"
   ```

   The front desk agrees on a time with the patient and then confirms (or cancels) the pending request the agent recorded:

   ```bash
   curl "http://localhost:5052/clinicas/CLINIC_ID/solicitacoes?status=Pendente" -H "Authorization: Bearer YOUR_TOKEN"
   curl -X POST http://localhost:5052/clinicas/CLINIC_ID/solicitacoes/REQUEST_ID/confirmar -H "Authorization: Bearer YOUR_TOKEN"
   ```

   Deleting a patient's data on request (LGPD) removes the patient, the conversation, messages, requests and handoffs for good; only aggregate numbers stay. Each clinic also has a retention period (12 months by default) after which a background job deletes inactive patients:

   ```bash
   curl -X DELETE http://localhost:5052/clinicas/CLINIC_ID/pacientes/PATIENT_ID -H "Authorization: Bearer YOUR_TOKEN"
   curl -X PUT http://localhost:5052/clinicas/CLINIC_ID/retencao -H "Authorization: Bearer YOUR_TOKEN" -H "Content-Type: application/json" -d '{"meses":24}'
   ```

   The full list of admin routes is in [docs/arquitetura.md](docs/arquitetura.md) (in Portuguese).

### Docker image

The production image runs the API and its background workers as a non-root user on a chiseled (shell-less) Ubuntu base, listening on HTTP port 8080 behind a TLS proxy. All secrets come from environment variables:

```bash
docker build -t atendente-api .
docker run -p 8080:8080 \
  -e "ConnectionStrings__Postgres=Host=YOUR_DB_HOST;Database=atendente;Username=YOUR_USER;Password=YOUR_PASSWORD" \
  -e "Autenticacao__ChaveDeAssinatura=AT_LEAST_32_RANDOM_CHARACTERS" \
  -e "Llm__ApiKey=YOUR_ANTHROPIC_KEY" \
  -e "WhatsApp__VerifyToken=YOUR_VERIFY_TOKEN" -e "WhatsApp__AppSecret=YOUR_APP_SECRET" \
  -v atendente-keys:/var/lib/atendente/keys \
  atendente-api
```

The `atendente-keys` volume keeps the ASP.NET Data Protection keys that decrypt each clinic's WhatsApp token: losing it means every clinic has to register its token again.

For production, [`deploy/`](deploy/) has a Docker Compose stack for a single Linux VPS: Caddy with automatic HTTPS in front, a one-shot container that applies the EF Core migration bundle before the API starts, the API and PostgreSQL on an internal network, and daily backup and restore scripts for the database and the Data Protection keys. The step-by-step server setup is in [docs/deploy.md](docs/deploy.md) (in Portuguese).

Operational alerts go to the operator through a Telegram bot (`Alertas__TelegramTokenDoBot` and `Alertas__TelegramChatId`): failed replies, undelivered messages, reception notices that gave up, stuck queues and clinics that hit their daily AI spend limit. Alerts never carry patient data, repeats of the same problem are muted for a while, and without a bot configured they only go to the log.

### Tests

Docker must be running: the integration tests start a disposable PostgreSQL container with [Testcontainers](https://dotnet.testcontainers.org/) and apply the migrations to it.

```bash
dotnet test
```

## Roadmap

| Phase | Goal | Status |
|---|---|---|
| 0. Foundation | Solution, layers, CI, local database, logging, health check, docs | Done |
| 1. Messaging | Webhook verification and signature, inbound queue, worker, echo reply | Done |
| 2. Multi-tenant | Clinics, tenant isolation with filters and interceptor, isolation tests | Done |
| 3. Brain | Claude integration, layered prompt, agent tools, history, token cost | Done |
| 4. Handoff and scheduling | Appointment requests, human handoff, front desk notification | Done |
| 5. Admin and LGPD | JWT admin API, monthly report, data retention and deletion, usage limits | Done |
| 6. Production | Docker image, deploy, backups, operational alerts | Done |

## Documentation

Written in Portuguese, the project's working language:

- [Architecture](docs/arquitetura.md)
- [Production deploy](docs/deploy.md): VPS, Docker, Meta setup, alerts, backups and pilot clinic onboarding
- Architecture Decision Records:
  - [0001 · .NET 10 LTS](docs/adr/0001-dotnet-10-lts.md)
  - [0002 · Multi-tenancy by `ClinicaId` column](docs/adr/0002-multi-tenant-coluna-clinicaid.md)
  - [0003 · Official WhatsApp Cloud API](docs/adr/0003-whatsapp-cloud-api-oficial.md)
  - [0004 · Queue in PostgreSQL](docs/adr/0004-fila-no-postgres.md)
  - [0005 · Official Anthropic SDK for C#](docs/adr/0005-sdk-oficial-da-anthropic.md)
  - [0006 · Production on a VPS](docs/adr/0006-producao-em-vps.md)
