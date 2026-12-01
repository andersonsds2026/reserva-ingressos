FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Directory.Build.props .editorconfig TicketReservation.sln ./
COPY src/TicketReservation.Domain/TicketReservation.Domain.csproj src/TicketReservation.Domain/
COPY src/TicketReservation.Application/TicketReservation.Application.csproj src/TicketReservation.Application/
COPY src/TicketReservation.Infrastructure/TicketReservation.Infrastructure.csproj src/TicketReservation.Infrastructure/
COPY src/TicketReservation.Api/TicketReservation.Api.csproj src/TicketReservation.Api/

RUN dotnet restore src/TicketReservation.Api/TicketReservation.Api.csproj

COPY src/ src/
RUN dotnet publish src/TicketReservation.Api/TicketReservation.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
EXPOSE 8080
ENTRYPOINT ["dotnet", "TicketReservation.Api.dll"]
