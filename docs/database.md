# База данных

Используется PostgreSQL 17. Таблицы создаются приложением при первом запуске (`EnsureCreated` в `DatabaseInitializer`), после этого туда добавляются начальные данные. Своих SQL-скриптов в проекте нет, схема описана сущностями EF Core в `src/WarehouseInventory.Data/Entities`.

База называется `warehouse`, строка подключения: `Host=localhost;Port=5432;Database=warehouse;Username=postgres;Password=warehouse`.

## Схема

![ER-диаграмма](diagrams/er-diagram.png)

## Таблицы

| Таблица | Назначение | Важные ограничения |
|---------|-----------|--------------------|
| `Users` | пользователи и роли | уникальный `Login`, пароль хранится хешем PBKDF2 |
| `Categories` | категории товаров | уникальное `Name` |
| `Products` | номенклатура | уникальный `Sku`, ссылка на категорию и на ячейку (может быть пустой) |
| `StockBalances` | текущий остаток, одна строка на товар | `CHECK (Quantity >= 0)` |
| `Warehouses` | склады | |
| `Cells` | ячейки склада с вместимостью | ссылка на склад |
| `Counterparties` | поставщики и получатели | |
| `MovementDocuments` | документы прихода и расхода | уникальный `Number`, ссылки на контрагента и пользователя |
| `MovementLines` | строки документов | ссылка на документ (каскадное удаление) и на товар (удалить товар с движениями нельзя) |

Список таблиц в базе:

![Таблицы базы](database/tables.png)

### Products и StockBalances

![Таблица Products](database/table-products.png)

![Таблица StockBalances](database/table-stock-balances.png)

Ограничение `CK_StockBalances_Quantity` не даёт записать отрицательный остаток, даже если ошибиться в коде.

### MovementDocuments и MovementLines

![Таблица MovementDocuments](database/table-movement-documents.png)

![Таблица MovementLines](database/table-movement-lines.png)

## Данные

Пользователи (в базе только хеши паролей):

![Users](database/data-users.png)

Остатки по ячейкам:

![Остатки](database/data-stock.png)

Последние документы движения:

![Документы](database/data-documents.png)
