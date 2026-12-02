# Архитектурная схема

Решение состоит из нескольких проектов. Бизнес-логика и работа с базой собраны в одном слое `Data`, поверх него работают клиент WPF и HTTP API.

![Архитектура решения](diagrams/architecture.png)

## Проекты

| Проект | Роль |
|--------|------|
| `WarehouseInventory.Desktop` | Клиент WPF. Экраны (`Views`), логика экранов (`ViewModels`), тёмная тема, штрихкод EAN-13 и график как собственные элементы управления |
| `WarehouseInventory.Api` | Web API для внешних систем: `POST /api/Movement/receipt` и `POST /api/Movement/shipment` |
| `WarehouseInventory.Contracts` | Запросы, результат и интерфейс `IStockUpdateService`, общий для API и слоя данных |
| `WarehouseInventory.Data` | Сущности, `AppDbContext`, сервисы, создание базы и начальные данные |
| `tests/*` | Модульные и интеграционные тесты |

## Модули предметной области

Исходное проектирование выделяло модули Catalog, Inventory, Movement и Counterparty. В коде они стали сервисами слоя `Data`:

| Модуль | Сервис |
|--------|--------|
| Catalog | `CatalogService` |
| Inventory | `WarehouseService` (склады, ячейки, карта) |
| Movement | `MovementService`, `DbStockUpdateService` |
| Counterparty | `CounterpartyService` |

Дополнительно есть `AuthService` (вход, хеш пароля `PasswordHasher`) и `ReportService` (оборотная ведомость и график).

## Как проводится движение

Центральный сервис — `MovementService`. Приход и отгрузка идут одним методом `RegisterAsync` внутри транзакции:

1. проверяется, что товар существует и количество больше нуля;
2. для прихода проверяется, что товар поместится в свою ячейку (`CELL_OVERFLOW`);
3. остаток меняется одним запросом `UPDATE ... WHERE Quantity >= n`, поэтому два одновременных списания не уведут остаток в минус (`INSUFFICIENT_STOCK`);
4. создаётся документ с номером `ПР-000001` или `РС-000001` и строки документа;
5. повторный документ с тем же идентификатором отклоняется (`DUPLICATE_DOCUMENT`).

От отрицательных остатков защищает и сама база: у таблицы `StockBalances` есть ограничение `CHECK (Quantity >= 0)`.

![Последовательность: отгрузка](diagrams/sequence-shipment.png)

## Классы

![Диаграмма классов](diagrams/class-diagram.png)

## Варианты использования

![Варианты использования](diagrams/use-case.png)

Решения по архитектуре: [ADR-001](decisions/ADR-001-modular-architecture.md), [ADR-002](decisions/ADR-002-negative-stock-prevention.md).
