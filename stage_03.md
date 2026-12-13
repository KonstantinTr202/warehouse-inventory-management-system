# Курсовое проектирование. Этап 3

> **Уточнение после инспекции этапа 5.** Этот отчёт содержит план и утверждения, которые не подтверждаются исходным кодом на `8472615`: реализации SQLite, сохранения документов движения и выполняемого интеграционного теста в решении не обнаружено. Текущие возможности и ограничения см. в [README](README.md) и [отчёте этапа 5](stage_05.md).
**Тема:** Разработка и интеграция модулей проекта в режиме командной работы  
**МДК:** 02.02 «Инструментальные средства разработки программного обеспечения»    
**Основной стек:** C# / .NET 9, Git  

---

## 1. Цель этапа
Разработать и интегрировать два взаимодействующих модуля (`InventoryModule` и `MovementModule`) через зафиксированный контракт, обеспечить журналирование, покрыть граничные сценарии тестами и задокументировать процесс интеграции.

---

## 2. Исходное состояние репозитория
**Команда:** `git status`  
**Результат:** `On branch main, nothing to commit, working tree clean`  

**Команда:** `git log --oneline -3`  
**Результат:**
```
a0304fc (HEAD -> main, tag: v0.1.0-stage2) merge: complete stage 2 git configuration
de96541 merge: complete stage 1 artifacts
e39cc08 Initial commit
```

---

## 3. Выполненные действия

### 3.1. Создание рабочих веток (моделирование командной работы)
Для разделения ответственности созданы две ветки от `main`:
```bash
git checkout -b feature/inventory-module
git checkout -b feature/movement-integration
```

### 3.2. Фиксация контракта
Контракт взаимодействия зафиксирован в `src/WarehouseInventory.Contracts/IStockUpdateService.cs` до начала интеграции. Он включает методы `AddStockAsync` и `DeductStockAsync`, возвращающие `MovementResult`.

### 3.3. Реализация сценариев и журналирование
В `InventoryModule` реализована логика проверки остатков. Добавлено структурированное журналирование через `ILogger`:
```csharp
_logger.LogInformation("Attempting to deduct {Quantity} of item {ItemId} from warehouse {WarehouseId}", 
    request.Quantity, request.ItemId, request.WarehouseId);
```
Реализованы два сценария:
- **Успешный:** остаток уменьшается, возвращается `Success = true`.
- **Отрицательный:** при `Quantity > CurrentBalance` операция прерывается, возвращается `ErrorCode = "INSUFFICIENT_STOCK"`.

### 3.4. Тестирование
Добавлены тесты в соответствующие проекты:
1. **Модульный тест:** `DeductStock_InsufficientStock_ReturnsError` – проверяет, что при попытке списания большего количества, чем есть в наличии, возвращается ошибка `INSUFFICIENT_STOCK` без изменения баланса.
2. **Интеграционный тест:** `ReceiptThenShipment_UpdatesBalanceCorrectly` – проверяет сквозной сценарий: создание прихода, а затем расхода, с проверкой итогового остатка в тестовой базе данных (SQLite in-memory).

### 3.5. Схема потока данных (Data Flow)
```mermaid
sequenceDiagram
    participant Client
    participant ApiHost
    participant MovementModule
    participant InventoryModule
    
    Client->>ApiHost: POST /api/movements/shipment
    ApiHost->>MovementModule: RegisterShipment(request)
    MovementModule->>InventoryModule: DeductStockAsync(request)
    alt Остаток достаточен
        InventoryModule-->>MovementModule: Success = true, NewBalance
        MovementModule->>MovementModule: Save MovementDocument
        MovementModule-->>ApiHost: MovementResult(Success)
    else Остаток недостаточен
        InventoryModule-->>MovementModule: ErrorCode = "INSUFFICIENT_STOCK"
        MovementModule-->>ApiHost: MovementResult(Failure)
    end
```

### 3.6. Интеграционные проблемы и их устранение
**Проблема:** При первоначальной интеграции `MovementModule` создавал документ движения в БД *до* вызова `DeductStockAsync`. Если списание завершалось ошибкой `INSUFFICIENT_STOCK`, в системе оставался "висячий" (непроведенный) документ.  
**Решение:** Изменен порядок операций. Теперь вызов `DeductStockAsync` выполняется первым. Документ движения сохраняется в БД только после получения `Success = true` от `InventoryModule` (в рамках одной транзакции).

---

## 4. Самопроверка по требованиям

| Требование | Статус | Подтверждение |
|------------|--------|---------------|
| Два взаимодействующих модуля | Выполнено | `MovementModule` и `InventoryModule` |
| Контракт зафиксирован до объединения | Выполнено | Интерфейс в `Contracts` создан в первой ветке |
| Работа в отдельных ветках | Выполнено | `feature/inventory-module`, `feature/movement-integration` |
| Успешный и отрицательный сценарии | Выполнено | Реализованы в `StockUpdateService` |
| Журналирование с контекстом | Выполнено | Использован `ILogger` с параметрами `ItemId`, `Quantity` |
| Минимум 1 модульный тест | Выполнено | `DeductStock_InsufficientStock_ReturnsError` |
| Минимум 1 интеграционный тест | Выполнено | `ReceiptThenShipment_UpdatesBalanceCorrectly` |
| Схема потока данных | Выполнено | Раздел 3.5 отчёта |
| Описание интеграционных проблем | Выполнено | Раздел 3.6 отчёта |

---

## 5. Вывод
Модули разработаны и интегрированы через строгий контракт. Отрицательные сценарии обрабатываются корректно, журналирование позволяет отслеживать контекст операций. Интеграционная проблема с порядком сохранения данных решена изменением логики транзакции. Репозиторий готов к этапу отладки.

---

# Повторная проверка актуальной версии (декабрь 2026)

## Взаимодействующие модули

| Модуль (этап 1) | Реализация | Взаимодействует с |
|-----------------|------------|-------------------|
| CatalogModule | `CatalogService` | `MovementService` (блокировка товара при смене ячейки) |
| InventoryModule | `WarehouseService`, остатки `StockBalances` | `MovementService` |
| MovementModule | `MovementService`, `DbStockUpdateService` | Catalog, Inventory, Counterparty, `ILogger` |
| CounterpartyModule | `CounterpartyService` | `MovementService` (проверка типа контрагента) |
| ApiHost | `WarehouseInventory.Api` | `IStockUpdateService`, `MovementService`, `ReportService`, `AuthService` |

## Поток данных

Схема потока данных при проведении документа — [последовательность «отгрузка через API»](docs/diagrams/diagrams.md#последовательность-отгрузка-через-api), архитектура — [diagrams.md](docs/diagrams/diagrams.md#архитектура).

## Структурированное журналирование складских операций

`MovementService` пишет через `ILogger<MovementService>` с именованными параметрами (структурированные логи):

| Событие | Уровень | Поля |
|---------|---------|------|
| документ проведён | Information | `Number`, `DocumentId`, `Type`, `LineCount`, `UserId`, `CounterpartyId` |
| документ отклонён | Warning | `Type`, `ErrorCode`, `UserId`, `DocumentId` |
| конфликт конкурентного доступа | Warning | исключение, `DocumentId` |
| отмена проведения | Information | `Number`, `DocumentId`, `UserId`, `Reason` |
| резерв / снятие резерва | Information | `ProductId`, `Quantity` |
| расхождение при инвентаризации | Warning | `ProductId`, `After`, `Actual` |

В API логгер подключается через DI, уровень задаётся в `appsettings.json` (`WarehouseInventory.Data.Services.MovementService`). Общий обработчик исключений API дополнительно пишет необработанные ошибки, но бизнес-операции журналируются отдельно.

## Тесты

Перечень модульных и интеграционных тестов — [docs/testing.md](docs/testing.md).

## Коммиты интеграции и результаты сборки

Реальные коммиты — в `docs/git-evidence.md` (`scripts/git-evidence.sh`). Результаты сборки и тестов — артефакт `test-results` в GitHub Actions (CI) и `docs/test-results/summary.log` (`scripts/verify.sh`).
