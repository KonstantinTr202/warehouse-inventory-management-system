# База данных

PostgreSQL 17, доступ через EF Core 10 + Npgsql. Схема описана сущностями в `src/WarehouseInventory.Data/Entities` и `AppDbContext`, изменения схемы — миграциями EF Core в `src/WarehouseInventory.Data/Migrations`.

Строка подключения по умолчанию: `Host=localhost;Port=5432;Database=warehouse;Username=postgres;Password=warehouse` (переопределяется переменными окружения, см. [security.md](security.md)).

## Миграции

| Миграция | Что делает |
|----------|------------|
| `20261204073958_InitialCreate` | все таблицы, ключи, индексы |
| `20261204074252_DocumentNumberSequences` | последовательности `seq_receipt_number`, `seq_shipment_number` |
| `20261204074946_StorageConstraints` | уникальность ячейки товара, CHECK-ограничения |
| `20261213100000_InventoryReservationCancellation` | `StockBalances.Reserved` (+ `CHECK 0 <= Reserved <= Quantity`), у документов `IsInventory`, `CancelledAt`, `CancelledByUserId`, `CancelReason` |

Новая миграция после изменения сущностей:

```bash
dotnet tool install --global dotnet-ef
dotnet ef migrations add <Имя> --project src/WarehouseInventory.Data
```

Применять вручную не нужно: `DatabaseInitializer.InitializeAsync` вызывает `MigrateAsync` при каждом старте клиента и API.

### Обновление базы предыдущей версии

Базы, созданные ранней версией через `EnsureCreated` (без таблицы `__EFMigrationsHistory`), распознаются: если таблица `Users` уже есть, а истории миграций нет, `InitialCreate` помечается применённой, затем накатываются остальные миграции. Данные (товары, пользователи, остатки, документы) не пересоздаются.

Порядок проверки обновления (выполнить и зафиксировать в [протоколе приёмки](acceptance-testing.md)):

1. `pg_dump -Fc warehouse > before.dump` — резервная копия.
2. Запустить новую версию API или клиента на этой базе.
3. Сравнить `SELECT count(*)` по `Users`, `Products`, `StockBalances`, `MovementDocuments`, `MovementLines` до и после.
4. Убедиться, что `__EFMigrationsHistory` содержит все четыре миграции.

При ошибке миграции транзакция миграции откатывается, приложение не стартует и показывает сообщение (WPF) / пишет ошибку в журнал (API); восстановление — `pg_restore -d warehouse before.dump`.

## Инициализация

`DatabaseInitializer.InitializeAsync(today, seedDemoData = false)`:

1. Создаёт базу, если её нет. Если два процесса одновременно создают базу, ошибка `duplicate_database` у второго перехватывается — база уже создана соседом.
2. Берёт advisory lock `pg_advisory_lock(7302001)`: миграции и наполнение не выполняются двумя процессами одновременно.
3. Применяет миграции.
4. **Обязательные справочные данные**: категории и два склада с ячейками A-01…E-10 и A-01…C-10 — только если их ещё нет.
5. **Демо-данные** (только при `seedDemoData = true` и пустой базе без пользователей и товаров): пользователи `admin`/`store`, 8 контрагентов, 30 товаров, история движений за ~2 месяца. Одной транзакцией.

Повторная инициализация ничего не дублирует. Первый администратор — `EnsureFirstAdministratorAsync` под отдельным advisory lock (`7302002`).

## Таблицы и ограничения

| Таблица | Назначение | Ограничения целостности |
|---------|-----------|-------------------------|
| `Users` | пользователи и роли | уникальный `Login`; пароль — хеш PBKDF2; `IsActive` |
| `Categories` | категории | уникальное `Name` |
| `Products` | номенклатура | уникальный `Sku`; уникальный `CellId` (одна ячейка — один товар); `CHECK (MinQuantity >= 0)`; FK на ячейку `ON DELETE SET NULL` |
| `StockBalances` | остаток и резерв, одна строка на товар | `CHECK (Quantity >= 0)`, `CHECK (Reserved >= 0 AND Reserved <= Quantity)` |
| `Warehouses` | склады | |
| `Cells` | ячейки | уникальная пара (`WarehouseId`, `Code`); `CHECK (Capacity > 0)` |
| `Counterparties` | поставщики и получатели | |
| `MovementDocuments` | документы прихода/расхода и корректировки инвентаризации | уникальный `Number`; FK на пользователя и контрагента `SET NULL`; отмена — `CancelledAt`, `CancelledByUserId`, `CancelReason` |
| `MovementLines` | строки документов | `CHECK (Quantity > 0)`; FK на товар `RESTRICT` |

## Номера документов

`ПР-000001` / `РС-000001` формируются из PostgreSQL Sequence (`nextval` атомарен), поэтому одновременные документы не получают одинаковых номеров. После загрузки демо-истории последовательности сдвигаются `setval` за максимальный номер.

## Правила хранения

Один товар хранится в одной ячейке ([ADR-008](decisions/ADR-008-one-product-one-cell.md)). Приход без ячейки запрещён (`CELL_NOT_ASSIGNED`), сменить или снять ячейку можно только при нулевом остатке, поэтому товар с остатком всегда виден на карте склада. Проведение документа и смена ячейки блокируют строку товара (`SELECT … FOR UPDATE`, по возрастанию `Id`), что исключает гонки и взаимные блокировки.

## Диаграммы

![ER-диаграмма](diagrams/er-diagram.png)

> Актуальная ER-диаграмма со всеми столбцами — в [diagrams/diagrams.md](diagrams/diagrams.md#er-диаграмма). Изображение выше — историческое. Снимки таблиц и данных в `database/*.png` сделаны на демо-базе предыдущей версии.
