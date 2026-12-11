# Ticketing API

[![CI](https://github.com/Turtel216/ticket-service/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/Turtel216/ticket-service/actions/workflows/ci.yml)

> **Still in development.** Not everything described here works yet.

A REST API for booking seats at events. A user holds seats for 10 minutes, then pays for them or loses them.

The feature set is kept small on purpose. The work goes into three problems:

- **Two people, one seat.** When two users grab the same seat at the same moment, exactly one of them gets it.
- **Retries never charge twice.** A client that retries a payment after a timeout is charged at most once.
- **Holds expire on their own.** Seats come back on time, even if the cleanup job is down.

## Built with

.NET 10, ASP.NET Core Minimal APIs, EF Core and PostgreSQL, with Serilog and Seq for logs. Tests run
against a real PostgreSQL in Docker.

## Running it

You need Docker and the .NET 10 SDK.

```bash
docker compose up --build   # API on http://localhost:8080, Seq log viewer on http://localhost:5341
dotnet test                 # Docker must be running
```
