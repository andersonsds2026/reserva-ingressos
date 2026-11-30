# TicketReservation — Sistema de Reserva de Ingressos

API REST em **C# (.NET 10)** e **PostgreSQL** para reserva temporária de assentos com exclusividade transacional, expiração determinística em **5 minutos**, confirmação **idempotente** com emissão de ingresso e testes de concorrência/desempenho (**xUnit** e **k6**).

> **Status atual:** Fase inicial — documentação funcional, decisão de arquitetura (ADR) e estrutura da solution em monólito modular configuradas; pronto para início da implementação da Fase 1 (Domínio).

---

## O Problema

Em vendas de ingressos para eventos concorridos, dezenas ou centenas de clientes disputam os mesmos assentos ao mesmo tempo. Sem controle adequado, o sistema sofre com:
- **Overbooking:** dois clientes reservando o mesmo assento simultaneamente;
- **Estoque travado:** reservas abandonadas que nunca liberam o assento;
- **Emissão duplicada:** reenvios de confirmação por falhas de rede gerando dois ingressos para a mesma reserva.

O **TicketReservation** resolve esses três problemas com:
1. **Exclusividade de assento no PostgreSQL:** disputa protegida por transação (`SELECT ... FOR UPDATE`) e índice parcial único para reservas ativas.
2. **Prazo exato de 5 minutos com relógio invertido (`IClock`):** aos `4min59s` a confirmação emite o ingresso; aos `5min00s` a reserva expira e o assento volta a ficar livre — testável de forma instantânea sem esperar 5 minutos reais.
3. **Confirmação idempotente (`Idempotency-Key`):** reenviar a mesma confirmação retorna o mesmo ingresso e garante apenas uma emissão no banco.

---

## Stack Tecnológica

- **Linguagem & Runtime:** C# / .NET 10 (`ASP.NET Core`)
- **Banco de Dados & ORM:** PostgreSQL + Entity Framework Core
- **Testes Automatizados:** xUnit (testes unitários de domínio/aplicação e testes de integração/concorrência)
- **Testes de Carga:** k6
- **Infraestrutura Local & CI:** Docker Compose + GitHub Actions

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
├── docs/
│   ├── documento-funcional.md
│   └── adr/
│       └── 0001-exclusividade-assento-transacao-postgresql.md
├── src/
│   ├── TicketReservation.Domain/          # Entidades, enums, exceções, IClock e contratos
│   ├── TicketReservation.Application/     # Casos de uso e DTOs
│   ├── TicketReservation.Infrastructure/  # EF Core, PostgreSQL, transações e worker
│   └── TicketReservation.Api/             # Endpoints HTTP e tratamento global de erros
├── tests/
│   ├── TicketReservation.UnitTests/       # Testes unitários (fronteira 4min59s / 5min, SOLID)
│   └── TicketReservation.IntegrationTests/# Testes contra PostgreSQL (100 reservas, idempotência)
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
| **CI** | Testes automáticos em Pull Requests | GitHub Actions executa testes unitários e de integração em cada PR |

---

## Como Executar (em construção)

Pré-requisitos previstos:
- [.NET 10 SDK](https://dotnet.microsoft.com/)
- [Docker / Docker Compose](https://www.docker.com/) (para o PostgreSQL)
- [k6](https://k6.io/) (para os testes de desempenho)

```bash
# Restaurar dependências e compilar a solution
dotnet restore
dotnet build

# Executar testes (após implementação das fases 1–4)
dotnet test
```

---

## Demonstração Principal (Planejada): 100 Clientes Disputando o Último Assento

Ao concluir as fases de implementação e testes de carga, esta seção trará o roteiro executável passo a passo contendo:
1. Subida do PostgreSQL e da API via Docker Compose;
2. Seed de um evento com assentos de exemplo;
3. Execução do teste de disputa com **100 clientes simultâneos** pelo último assento (xUnit e k6);
4. Saída esperada (`1` resposta `201 Created`, `99` respostas `409 Conflict`, latência `p95`);
5. Consulta SQL de auditoria confirmando o único vencedor no PostgreSQL:

```sql
SELECT r.id, s.code AS seat_code, r.customer_email, r.status, r.created_at, r.expires_at
FROM reservations r
JOIN seats s ON s.id = r.seat_id
WHERE r.seat_id = '<SEAT_ID>'
  AND r.status IN ('Pending', 'Confirmed');
```
