# Warehouse Inventory Management System

Система учёта товаров на складе: настольное приложение на WPF и сервис API на ASP.NET Core. Данные хранятся в PostgreSQL. Проект сделан в рамках курсовой работы, документы этапов: [1](stage_01.md), [2](stage_02.md), [3](stage_03.md), [4](stage_04.md), [5](stage_05.md).

![Карта склада](docs/screenshots/map.png)

## Что умеет система

- вход по логину и паролю, две роли: кладовщик и администратор;
- карта склада: ячейки A-01...E-10 с количеством и заливкой по уровню остатка;
- каталог товаров с категориями, артикулом и штрихкодом EAN-13, этикетка рисуется прямо в программе;
- приход и отгрузка документами; остаток не может уйти в минус, ячейка не принимает больше своей вместимости;
- история движений с фильтром;
- контрагенты (поставщики и получатели);
- отчёты за 7, 30 и 90 дней, график и экспорт оборотной ведомости в CSV;
- HTTP API для прихода и отгрузки из других систем.

Кладовщик видит карту, товары, движения и контрагентов, проводит приход и расход. Администратор дополнительно правит товары и контрагентов и открывает отчёты.

## Технологии

| Часть | Что используется |
|-------|------------------|
| Платформа | .NET 10, C# |
| Клиент | WPF, MVVM без сторонних библиотек |
| Сервер | ASP.NET Core Web API, Swagger |
| База данных | PostgreSQL 17, Entity Framework Core, Npgsql |
| Тесты | xUnit, интеграционные тесты на настоящей PostgreSQL |
| Контейнеры | Dockerfile и docker-compose для API и базы |

## Запуск

Нужны .NET SDK 10 и PostgreSQL. Клиент WPF собирается и запускается только в Windows.

1. Поднимите PostgreSQL и создайте пользователя `postgres` с паролем `warehouse` (или поменяйте строку подключения). Саму базу и таблицы создавать вручную не нужно, они создаются при первом запуске, туда же добавляются начальные данные.
2. Строка подключения лежит в `src/WarehouseInventory.Api/appsettings.json` и `src/WarehouseInventory.Desktop/appsettings.json`:

```
Host=localhost;Port=5432;Database=warehouse;Username=postgres;Password=warehouse
```

Её можно переопределить переменной окружения `ConnectionStrings__Default` для API и `WAREHOUSE_ConnectionStrings__Default` для клиента.

3. Сборка и проверка из корня репозитория:

```bash
dotnet restore WarehouseInventory.slnx
dotnet build WarehouseInventory.slnx
dotnet test WarehouseInventory.slnx
dotnet format WarehouseInventory.slnx --verify-no-changes
```

4. Запуск клиента:

```bash
dotnet run --project src/WarehouseInventory.Desktop
```

5. Запуск API (Swagger на `/swagger` включается в окружении `Development`):

```bash
dotnet run --project src/WarehouseInventory.Api --no-launch-profile --urls http://127.0.0.1:5299
```

API и базу можно поднять в Docker одной командой, подробности в [docs/docker.md](docs/docker.md):

```bash
docker compose up --build
```

## Учётные записи для проверки

| Логин | Пароль | Роль |
|-------|--------|------|
| admin | Admin123 | администратор (Иванова Анна) |
| store | Store123 | кладовщик (Петров Сергей) |

Это демонстрационные данные для учебной базы. Пароли в базе хранятся только в виде хеша PBKDF2.

## Начальные данные

При первом запуске создаются 2 склада (основной на 50 ячеек и склад расходников на 30 ячеек), 30 товаров в нескольких категориях, 8 контрагентов и история движений примерно за два месяца, чтобы карта, журнал и отчёты сразу были наполнены.

## Состав репозитория

- `src/WarehouseInventory.Desktop` — клиент WPF (Views, ViewModels, тема, штрихкод и график).
- `src/WarehouseInventory.Api` — контроллер прихода и отгрузки.
- `src/WarehouseInventory.Contracts` — запросы, ответ и интерфейс `IStockUpdateService`.
- `src/WarehouseInventory.Data` — сущности, контекст EF Core, сервисы и начальные данные.
- `tests/WarehouseInventory.UnitTests` — модульные тесты.
- `tests/WarehouseInventory.IntegrationTests` — тесты сервисов на настоящей PostgreSQL.
- `docs/` — документация.

## Документация

- [Архитектура](docs/architecture.md) и [зависимости](docs/dependencies.md)
- [База данных](docs/database.md)
- [Интерфейс приложения](docs/desktop.md)
- [Спецификация API](docs/api.md) и [контракты модулей](docs/contracts.md)
- [Тестирование](docs/testing.md)
- [Docker](docs/docker.md)
- [Правила работы с Git](docs/version-control.md)
- [Область проекта](docs/project-scope.md) и [модули](docs/modules.md)

## Ограничения

- Клиент WPF работает только в Windows. Скриншоты в документации сняты при запуске приложения в Wine, поэтому вместо шрифта Segoe UI подставлен запасной, в Windows надписи выглядят чуть иначе.
- Клиент ходит в базу напрямую через слой `Data`, а не через HTTP API. API нужен для внешних систем.
- В API нет авторизации, не открывайте его в сеть.
- Строка подключения и пароли в репозитории демонстрационные.
