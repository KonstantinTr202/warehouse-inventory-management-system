# Прослеживаемость требований

Исходное проектирование (`stage_01.md`, `docs/project-scope.md`) сохранено без изменений. Статусы: ✅ реализовано, ⚠️ реализовано с отклонением, ❌ не реализовано. Отклонения требуют согласования с преподавателем. Стек WPF + PostgreSQL 17 + .NET 10 подтверждён как целевой (ADR-003…005 приняты).

| ID | Первоначальная формулировка | Фактическая реализация | Статус | Файлы и классы | Причина отклонения | Решение |
|----|----|----|:-:|----|----|----|
| REQ-ARCH-01 | Веб-приложение на ASP.NET Core | Клиент WPF + HTTP API для внешних систем | ✅ | `WarehouseInventory.Desktop` | ADR-003 | принято, стек подтверждён |
| REQ-ARCH-02 | SQLite | PostgreSQL 17 | ✅ | `DbFactory`, `AppDbContext` | ADR-004 | принято, стек подтверждён |
| REQ-ARCH-03 | .NET 9 | .NET 10 | ✅ | `*.csproj` | ADR-005 | принято, стек подтверждён |
| REQ-ARCH-04 | Отдельные модули Catalog/Inventory/Movement/Counterparty | Сервисы в проекте `Data` | ⚠️ | `Data/Services/*` | ADR-006 | согласовать |
| REQ-ARCH-05 | Клиент работает через HTTP API | Клиент подключается к БД напрямую, правила общие (`MovementService`) | ⚠️ | `AppServices`, `DbStockUpdateService` | ADR-007 | согласовать |
| REQ-CAT-01 | Просмотр номенклатуры | Экран «Товары», `GET /api/items` | ✅ | `CatalogService`, `ProductsViewModel`, `ReadController` | — | — |
| REQ-CAT-02 | Добавление и изменение товаров и категорий (админ) | Карточка товара, новая категория в той же транзакции | ✅ | `CatalogService.SaveProductAsync` | — | — |
| REQ-INV-01 | Просмотр остатков по складам и ячейкам | Карта склада, `GET /api/stock` | ✅ | `WarehouseService.GetMapAsync`, `MapViewModel` | — | — |
| REQ-INV-02 | Управление справочником складов и ячеек (админ) | Экран «Склады»: склады, ячейки, вместимость, удаление | ✅ | `WarehousesViewModel`, `WarehouseService` | — | — |
| REQ-INV-03 | Товары в ячейке (несколько товаров/ячеек) | Один товар — одна ячейка | ⚠️ | `Products.CellId` (unique) | ADR-008 | согласовать |
| REQ-INV-04 | Состояние остатка Reserved, резервирование | Нет | ❌ | — | не вошло в объём | реализовать или исключить по согласованию |
| REQ-MOV-01 | Документ прихода | ✅ клиент и `POST /api/Movement/receipt` | ✅ | `MovementService.RegisterAsync` | — | — |
| REQ-MOV-02 | Документ расхода, контроль достаточности | ✅, `INSUFFICIENT_STOCK`, CHECK в БД | ✅ | `MovementService`, ADR-002 | — | — |
| REQ-MOV-03 | Отмена проведения документа | Отмена с возвратом остатков, причиной и пользователем; отменённые не входят в отчёты; кнопка «Отменить документ» (админ), `POST /api/movements/{id}/cancel` | ✅ | `MovementService.CancelAsync`, миграция `InventoryReservationCancellation` | — | — |
| REQ-MOV-04 | Инвентаризация | Ввод фактического количества, разница проводится документом-корректировкой (`IsInventory`); кнопка «Инвентаризация», `POST /api/inventory` | ✅ | `MovementService.RegisterInventoryAsync` | — | — |
| REQ-MOV-05 | Просмотр истории движений | Журнал с фильтром, карточка документа, `GET /api/movements/history`, `/api/movements/{id}` | ✅ | `MovementsViewModel`, `DocumentDialog` | — | — |
| REQ-CP-01 | Справочник контрагентов | Экран «Контрагенты», `GET /api/counterparties` | ✅ | `CounterpartyService` | — | — |
| REQ-REP-01 | Оборотная ведомость, аналитические отчёты (админ) | Ведомость с начальным/конечным остатком, график по единице, CSV, `GET /api/reports/turnover` | ✅ | `ReportService`, `ReportsViewModel` | — | — |
| REQ-REP-02 | Контроль минимального остатка | Статусы ячеек/товаров по минимуму | ✅ | `StockRules` | — | — |
| REQ-API-01 | `GET /api/items`, `/api/stock`, `/api/movements/history`, `/api/counterparties` | Реализованы | ✅ | `ReadController` | — | — |
| REQ-API-02 | `POST /api/movements/receipt`, `/shipment` | Реализованы по адресу `/api/Movement/...` | ⚠️ | `MovementController` | адрес сохранён для совместимости | согласовать |
| REQ-API-03 | Аутентификация не требуется | JWT + роли | ⚠️ | `AuthController`, `TokenService` | требование безопасности (issue #12) | усиление, согласовать |
| REQ-API-04 | Таймаут 2 с | Рекомендация 5 с | ⚠️ | `docs/api.md` | ожидание блокировок под нагрузкой | согласовать |
