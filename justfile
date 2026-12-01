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
# Setup, Formatação e Build
# ==============================================================================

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
