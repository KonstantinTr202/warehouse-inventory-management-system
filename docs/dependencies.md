# Зависимости проекта

## 1. Внутренние зависимости

```
Desktop ──► Data ──► Contracts
Api ──────► Data
Api ──────► Contracts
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
| Swashbuckle.AspNetCore 10.2.3 | Swagger для API |
| Microsoft.Extensions.Configuration.Json | Чтение `appsettings.json` в клиенте |
| xUnit 2.9.3 | Тестирование |
| Docker | Запуск API и базы в контейнерах |
| Git | Контроль версий |
