# TicketReservation — Sistema de Reserva de Ingressos

API REST em **C# (.NET 10)** e **PostgreSQL** para reserva temporária de assentos com exclusividade transacional, expiração determinística em **5 minutos**, confirmação **idempotente** com emissão de ingresso, testes de concorrência (**xUnit + PostgreSQL**), testes de carga (**k6**) e pipeline de CI (**GitHub Actions**).

---

## O Problema

Em vendas de ingressos para eventos concorridos, dezenas ou centenas de clientes disputam os mesmos assentos ao mesmo tempo. Sem controle adequado, o sistema sofre com:
- **Overbooking:** dois clientes reservando o mesmo assento simultaneamente;
- **Estoque travado:** reservas abandonadas que nunca liberam o assento;
- **Emissão duplicada:** reenvios de confirmação por falhas de rede gerando dois ingressos para a mesma reserva.

O **TicketReservation** resolve esses três problemas com:
1. **Exclusividade de assento no PostgreSQL:** disputa protegida por transação (`SELECT ... FOR UPDATE`) e índice parcial único (`ux_reservations_active_seat`) para reservas ativas.
2. **Prazo exato de 5 minutos com relógio invertido (`IClock`):** aos `4min59s` a confirmação emite o ingresso; aos `5min00s` a reserva expira e o assento volta a ficar livre — testável de forma instantânea sem esperar 5 minutos reais.
3. **Confirmação idempotente (`Idempotency-Key`):** reenviar a mesma confirmação retorna o mesmo ingresso e garante apenas uma emissão no banco.

---

## Stack Tecnológica

- **Linguagem & Runtime:** C# / .NET 10 (`ASP.NET Core Minimal APIs` + `OpenAPI` + `Swagger UI` + `ProblemDetails`)
- **Banco de Dados & ORM:** PostgreSQL 17 + Entity Framework Core (`Npgsql`)
- **Qualidade de Código:** `.editorconfig`, Roslyn Analyzers (`Directory.Build.props`) e Git hooks leves (`.githooks/`)
- **Testes Automatizados:** xUnit (testes unitários de domínio/aplicação e testes de integração/concorrência contra PostgreSQL)
- **Testes de Carga:** k6 (`perf/`)
- **Infraestrutura Local & CI:** Docker Compose + GitHub Actions (`.github/workflows/ci.yml`)

---

## Arquitetura

Monólito modular com separação de responsabilidades inspirada em Clean Architecture:

```mermaid
flowchart LR
    Client["Cliente / k6"] --> Api["TicketReservation.Api\nEndpoints REST + ProblemDetails"]
    Api --> App["TicketReservation.Application\nCasos de Uso + DTOs"]
    App --> Domain["TicketReservation.Domain\nEntidades, Regras, IClock\n(Sem ref. a EF Core ou ASP.NET)"]
    App --> Infra["TicketReservation.Infrastructure\nEF Core, PostgreSQL, Worker"]
    Infra --> Domain
    Infra --> PG[("PostgreSQL\nTransação + Índice Parcial Único")]
```

### Estrutura do Repositório

```text
reserva-ingressos/
├── .github/workflows/ci.yml               # Pipeline de CI (format, build, unit + integration tests)
├── .githooks/                             # Hooks leves de pre-commit e commit-msg
├── docs/
│   ├── documento-funcional.md
│   └── adr/
│       └── 0001-exclusividade-assento-transacao-postgresql.md
├── perf/
│   ├── same-seat-contention.js            # k6: disputa pelo mesmo assento
│   ├── distinct-seats.js                  # k6: reservas em assentos distintos
│   └── README.md
├── src/
│   ├── TicketReservation.Domain/          # Entidades, enums, exceções, IClock e contratos
│   ├── TicketReservation.Application/     # Casos de uso, DTOs e exceções de aplicação
│   ├── TicketReservation.Infrastructure/  # EF Core, PostgreSQL, transações e worker
│   └── TicketReservation.Api/             # Endpoints HTTP, OpenAPI e GlobalExceptionHandler
├── tests/
│   ├── TicketReservation.UnitTests/       # Testes unitários (fronteira 4min59s / 5min, SOLID, use cases)
│   └── TicketReservation.IntegrationTests/# Testes contra PostgreSQL (100 reservas, idempotência)
├── Directory.Build.props
├── .editorconfig
├── justfile                               # Agregador de comandos (atalhos de dev, Docker, testes e CI)
├── Dockerfile
├── docker-compose.yml
└── TicketReservation.sln
```

### Documentação Detalhada
- [Documento Funcional](docs/documento-funcional.md) — requisitos, modelo de domínio, fluxos, contrato da API e roadmap.
- [ADR-0001: Exclusividade de Assento no PostgreSQL](docs/adr/0001-exclusividade-assento-transacao-postgresql.md) — contexto, alternativas avaliadas, decisão e critérios de verificação.

---

## Critérios de Aceite do Projeto

| Tema | Requisito | Critério de Verificação |
| :--- | :--- | :--- |
| **Primeira versão** | Reservar assento livre e confirmar em até 5 minutos | Relógio em `4min59s` gera ingresso; em `5min00s` expira e libera o assento |
| **Concorrência** | Disputa pelo assento dentro de transação no PostgreSQL | 100 reservas simultâneas → `1` criada (`201`), `99` em conflito (`409`), `1` reserva ativa no banco |
| **Consistência** | Chave de idempotência na confirmação | Confirmar 2x com a mesma `Idempotency-Key` retorna o mesmo ingresso e grava `1` emissão |
| **SOLID** | Inversão de dependência do relógio (`IClock`) | Testes de fronteira rodam sem esperar 5 min; `Domain` compila sem ASP.NET Core nem EF Core |
| **Desempenho** | Latência sob disputa vs. assentos distintos (k6) | Mesma carga nos dois cenários com publicação de configuração, `p95` e códigos HTTP |
| **CI** | Testes automáticos em Pull Requests | GitHub Actions executa formatação, build, testes unitários e de integração em cada PR |

---

## Como Executar

Pré-requisitos:
- [.NET 10 SDK](https://dotnet.microsoft.com/)
- [Docker / Docker Compose](https://www.docker.com/) (para o PostgreSQL)
- [just](https://github.com/casey/just) (opcional — agregador de comandos via `justfile`)
- [k6](https://k6.io/) (opcional — também pode ser executado via container `grafana/k6`)

### Atalhos com `just` (opcional)
```bash
just                  # Lista todos os comandos disponíveis
just doctor           # Verifica pré-requisitos do ambiente (Docker, .NET SDK, k6)
just setup            # Ativa .githooks e restaura pacotes NuGet
just db-up            # Sobe apenas o PostgreSQL e aguarda ficar pronto
just api              # Garante o PostgreSQL pronto e inicia a API local (:5195)
just up               # Sobe stack completa containerizada (PostgreSQL + API em :8080)
just test-unit        # Executa apenas testes unitários (sem container)
just test-integration # Garante PostgreSQL pronto e executa testes de integração/concorrência
just test-all         # Executa unitários + integração
just ci               # Espelho local do CI (format + build Release + todos os testes)
just down             # Para e remove os containers (preserva o volume do banco)
just clean-containers # Derruba containers e remove volumes (reset completo do banco)
```
> **Dica:** se a porta `5432` já estiver em uso na máquina, basta definir `POSTGRES_PORT=5433` (ex.: `POSTGRES_PORT=5433 just test-integration`).

### Documentação Interativa (Swagger UI / OpenAPI)
Em ambiente `Development` (padrão no `just up` e `just api`), a documentação fica disponível em:
- **Swagger UI:** `http://localhost:8080/swagger` (via `just up`) ou `http://localhost:5195/swagger` (via `just api`)
- **Especificação OpenAPI (JSON):** `/openapi/v1.json`

### Comandos nativos (`dotnet` / `docker compose`)

```bash
# 1. Ativar hooks de Git (formatação, detecção de segredos e Conventional Commits)
git config core.hooksPath .githooks

# 2. Subir o PostgreSQL local
docker compose up -d postgres

# 3. Restaurar dependências e compilar (com Roslyn Analyzers)
dotnet restore
dotnet build

# 4. Verificar ou corrigir formatação conforme .editorconfig
dotnet format whitespace --folder --verify-no-changes
dotnet format whitespace --folder

# 5. Executar testes unitários (sem precisar de banco)
dotnet test tests/TicketReservation.UnitTests/TicketReservation.UnitTests.csproj

# 6. Executar testes de integração e concorrência contra PostgreSQL
dotnet test tests/TicketReservation.IntegrationTests/TicketReservation.IntegrationTests.csproj

# 7. Subir a API localmente
dotnet run --project src/TicketReservation.Api/TicketReservation.Api.csproj
```

---

## Demonstração Principal: 100 Clientes Disputando o Último Assento

### 1. Subir PostgreSQL e API via Docker Compose
```bash
docker compose --profile full up -d --build
curl http://localhost:8080/health
```

### 2. Executar o teste de concorrência (xUnit + PostgreSQL)
```bash
dotnet test tests/TicketReservation.IntegrationTests/TicketReservation.IntegrationTests.csproj --verbosity normal
```
O teste `CreateReservation_100ConcurrentClientsSameSeat_CreatesExactlyOneAndReturns99Conflicts` dispara **100 requisições simultâneas** para o mesmo assento e valida:
- **1** resposta `201 Created`;
- **99** respostas `409 Conflict` (`ProblemDetails`);
- **1** única reserva ativa gravada no PostgreSQL.

### 3. Executar os cenários comparativos no k6
Veja instruções completas em [perf/README.md](perf/README.md):
```bash
# Disputa intensa pelo mesmo assento (100 VUs x 1 iteração -> 1x 201, 99x 409)
k6 run -e BASE_URL=http://localhost:8080 -e VUS=100 perf/same-seat-contention.js

# Reservas concorrentes em assentos distintos (100 VUs x 1 iteração -> 100x 201, 0x 409)
k6 run -e BASE_URL=http://localhost:8080 -e VUS=100 perf/distinct-seats.js
```

### 4. Consulta SQL de auditoria no PostgreSQL
```sql
SELECT r.id, r.seat_id, s.code AS seat_code, r.customer_email, r.status, r.created_at, r.expires_at
FROM reservations r
JOIN seats s ON s.id = r.seat_id
WHERE r.seat_id = '<SEAT_ID>'
  AND r.status IN ('Pending', 'Confirmed');
```
O índice parcial único `ux_reservations_active_seat` garante que esta consulta retorne **no máximo 1 linha** por assento.
