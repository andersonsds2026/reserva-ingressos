# ADR-0001: Exclusividade de Assento Garantida por Transação e Índice Parcial Único no PostgreSQL

- **Status:** Aceita
- **Data:** 30/11/2026
- **Decisores:** Anderson Santos

---

## 1. Contexto

A regra central do sistema **TicketReservation** é impedir que dois clientes reservem o mesmo assento simultaneamente, mesmo quando **100 requisições chegam ao mesmo tempo** disputando o último assento disponível.

Além disso:
- Uma reserva pendente tem validade estrita de **5 minutos**.
- Aos `5min00s`, uma reserva pendente não confirmada expira e o assento deve poder ser reservado novamente — mesmo que o worker de limpeza em background ainda não tenha executado.
- O domínio (`TicketReservation.Domain`) deve permanecer isolado de frameworks (sem dependência de ASP.NET Core ou EF Core), decidindo as regras de validade e transição de estado.

---

## 2. Opções Consideradas

### Opção 1 — Verificação apenas em memória / aplicação (`lock` ou `SemaphoreSlim`)
- **Prós:** Simples de implementar em uma única instância da API.
- **Contras:** Quebra completamente com múltiplas instâncias (escala horizontal), não protege contra acessos concorrentes de workers/outras conexões ao banco e não garante integridade no armazenamento.

### Opção 2 — Lock distribuído externo (ex.: Redis / Redlock) sem restrição no banco
- **Prós:** Funciona com múltiplas instâncias e reduz contenção no banco.
- **Contras:** Adiciona dependência operacional extra no MVP, ainda exige salvaguarda no banco contra falhas de TTL/clock skew e foge da decisão arquitetural de concentrar a garantia de exclusividade no PostgreSQL.

### Opção 3 — Transação no PostgreSQL com bloqueio de linha no assento (`SELECT ... FOR UPDATE`) + Índice Parcial Único (Escolhida)
- **Prós:**
  - Serializa de forma determinística todas as tentativas simultâneas para o **mesmo assento**, sem bloquear reservas de **assentos distintos**.
  - Permite que, dentro da mesma transação, uma reserva `Pending` vencida (`now >= ExpiresAt`) seja marcada como `Expired` antes da inserção da nova reserva, respeitando a fronteira exata de 5 minutos sem depender do worker.
  - O índice parcial único no PostgreSQL atua como **invariante definitiva** no nível do banco:
    ```sql
    CREATE UNIQUE INDEX ux_reservations_active_seat
    ON reservations (seat_id)
    WHERE status IN ('Pending', 'Confirmed');
    ```
    Mesmo que um bug na aplicação tente gravar duas reservas ativas para o mesmo assento, o PostgreSQL rejeita a segunda escrita.
- **Contras:**
  - Sob disputa extrema pelo mesmo assento, as requisições concorrentes aguardam brevemente a liberação do lock de linha (comportamento esperado e medido explicitamente nos testes de desempenho com k6).

---

## 3. Decisão

Adotamos a **Opção 3**:

1. **Responsabilidade do Domínio:** Validar regras de negócio (validade de 5 minutos via `IClock`, transições válidas de estado, emissão de `Ticket` e regra de idempotência), sem depender de banco de dados ou ASP.NET Core.
2. **Responsabilidade do PostgreSQL (Infraestrutura):**
   - Executar a criação da reserva dentro de uma transação explícita bloqueando a linha do assento alvo com `SELECT ... FOR UPDATE`.
   - Expirar imediatamente qualquer reserva `Pending` daquele assento cujo `ExpiresAt <= IClock.UtcNow`.
   - Inserir a nova reserva protegida pelo índice parcial único `ux_reservations_active_seat` (`WHERE status IN ('Pending', 'Confirmed')`).
   - Traduzir conflitos de ocupação ou violação de unicidade (`23505`) para `409 Conflict` (`ProblemDetails`).

---

## 4. Consequências

- **Positivas:**
  - Garantia forte (ACID) de que nunca haverá duas reservas ativas para o mesmo assento, independentemente do número de instâncias da API.
  - Alta concorrência para assentos diferentes, pois o lock ocorre apenas na linha do assento disputado.
  - Testável de ponta a ponta com PostgreSQL real em testes automatizados e CI.
- **Negativas / Trade-offs:**
  - Aumento de latência sob contenção severa no mesmo assento (o que será quantificado e comparado com o cenário sem contenção usando **k6**).
  - Uso de recursos específicos do PostgreSQL (índice parcial único e `FOR UPDATE`), exigindo PostgreSQL nos testes de integração/concorrência.

---

## 5. Como Verificar Esta Decisão

1. **Teste automatizado de concorrência (xUnit + PostgreSQL):**
   - Disparar **100 requisições simultâneas** de reserva com clientes distintos para o mesmo assento.
   - Verificar que exatamente **1** retorna `201 Created` e **99** retornam `409 Conflict`.
2. **Auditoria direta no PostgreSQL:**
   ```sql
   SELECT r.id, r.seat_id, s.code AS seat_code, r.customer_email, r.status, r.created_at, r.expires_at
   FROM reservations r
   JOIN seats s ON s.id = r.seat_id
   WHERE r.seat_id = '<SEAT_ID>'
     AND r.status IN ('Pending', 'Confirmed');
   ```
   - O resultado deve retornar **exatamente 1 linha**.
3. **Teste de desempenho (k6):**
   - Comparar o percentil 95 (`p95`) da latência e a distribuição de códigos HTTP entre o cenário de disputa pelo mesmo assento e o cenário de assentos distintos sob a mesma carga.
