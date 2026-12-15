# Warehouse Inventory Management System

Система учёта товаров на складе: настольное приложение на WPF и сервис API на ASP.NET Core. Данные хранятся в PostgreSQL. Проект сделан в рамках курсовой работы, документы этапов: [1](stage_01.md), [2](stage_02.md), [3](stage_03.md), [4](stage_04.md), [5](stage_05.md).


<img width="1463" height="799" alt="Снимок экрана 2026-12-15 130747" src="https://github.com/user-attachments/assets/3048fbe9-41a9-4a73-ba7d-290cd43c00aa" />


## Что умеет система

- вход по логину и паролю, две роли: кладовщик и администратор;
- карта склада: ячейки A-01...E-10 с количеством и заливкой по уровню остатка;
- каталог товаров с категориями, артикулом и штрихкодом EAN-13, этикетка рисуется прямо в программе;
- приход и отгрузка документами; остаток не может уйти в минус, ячейка не принимает больше своей вместимости;
- история движений с фильтром;
- контрагенты (поставщики и получатели);
- отчёты за 7, 30 и 90 дней, график и экспорт оборотной ведомости в CSV;
- управление складами и ячейками (администратор);
- просмотр полного состава проведённого документа и отмена проведения (администратор);
- инвентаризация (корректировка до фактического остатка) и резервирование товара;
- HTTP API с JWT: приход, отгрузка, каталог, остатки, история, отчёты (docs/api.md).

Кладовщик видит карту, товары, движения и контрагентов, проводит приход и расход. Администратор дополнительно правит товары и контрагентов и открывает отчёты.

## Технологии

Стек проекта утверждён: **WPF + PostgreSQL 17 + .NET 10** (решения [ADR-003](docs/decisions/ADR-003-wpf-instead-of-web.md), [ADR-004](docs/decisions/ADR-004-postgresql-instead-of-sqlite.md), [ADR-005](docs/decisions/ADR-005-dotnet10.md), статус «Принято»). Они заменяют исходный план этапа 1 (веб-приложение, SQLite, .NET 9), который сохранён в `stage_01.md` для прослеживаемости.

| Часть | Что используется |
|-------|------------------|
| Платформа | .NET 10 (LTS), C#, решение `WarehouseInventory.slnx` |
| Клиент | WPF (`net10.0-windows`), MVVM без сторонних библиотек |
| Сервер | ASP.NET Core Web API, JWT Bearer, Swagger (только `Development`) |
| База данных | PostgreSQL 17, Entity Framework Core 10, Npgsql 10, миграции EF Core |
| Тесты | xUnit, интеграционные тесты на настоящей PostgreSQL (своя база на каждый запуск) |
| Контейнеры | Dockerfile и docker-compose для API и базы |

Почему так:

- **WPF** — рабочее место кладовщика это Windows-ПК на складе; карта склада, штрихкод EAN-13 и график сделаны собственными элементами управления.
- **PostgreSQL** — клиент и API работают с одной базой одновременно; нужны построчные блокировки, атомарные последовательности для номеров документов и CHECK-ограничения.
- **.NET 10** — LTS-выпуск, версии EF Core 10 и Npgsql 10 согласованы между собой.

## Запуск

Нужны **.NET SDK 10** и **PostgreSQL 17** (локально или в Docker). Клиент WPF собирается и запускается только в Windows.

1. Поднимите PostgreSQL и создайте пользователя `postgres` с паролем `warehouse` (или поменяйте строку подключения). Саму базу и таблицы создавать вручную не нужно, они создаются при первом запуске, туда же добавляются начальные данные.
2. Строка подключения лежит в `src/WarehouseInventory.Api/appsettings.json` и `src/WarehouseInventory.Desktop/appsettings.json`:

```
Host=127.0.0.1;Port=5432;Database=warehouse;Username=postgres;Password=warehouse
```

Её можно переопределить переменной окружения `ConnectionStrings__Default` для API и `WAREHOUSE_ConnectionStrings__Default` для клиента.

3. Сборка и проверка из корня репозитория:

```bash
dotnet restore WarehouseInventory.slnx
dotnet build WarehouseInventory.slnx
dotnet test WarehouseInventory.slnx
dotnet format WarehouseInventory.slnx
```

4.Переменные окружения для API

```bash
set "ConnectionStrings__Default=Host=127.0.0.1;Port=5432;Database=warehouse;Username=postgres;Password=warehouse"
set ASPNETCORE_ENVIRONMENT=Development
set "Jwt__Key=supersecretkey1234567890abcdef12345678"
```

5. Запуск API (Swagger на `/swagger` включается в окружении `Development`):

```bash
dotnet run --project src/WarehouseInventory.Api --no-launch-profile --urls http://127.0.0.1:5299
```
6. Переменные окружения для клиента

```bash
set "WAREHOUSE_ConnectionStrings__Default=Host=127.0.0.1;Port=5432;Database=warehouse;Username=postgres;Password=warehouse"
set WAREHOUSE_Seed__DemoData=true
```

7. Запуск клиента:

```bash
dotnet run --project src/WarehouseInventory.Desktop
```

API и базу можно поднять в Docker одной командой, подробности в [docs/docker.md](docs/docker.md):

```bash
docker compose up --build
```

## Демо-данные и первый администратор

По умолчанию демо-данные **не создаются**. Для учебной базы: API в `Development` или клиент с `WAREHOUSE_Seed__DemoData=true`. Для рабочей установки задайте первого администратора: `Seed__AdminLogin`/`Seed__AdminPassword` (API) или `WAREHOUSE_Seed__AdminLogin`/`WAREHOUSE_Seed__AdminPassword` (клиент). Подробнее: docs/security.md, docs/docker.md.

## Проверка

- CI: `.github/workflows/ci.yml` — сборка, тесты на PostgreSQL, форматирование, запуск в Docker и smoke-тест API при каждом push и PR.
- Локально: `scripts/verify.sh` (логи и `results.trx` в `docs/test-results/`).
- Доказательства по Git: `scripts/git-evidence.sh` → `docs/git-evidence.md`.
- Диаграммы: [docs/diagrams/diagrams.md](docs/diagrams/diagrams.md).

## Учётные записи для проверки (только демо-режим)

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
- API работает по HTTP без TLS: в сеть — только через обратный прокси с HTTPS (docs/security.md).
- Строка подключения и пароли в репозитории демонстрационные.
