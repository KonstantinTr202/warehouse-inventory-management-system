# Docker

В контейнерах запускаются API и база PostgreSQL. Клиент WPF в Docker не запускается, это приложение для Windows, его нужно собирать и запускать на компьютере с .NET 10.

## Файлы

- `Dockerfile` — двухэтапная сборка API: образ SDK собирает проект, образ ASP.NET запускает его на порту 8080.
- `docker-compose.yml` — сервисы `db` (PostgreSQL 17 с проверкой готовности) и `api`.
- `.dockerignore` — исключает `bin`, `obj`, `tests` и `docs` из контекста сборки.

## Запуск

```bash
docker compose up --build
```

После запуска Swagger доступен на `http://localhost:8080/swagger`. База доступна снаружи на порту 5432, данные лежат в томе `pgdata` и сохраняются между запусками. Чтобы удалить и данные, выполните `docker compose down -v`.

API получает строку подключения из переменной `ConnectionStrings__Default`, в compose она указывает на сервис `db`. При первом старте API создаёт таблицы и начальные данные.

## Dockerfile

```dockerfile
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/WarehouseInventory.Contracts/WarehouseInventory.Contracts.csproj src/WarehouseInventory.Contracts/
COPY src/WarehouseInventory.Data/WarehouseInventory.Data.csproj src/WarehouseInventory.Data/
COPY src/WarehouseInventory.Api/WarehouseInventory.Api.csproj src/WarehouseInventory.Api/
RUN dotnet restore src/WarehouseInventory.Api/WarehouseInventory.Api.csproj
COPY src/ src/
RUN dotnet publish src/WarehouseInventory.Api/WarehouseInventory.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "WarehouseInventory.Api.dll"]
```

## Замечание

Файлы Docker не запускались на машине, где велась разработка (там нет Docker), поэтому перед сдачей их стоит прогнать на своём компьютере. Приложение с той же строкой подключения проверено на локальной PostgreSQL.
