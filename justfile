# TicketReservation — Agregador de comandos do projeto
set shell := ["bash", "-uc"]
set windows-shell := ["powershell.exe", "-NoLogo", "-Command"]

sln := "TicketReservation.sln"
api_proj := "src/TicketReservation.Api/TicketReservation.Api.csproj"
unit_proj := "tests/TicketReservation.UnitTests/TicketReservation.UnitTests.csproj"
integration_proj := "tests/TicketReservation.IntegrationTests/TicketReservation.IntegrationTests.csproj"

# Porta configurável do PostgreSQL (ex.: POSTGRES_PORT=5433 just api)
export POSTGRES_PORT := env("POSTGRES_PORT", "5432")
export ConnectionStrings__DefaultConnection := env(
    "ConnectionStrings__DefaultConnection",
    "Host=localhost;Port=" + POSTGRES_PORT + ";Database=ticket_reservation;Username=postgres;Password=postgres"
)
export TEST_POSTGRES_CONNECTION_STRING := env(
    "TEST_POSTGRES_CONNECTION_STRING",
    "Host=localhost;Port=" + POSTGRES_PORT + ";Database=ticket_reservation_test;Username=postgres;Password=postgres"
)

# Lista todos os comandos disponíveis
default:
    @just --list

# ==============================================================================
# Diagnóstico, Setup, Formatação e Build
# ==============================================================================

# Verifica se as ferramentas necessárias estão instaladas e prontas (Linux/macOS)
[unix]
doctor:
    #!/usr/bin/env bash
    set -euo pipefail
    missing=0

    echo "Verificando pré-requisitos do ambiente..."

    if command -v docker >/dev/null 2>&1; then
      echo "  [OK]    docker ($(docker --version))"
      if docker compose version >/dev/null 2>&1; then
        echo "  [OK]    docker compose ($(docker compose version --short))"
      else
        echo "  [ERRO]  docker compose não encontrado — instale o plugin Docker Compose"
        missing=1
      fi
      if docker info >/dev/null 2>&1; then
        echo "  [OK]    Docker daemon em execução"
      else
        echo "  [ERRO]  Docker daemon não está respondendo — inicie o serviço Docker"
        missing=1
      fi
    else
      echo "  [ERRO]  docker não encontrado — https://docs.docker.com/get-docker/"
      missing=1
    fi

    if command -v dotnet >/dev/null 2>&1; then
      echo "  [OK]    dotnet SDK ($(dotnet --version))"
    else
      echo "  [AVISO] dotnet SDK não encontrado (necessário para dev/testes locais; dispensável para 'just up') — https://dotnet.microsoft.com/"
    fi

    if command -v k6 >/dev/null 2>&1; then
      echo "  [OK]    k6 ($(k6 version | head -n 1))"
    else
      echo "  [INFO]  k6 não encontrado (opcional — veja perf/README.md para executar via grafana/k6 no Docker)"
    fi

    if [ "$missing" -ne 0 ]; then
      echo ""
      echo "Corrija os itens marcados com [ERRO] antes de subir os containers."
      exit 1
    fi

    echo ""
    echo "Ambiente pronto!"

# Verifica se as ferramentas necessárias estão instaladas e prontas (Windows)
[windows]
doctor:
    #!powershell.exe
    $ErrorActionPreference = "Stop"
    $missing = 0

    Write-Host "Verificando pré-requisitos do ambiente..."

    if (Get-Command docker -ErrorAction SilentlyContinue) {
      Write-Host "  [OK]    docker ($(docker --version))"
      docker compose version *> $null
      if ($LASTEXITCODE -eq 0) {
        Write-Host "  [OK]    docker compose ($(docker compose version --short))"
      } else {
        Write-Host "  [ERRO]  docker compose não encontrado — instale o Docker Desktop"
        $missing = 1
      }
      docker info *> $null
      if ($LASTEXITCODE -eq 0) {
        Write-Host "  [OK]    Docker daemon em execução"
      } else {
        Write-Host "  [ERRO]  Docker daemon não está respondendo — inicie o Docker Desktop"
        $missing = 1
      }
    } else {
      Write-Host "  [ERRO]  docker não encontrado — https://docs.docker.com/get-docker/"
      $missing = 1
    }

    if (Get-Command dotnet -ErrorAction SilentlyContinue) {
      Write-Host "  [OK]    dotnet SDK ($(dotnet --version))"
    } else {
      Write-Host "  [AVISO] dotnet SDK não encontrado (necessário para dev/testes locais; dispensável para 'just up') — https://dotnet.microsoft.com/"
    }

    if (Get-Command k6 -ErrorAction SilentlyContinue) {
      Write-Host "  [OK]    k6 ($(k6 version | Select-Object -First 1))"
    } else {
      Write-Host "  [INFO]  k6 não encontrado (opcional — veja perf/README.md para executar via grafana/k6 no Docker)"
    }

    if ($missing -ne 0) {
      Write-Host ""
      Write-Host "Corrija os itens marcados com [ERRO] antes de subir os containers."
      exit 1
    }

    Write-Host ""
    Write-Host "Ambiente pronto!"

# Configura hooks do Git e restaura pacotes NuGet
setup:
    git config core.hooksPath .githooks
    dotnet restore {{sln}}

# Aplica formatação C# conforme .editorconfig
fmt:
    dotnet format whitespace --folder

# Verifica formatação C# sem modificar arquivos
fmt-check:
    dotnet format whitespace --folder --verify-no-changes

# Compila a solution em modo Debug
build:
    dotnet build {{sln}}

# Compila em Release tratando warnings de analyzers como erro (como no CI)
build-release:
    dotnet build {{sln}} --configuration Release -p:TreatWarningsAsErrors=true

# ==============================================================================
# Containers e Execução da API
# ==============================================================================

# Sobe apenas o PostgreSQL e aguarda ficar pronto para conexões
db-up:
    docker compose up -d --wait postgres

# Garante o PostgreSQL pronto e inicia a API localmente (modo desenvolvimento)
api: db-up
    dotnet run --project {{api_proj}}

# Sobe a stack completa containerizada (PostgreSQL + API em http://localhost:8080)
up:
    docker compose --profile full up -d --build --wait

# Para e remove os containers da stack preservando o volume do banco
down:
    docker compose --profile full down

# Derruba a stack e remove volumes/órfãos (limpeza completa do banco)
clean-containers:
    docker compose --profile full down -v --remove-orphans

# ==============================================================================
# Testes (separados por tipo) e Validação Completa
# ==============================================================================

# Executa apenas testes unitários (Domínio e Aplicação, sem container)
test-unit:
    dotnet test {{unit_proj}} --verbosity normal

# Garante o PostgreSQL pronto e executa testes de integração e concorrência
test-integration: db-up
    dotnet test {{integration_proj}} --verbosity normal

# Executa toda a suíte de testes (unitários + integração)
test-all: test-unit test-integration

# Executa localmente o equivalente completo ao pipeline de CI
ci: fmt-check build-release db-up
    dotnet test {{unit_proj}} --configuration Release --no-build --verbosity normal
    dotnet test {{integration_proj}} --configuration Release --no-build --verbosity normal

# ==============================================================================
# Testes de Carga (k6 — requer API em execução, ex.: via `just up`)
# ==============================================================================

# Executa teste k6 de disputa pelo mesmo assento (padrão: 100 VUs)
perf-contention vus="100" base_url="http://localhost:8080":
    k6 run -e BASE_URL={{base_url}} -e VUS={{vus}} perf/same-seat-contention.js

# Executa teste k6 em assentos distintos sob a mesma carga (padrão: 100 VUs)
perf-distinct vus="100" base_url="http://localhost:8080":
    k6 run -e BASE_URL={{base_url}} -e VUS={{vus}} perf/distinct-seats.js

# Executa ambos os cenários k6 em sequência para comparação
perf-all vus="100" base_url="http://localhost:8080": (perf-contention vus base_url) (perf-distinct vus base_url)
