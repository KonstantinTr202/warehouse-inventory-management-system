# Зависимости проекта

## 1. Внутренние зависимости

```
Desktop ──► Data ──► Contracts
Api ──────► Data
Api ──────► Contracts
Tests ────► Data, Contracts, Api
```

- `Desktop` и `Api` обращаются к бизнес-логике только через слой `Data`.
- `Data` реализует интерфейс `IStockUpdateService` из `Contracts` (класс `DbStockUpdateService`), `Api` вызывает его через интерфейс.
- Тестовые проекты ссылаются на `Data` и `Contracts`.

## 2. Внешние зависимости

| Зависимость | Назначение |
|-------------|-----------|
| .NET 10 | Платформа выполнения |
| WPF | Клиентское приложение (только Windows) |
| ASP.NET Core | Серверный API |
| Entity Framework Core | Доступ к данным |
| Npgsql.EntityFrameworkCore.PostgreSQL 10.0.0 | Драйвер PostgreSQL для EF Core |
| PostgreSQL 17 | Хранение данных |
| Swashbuckle.AspNetCore 10.2.3 | Swagger для API (только `Development`) |
| Microsoft.AspNetCore.Authentication.JwtBearer 10.0.12 | JWT-аутентификация API |
| Microsoft.Extensions.Logging.Abstractions 10.0.0 | структурированное журналирование складских операций в `Data` |
| Microsoft.AspNetCore.Mvc.Testing 10.0.12 | HTTP-тесты API в памяти |
| Microsoft.Extensions.Configuration.Json, .EnvironmentVariables | `appsettings.json` и переменные `WAREHOUSE_*` в клиенте |
| xUnit 2.9.3 | Тестирование |
| Docker | Запуск API и базы в контейнерах |
| Git | Контроль версий |
