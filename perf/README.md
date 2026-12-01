# Testes de Desempenho com k6

Estes scripts comparam o comportamento da API sob a **mesma carga** (`100 VUs` simultâneos × `1 iteração`) em dois cenários:

1. **`same-seat-contention.js`**: 100 clientes disputando o **mesmo assento** (contenção no lock `SELECT ... FOR UPDATE`).
2. **`distinct-seats.js`**: 100 clientes reservando **100 assentos distintos** (sem contenção entre linhas no PostgreSQL).

## Como executar

Suba o PostgreSQL e a API (por exemplo, em `http://localhost:8080`):

```bash
docker compose --profile full up -d --build
```

### Com `k6` instalado localmente
```bash
k6 run -e BASE_URL=http://localhost:8080 -e VUS=100 perf/same-seat-contention.js
k6 run -e BASE_URL=http://localhost:8080 -e VUS=100 perf/distinct-seats.js
```

### Sem `k6` instalado (usando Docker)
```bash
docker run --rm --network host -v "$PWD/perf:/scripts" grafana/k6 run \
  -e BASE_URL=http://localhost:8080 -e VUS=100 /scripts/same-seat-contention.js

docker run --rm --network host -v "$PWD/perf:/scripts" grafana/k6 run \
  -e BASE_URL=http://localhost:8080 -e VUS=100 /scripts/distinct-seats.js
```

## Critérios de comparação esperados

| Cenário | Carga | HTTP `201` | HTTP `409` | Observação |
| :--- | :--- | :---: | :---: | :--- |
| **Mesmo assento** | 100 VUs × 1 iter | `1` | `99` | Lock de linha serializa requisições do mesmo assento |
| **Assentos distintos** | 100 VUs × 1 iter | `100` | `0` | Locks independentes permitem paralelismo total |
