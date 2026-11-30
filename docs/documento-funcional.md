# Documento Funcional — Sistema de Reserva de Ingressos (`TicketReservation`)

**Versão:** 2.0  
**Data:** 30/11/2026  
**Stack:** C# (.NET 10), ASP.NET Core, PostgreSQL, EF Core, xUnit, k6, Docker e GitHub Actions  
**Arquitetura:** Monólito Modular (Clean Architecture)

---

## 1. Visão Geral e Objetivo

O **TicketReservation** é uma API REST para gerenciamento de eventos, assentos e reserva de ingressos com **exclusividade de assento garantida em banco de dados**, **expiração determinística em 5 minutos** e **confirmação idempotente de compra**.

O objetivo principal é resolver o problema clássico de disputa concorrente por assentos limitados: **100 clientes podem tentar reservar o último assento simultaneamente**, e o sistema garante que **apenas 1** consiga a reserva enquanto os outros **99** recebem conflito (`409 Conflict`), sem jamais permitir dupla reserva ou emissão duplicada de ingressos.

### 1.1 Escopo do Projeto
- Cadastro e consulta de eventos e seus assentos numerados (`Seat`).
- Reserva temporária de um **assento específico** com prazo exato de **5 minutos**.
- Confirmação de compra dentro do prazo com **emissão de ingresso (`Ticket`)** e suporte a **chave de idempotência**.
- Cancelamento manual e expiração automática de reservas pendentes vencidas, liberando o assento para novas reservas.
- Controle de concorrência dentro de transação no **PostgreSQL** garantindo exclusividade do assento.
- Inversão de dependência do relógio (`IClock`) no domínio para testes determinísticos de fronteira (`4min59s` vs `5min`).
- Testes automatizados de unidade, integração/concorrência (xUnit) e testes de desempenho sob disputa vs. assentos distintos (**k6**).
- Pipeline de integração contínua (**GitHub Actions**) executando testes de domínio e integração a cada Pull Request.

### 1.2 Fora do Escopo (Evoluções Futuras)
- Integração com gateway de pagamento real (no escopo atual, a confirmação de compra simula a aprovação do pagamento e emite o ingresso).
- Autenticação/autorização completa (JWT/OAuth) e geração de PDF/QR Code visual.
- Precificação dinâmica ou múltiplos lotes por setor.

---

## 2. Atores (Perfis de Uso)

| Ator | Descrição | Principais Ações |
| :--- | :--- | :--- |
| **Organizador** | Responsável pela criação dos eventos e mapa de assentos | Cadastrar eventos com seus assentos e acompanhar disponibilidade |
| **Cliente** | Usuário interessado em adquirir um assento | Consultar eventos/assentos, reservar um assento por 5 min, consultar, confirmar (com idempotência) ou cancelar a reserva |
| **Sistema (Worker)** | Processo automatizado em segundo plano | Identificar reservas pendentes expiradas, marcá-las como `Expired` e manter a higiene do estado no banco |

---

## 3. Modelo Conceitual de Domínio

O projeto `TicketReservation.Domain` **não possui referência** ao ASP.NET Core nem ao Entity Framework Core. Ele concentra todas as entidades, regras de transição de estado, invariantes e a interface de relógio (`IClock`).

### 3.1 Entidade `Event` (Evento)
Representa um evento que disponibiliza um conjunto de assentos para reserva.

| Campo | Tipo | Regra / Descrição |
| :--- | :--- | :--- |
| `Id` | `Guid` | Identificador único do evento |
| `Name` | `string` | Nome do evento (obrigatório) |
| `Date` | `DateTimeOffset` | Data e hora do evento em UTC (deve ser futura no cadastro) |
| `Seats` | `IReadOnlyCollection<Seat>` | Coleção de assentos vinculados ao evento |

### 3.2 Entidade `Seat` (Assento)
Representa um assento individual e exclusivo de um evento (ex.: `A1`, `A2`, `B10`).

| Campo | Tipo | Regra / Descrição |
| :--- | :--- | :--- |
| `Id` | `Guid` | Identificador único do assento |
| `EventId` | `Guid` | Referência ao evento |
| `Code` | `string` | Código único do assento dentro do evento (ex.: `A1`) |

### 3.3 Entidade `Reservation` (Reserva)
Representa a solicitação de reserva temporária de um assento específico por um cliente.

| Campo | Tipo | Regra / Descrição |
| :--- | :--- | :--- |
| `Id` | `Guid` | Identificador único da reserva |
| `EventId` | `Guid` | Referência ao evento |
| `SeatId` | `Guid` | Referência ao assento reservado |
| `CustomerEmail` | `string` | E-mail do cliente (obrigatório e formato válido) |
| `Status` | `ReservationStatus` | Estado atual da reserva (`Pending`, `Confirmed`, `Cancelled`, `Expired`) |
| `CreatedAt` | `DateTimeOffset` | Instante de criação em UTC (fornecido por `IClock`) |
| `ExpiresAt` | `DateTimeOffset` | Prazo limite para confirmação: `CreatedAt + 5 minutos` |
| `ConfirmedAt` | `DateTimeOffset?` | Instante da confirmação (quando `Confirmed`) |
| `CancelledAt` | `DateTimeOffset?` | Instante do cancelamento (quando `Cancelled`) |

### 3.4 Entidade `Ticket` (Ingresso)
Representa o ingresso emitido após a confirmação bem-sucedida de uma reserva.

| Campo | Tipo | Regra / Descrição |
| :--- | :--- | :--- |
| `Id` | `Guid` | Identificador único do ingresso |
| `ReservationId` | `Guid` | Referência única (`UNIQUE`) à reserva confirmada |
| `EventId` | `Guid` | Referência ao evento |
| `SeatId` | `Guid` | Referência ao assento |
| `Code` | `string` | Código único do ingresso emitido |
| `IdempotencyKey` | `string` | Chave de idempotência utilizada na confirmação (`UNIQUE` por reserva) |
| `IssuedAt` | `DateTimeOffset` | Instante da emissão em UTC |

### 3.5 Interface `IClock` (Inversão de Dependência — SOLID)
Interface pequena no domínio para fornecer o instante atual em UTC (`DateTimeOffset UtcNow { get; }`), permitindo testar regras de fronteira (`4min59s` e `5min00s`) de forma determinística e instantânea, sem depender de `DateTime.UtcNow` nem aguardar tempo real.

### 3.6 Enum `ReservationStatus`
- `Pending`: reserva ativa com bloqueio temporário do assento por 5 minutos.
- `Confirmed`: compra confirmada dentro do prazo; ingresso emitido e assento ocupado definitivamente.
- `Cancelled`: reserva cancelada manualmente; assento liberado para novas reservas.
- `Expired`: reserva não confirmada antes de completar 5 minutos; assento liberado para novas reservas.

### 3.7 Ciclo de Vida da Reserva

```mermaid
stateDiagram-v2
    [*] --> Pending: Reservar assento livre (ExpiresAt = now + 5min)
    Pending --> Confirmed: Confirmar com now < ExpiresAt (emite Ticket)
    Pending --> Expired: now >= ExpiresAt (libera assento)
    Pending --> Cancelled: Cancelar reserva (libera assento)
    Confirmed --> [*]
    Cancelled --> [*]
    Expired --> [*]
```

---

## 4. Arquitetura e Componentes

O sistema adota um **Monólito Modular** organizado em camadas com inversão de dependência:

```mermaid
flowchart LR
    Client["Cliente / k6"] --> Api["TicketReservation.Api\n(ASP.NET Core Endpoints + ProblemDetails)"]
    Api --> App["TicketReservation.Application\n(Casos de Uso + DTOs)"]
    App --> Domain["TicketReservation.Domain\n(Entidades, Regras, IClock, Contratos)\nSem ref. a EF Core ou ASP.NET"]
    App --> Infra["TicketReservation.Infrastructure\n(EF Core, PostgreSQL, Transações, Worker)"]
    Infra --> Domain
    Infra --> PG[("PostgreSQL\nLock de Assento +\nÍndice Parcial Único")]
```

A decisão arquitetural detalhada sobre como o PostgreSQL garante a exclusividade do assento está registrada em [ADR-0001](adr/0001-exclusividade-assento-transacao-postgresql.md).

---

## 5. Requisitos Funcionais e Critérios de Aceite

### RF01 — Cadastrar e Consultar Eventos e Assentos
- **Ator:** Organizador / Cliente
- **Descrição:** Cadastrar eventos futuros com sua lista de assentos numerados, listar eventos e consultar os assentos de um evento com disponibilidade atualizada.
- **Critério de aceite:**
  - Validar nome não vazio, data futura e ao menos 1 assento sem códigos duplicados.
  - Retornar `404 Not Found` para eventos inexistentes.

### RF02 — Reservar Assento Livre por 5 Minutos (Primeira Versão)
- **Ator:** Cliente
- **Descrição:** Reservar um assento disponível de um evento futuro por exatamente **5 minutos**.
- **Critério de aceite:**
  - Criar reserva `Pending` com `ExpiresAt = UtcNow + 5 minutos`.
  - Se o assento possuir uma reserva `Pending` vencida (`UtcNow >= ExpiresAt`), ela é marcada como `Expired` na mesma transação e o assento pode ser reservado novamente.
  - Se o assento já possuir reserva ativa (`Pending` dentro do prazo ou `Confirmed`), retornar `409 Conflict`.

### RF03 — Confirmar Compra e Emitir Ingresso (Fronteira de 5 Minutos)
- **Ator:** Cliente
- **Descrição:** Confirmar uma reserva pendente dentro do prazo de 5 minutos, gerando um ingresso (`Ticket`).
- **Critério de aceite:**
  - Com o relógio de teste em **`4min59s`** (`UtcNow < ExpiresAt`), a confirmação altera a reserva para `Confirmed` e gera 1 `Ticket`.
  - Aos **`5min00s`** (`UtcNow >= ExpiresAt`), a reserva pendente expira (`Expired`), a confirmação falha com `409 Conflict` e o assento pode ser reservado novamente.

### RF04 — Disputa Concorrente pelo Mesmo Assento (PostgreSQL)
- **Ator:** Sistema / Múltiplos Clientes
- **Descrição:** Garantir exclusividade do assento dentro de uma transação no PostgreSQL sob alta concorrência.
- **Critério de aceite:**
  - Ao disparar **100 reservas simultâneas** com chaves/clientes distintos para o mesmo assento:
    - **1** requisição recebe `201 Created` (reserva criada);
    - **99** requisições recebem `409 Conflict`;
    - A consulta no PostgreSQL confirma **exatamente 1 reserva ativa** para o assento.

### RF05 — Confirmação Idempotente da Compra (Consistência)
- **Ator:** Cliente
- **Descrição:** Aceitar uma chave de idempotência (`Idempotency-Key`) na confirmação da compra para tolerar reenvios por falhas de rede.
- **Critério de aceite:**
  - Enviar a mesma confirmação **duas vezes com a mesma `Idempotency-Key`** retorna o **mesmo ingresso** nas duas respostas (`200 OK`) e o banco registra **apenas 1 emissão** na tabela de ingressos.
  - Enviar confirmação para uma reserva já confirmada com uma chave diferente retorna `409 Conflict`.

### RF06 — Cancelar Reserva Pendente e Expiração em Background
- **Ator:** Cliente / Sistema (Worker)
- **Descrição:** Permitir cancelamento manual de uma reserva `Pending` e executar periodicamente um worker em background que marca reservas vencidas como `Expired`.
- **Critério de aceite:**
  - Cancelar uma reserva `Pending` muda seu status para `Cancelled` e libera o assento imediatamente.
  - O worker marca reservas `Pending` com `ExpiresAt <= UtcNow` como `Expired` de forma segura e idempotente.

---

## 6. Regras de Negócio

| Código | Regra |
| :--- | :--- |
| **RN01** | Todo evento deve ter nome não vazio, data futura em UTC e ao menos um assento com código único no evento. |
| **RN02** | Um assento pode possuir **no máximo uma reserva ativa** (`Pending` ou `Confirmed`) por vez — garantido pelo domínio e por constraint/índice parcial único no PostgreSQL. |
| **RN03** | Não é permitido reservar assentos de eventos cuja data já passou. |
| **RN04** | Toda reserva pendente tem validade estrita de **5 minutos** (`ExpiresAt = CreatedAt + 5min`). |
| **RN05** | A confirmação só é válida enquanto `IClock.UtcNow < ExpiresAt` (aos `4min59s` confirma e gera ingresso; aos `5min00s` expira, mesmo que o worker ainda não tenha rodado). |
| **RN06** | Toda confirmação exige uma `Idempotency-Key` não vazia; reenvios com a mesma chave retornam o mesmo ingresso sem duplicar registros no banco. |
| **RN07** | Toda mudança de estado deve respeitar o ciclo de vida definido na Seção 3.7. |

---

## 7. Fluxos Principais

### 7.1 Reserva de Assento com Exclusividade no PostgreSQL

```mermaid
sequenceDiagram
    actor Cliente
    participant API as TicketReservation.Api
    participant App as Application (CreateReservation)
    participant Domain as Domain (Reservation + IClock)
    participant PG as PostgreSQL

    Cliente->>API: POST /api/reservations (eventId, seatId, customerEmail)
    API->>App: Executar CreateReservationUseCase
    App->>PG: BEGIN TRANSACTION + SELECT seat FOR UPDATE
    App->>PG: Consultar reserva ativa do assento
    alt Existe reserva Pending vencida (now >= ExpiresAt)
        App->>Domain: Marcar reserva anterior como Expired
    end
    alt Assento livre
        App->>Domain: Criar Reservation(Pending, now, now + 5min)
        App->>PG: INSERT reservation + COMMIT
        API-->>Cliente: 201 Created (reservationId, seatId, expiresAt)
    else Assento já ocupado (Pending válido ou Confirmed)
        App->>PG: ROLLBACK
        API-->>Cliente: 409 Conflict (ProblemDetails)
    end
```

### 7.2 Confirmação Idempotente da Compra

```mermaid
sequenceDiagram
    actor Cliente
    participant API as TicketReservation.Api
    participant App as Application (ConfirmReservation)
    participant Domain as Domain (Reservation + Ticket + IClock)
    participant PG as PostgreSQL

    Cliente->>API: POST /api/reservations/{id}/confirm (Header: Idempotency-Key)
    API->>App: Executar ConfirmReservationUseCase
    App->>PG: BEGIN TRANSACTION + carregar Reservation e Ticket existente
    alt Já existe Ticket com mesma Idempotency-Key para esta reserva
        App->>PG: COMMIT (sem nova escrita)
        API-->>Cliente: 200 OK (mesmo Ticket já emitido)
    else Reserva Pending e now < ExpiresAt
        App->>Domain: reservation.Confirm(now) + emitir Ticket(idempotencyKey)
        App->>PG: UPDATE reservation + INSERT ticket + COMMIT
        API-->>Cliente: 200 OK (Ticket recém-emitido)
    else Reserva vencida (now >= ExpiresAt) ou status inválido
        App->>Domain: Marcar como Expired (se vencida)
        App->>PG: COMMIT/ROLLBACK
        API-->>Cliente: 409 Conflict (ProblemDetails)
    end
```

---

## 8. Requisitos Não Funcionais

- **SOLID e Isolamento do Domínio:** `TicketReservation.Domain` compila sem nenhuma dependência de ASP.NET Core ou EF Core. O tempo é injetado via `IClock`.
- **Concorrência e Integridade no PostgreSQL:** Disputa pelo assento protegida dentro de transação (`SELECT ... FOR UPDATE` no assento + índice parcial único `WHERE status IN ('Pending', 'Confirmed')`).
- **Idempotência:** Restrição `UNIQUE` no banco garantindo emissão única por reserva/chave de idempotência.
- **Desempenho (k6):** Scripts de teste de carga em `perf/` comparando dois cenários com a mesma carga:
  1. Disputa intensa pelo **mesmo assento**;
  2. Reservas concorrentes em **assentos distintos**.
  - Métricas publicadas: configuração do teste, **latência p95** e **contagem de respostas por código HTTP**.
- **Padronização de Erros:** RFC 7807 (`ProblemDetails`) distinguindo validação (`400`), recurso inexistente (`404`) e conflito de negócio/concorrência (`409`).
- **Integração Contínua (GitHub Actions):** Workflow em `.github/workflows/ci.yml` executando testes unitários e testes de integração em PostgreSQL a cada Pull Request.

---

## 9. Contrato da API

| Método | Rota | Cabeçalhos / Corpo | Descrição | Códigos Esperados |
| :--- | :--- | :--- | :--- | :--- |
| `POST` | `/api/events` | `{ name, date, seatCodes }` | Cadastrar evento com seus assentos | `201`, `400` |
| `GET` | `/api/events` | — | Listar eventos cadastrados | `200` |
| `GET` | `/api/events/{id}` | — | Consultar detalhes e assentos do evento | `200`, `404` |
| `POST` | `/api/reservations` | `{ eventId, seatId, customerEmail }` | Reservar um assento por 5 minutos | `201`, `400`, `404`, `409` |
| `GET` | `/api/reservations/{id}` | — | Consultar detalhes e status da reserva | `200`, `404` |
| `POST` | `/api/reservations/{id}/confirm` | Header `Idempotency-Key` | Confirmar reserva e emitir ingresso | `200`, `400`, `404`, `409` |
| `POST` | `/api/reservations/{id}/cancel` | — | Cancelar reserva pendente e liberar assento | `200`, `404`, `409` |

---

## 10. Roadmap de Implementação (Alinhado aos Critérios de Aceite)

1. **Fase 1 — Domínio + SOLID (`IClock`) + Testes Unitários:**
   - Implementar `Event`, `Seat`, `Reservation`, `Ticket`, `ReservationStatus`, `IClock` e exceções de domínio sem referência a EF Core/ASP.NET Core.
   - Cobrir com xUnit os testes de fronteira: `4min59s` confirma e gera ingresso; `5min00s` expira e libera o assento.
2. **Fase 2 — Aplicação (Casos de Uso + Idempotência):**
   - Implementar casos de uso de eventos, reserva de assento, confirmação idempotente, cancelamento e expiração, com testes unitários.
3. **Fase 3 — Infraestrutura (PostgreSQL + EF Core + Transações + Worker):**
   - Configurar `AppDbContext`, migrations, `SELECT ... FOR UPDATE`, índice parcial único de assento ativo, constraint de idempotência, `ReservationExpirationWorker` e `docker-compose.yml` com PostgreSQL.
4. **Fase 4 — API REST + Testes de Integração e Concorrência (100 clientes):**
   - Expor endpoints REST com `ProblemDetails` e OpenAPI.
   - Implementar testes de integração reais contra PostgreSQL validando: 100 reservas simultâneas no mesmo assento (`1` sucesso, `99` conflitos, `1` reserva ativa no banco) e confirmação idempotente dupla (`1` ingresso emitido).
5. **Fase 5 — Desempenho com k6:**
   - Criar scripts k6 comparando disputa pelo mesmo assento vs. assentos distintos sob a mesma carga, coletando p95 e distribuição de códigos HTTP.
6. **Fase 6 — GitHub Actions (CI) e Demonstração Final no README:**
   - Configurar workflow de CI rodando testes de domínio e integração em Pull Requests.
   - Publicar no `README.md` o roteiro completo e reproduzível dos 100 clientes disputando o último assento, a consulta SQL de auditoria e os resultados medidos do k6.
