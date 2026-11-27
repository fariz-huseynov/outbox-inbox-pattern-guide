# Transactional outbox and inbox pattern in .NET 10 with EF Core, PostgreSQL and RabbitMQ

[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)](https://dotnet.microsoft.com/)
[![Guide website](https://img.shields.io/badge/guide-website-0f3b6e)](https://fariz-huseynov.github.io/outbox-inbox-pattern-guide/)
[![License: MIT](https://img.shields.io/badge/license-MIT-green)](LICENSE)

A step-by-step tutorial that builds the **transactional outbox** and **idempotent inbox** patterns
by hand in **.NET 10**: an ASP.NET Core minimal API saves orders and their events in one
**EF Core** transaction on **PostgreSQL**, a background service publishes them to **RabbitMQ**
with publisher confirms, and a worker service consumes them exactly once in effect. Part 2 adds
retries with backoff, dead-letter queues, `FOR UPDATE SKIP LOCKED` for several publishers,
**OpenTelemetry** tracing in the **Aspire dashboard**, and health checks. Everything runs locally
with **Docker Compose**; no messaging framework, so every moving part is visible.

**Read it as a website:** <https://fariz-huseynov.github.io/outbox-inbox-pattern-guide/>

![Architecture: Orders.Api saves orders and outbox rows in one transaction and publishes them to RabbitMQ; Shipping.Worker consumes them and saves inbox rows and shipments in one transaction; both send telemetry to the Aspire dashboard](docs/guide/images/architecture.svg)

## Quick start

Prerequisites: .NET 10 SDK, Docker.

```bash
git clone https://github.com/fariz-huseynov/outbox-inbox-pattern-guide.git
cd outbox-inbox-pattern-guide
docker compose up -d --wait
dotnet run --project src/Shipping.Worker   # in a second terminal
dotnet run --project src/Orders.Api
curl -X POST localhost:5080/orders -H 'content-type: application/json' \
  -d '{"customerEmail":"alex@contoso.com","items":[{"sku":"BOOK-1","quantity":2}]}'
```

| Address | What |
|---|---|
| <http://localhost:5080> | Orders.Api (`/orders`, `/health/live`, `/health/ready`) |
| <http://localhost:15672> | RabbitMQ management UI (`guest` / `guest`, local only) |
| <http://localhost:18888> | Aspire dashboard (traces and logs) |

PostgreSQL is published on host port **5433** (not 5432) so it never clashes with a local install.

## Steps

Every step is one commit and one tag: `git checkout step-01`.

| Step | What you do | Guide |
|---|---|---|
| 01 | Create the solution, an Orders API and the PostgreSQL + RabbitMQ containers | [Create the project](docs/guide/01-create-project.md) |
| 02 | Save orders with EF Core 10 and PostgreSQL, with migrations and validated endpoints | [Save orders with EF Core](docs/guide/02-save-orders-with-ef-core.md) |
| 03 | Save an `OrderPlaced` event in an outbox table in the same transaction as the order | [Write events to the outbox](docs/guide/03-write-events-to-the-outbox.md) |
| 04 | Publish outbox rows to a RabbitMQ topic exchange from a `BackgroundService` with publisher confirms | [Publish the outbox to RabbitMQ](docs/guide/04-publish-the-outbox-to-rabbitmq.md) |
| 05 | Consume `OrderPlaced` in a .NET worker service with a quorum queue and manual acks | [Consume events in a worker](docs/guide/05-consume-events-in-a-worker.md) |
| 06 | Make the consumer idempotent with an inbox table written in the same transaction as the shipment | [Make the consumer idempotent](docs/guide/06-make-the-consumer-idempotent.md) |
| 07 | Retry outbox publishes with exponential backoff, dead-letter poison messages with a delivery limit | [Retry and dead-letter](docs/guide/07-retry-and-dead-letter.md) |
| 08 | Run several API instances that publish safely with PostgreSQL `FOR UPDATE SKIP LOCKED` | [Run several publishers safely](docs/guide/08-run-several-publishers-safely.md) |
| 09 | Trace one request across the outbox and RabbitMQ with OpenTelemetry and the Aspire dashboard | [Trace across the outbox](docs/guide/09-trace-across-the-outbox.md) |
| 10 | Add liveness/readiness health checks, report outbox lag and clean up published rows | [Health checks and cleanup](docs/guide/10-health-checks-and-cleanup.md) |

## More

- [Testing locally](docs/guide/testing-locally.md): a checklist to exercise every feature.
- [Troubleshooting](docs/guide/troubleshooting.md): errors you may meet and how to fix them.

## License

[MIT](LICENSE) © fariz-huseynov
