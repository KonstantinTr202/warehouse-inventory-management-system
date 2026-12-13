# Контракты взаимодействия модулей

## Актуальный контракт (текущая версия)

> Протоколы № 1 и № 2 ниже — **исходное проектирование этапа 1**, сохранённое для прослеживаемости. Маршруты `/internal/stock/...` в них — схемы, а не реальные адреса. Фактическая реализация описана в этом разделе и в [api.md](api.md).

### Внутренний контракт и внешнее API

| Уровень | Где | Кто вызывает | Назначение |
|---------|-----|--------------|------------|
| Внешнее HTTP API | `WarehouseInventory.Api` (`MovementController`, `ReadController`, `ReportsController`, `AuthController`) | внешние системы по HTTP + JWT | см. [api.md](api.md) |
| Внутренний контракт | `WarehouseInventory.Contracts.IStockUpdateService` | `MovementController` → реализация `DbStockUpdateService` (слой `Data`) | проведение прихода/отгрузки одной позиции |
| Бизнес-логика | `MovementService.RegisterAsync` | `DbStockUpdateService` **и** WPF-клиент | единые правила проведения документов |

Направление вызовов: `Api → Contracts (интерфейс) → Data (DbStockUpdateService) → MovementService → PostgreSQL`. WPF-клиент вызывает `MovementService` напрямую ([ADR-007](decisions/ADR-007-direct-db-client.md)). В исходной схеме инициатором был `MovementModule`, получателем — `InventoryModule`; в реализации учёт остатков и документы объединены в `MovementService`, чтобы менять их в одной транзакции ([ADR-006](decisions/ADR-006-modules-in-data-project.md)).

### Сигнатура

```csharp
public interface IStockUpdateService
{
    Task<StockUpdateResult> AddStockAsync(AddStockRequest request, Guid? userId, CancellationToken cancellationToken);
    Task<StockUpdateResult> DeductStockAsync(DeductStockRequest request, Guid? userId, CancellationToken cancellationToken);
}

public record AddStockRequest(Guid ItemId, Guid WarehouseId, decimal Quantity, Guid MovementDocumentId,
    Guid? CounterpartyId = null, string? Comment = null);
public record DeductStockRequest(Guid ItemId, Guid WarehouseId, decimal Quantity, Guid MovementDocumentId,
    string? Comment, Guid? CounterpartyId = null);
public record StockUpdateResult(bool Success, decimal NewBalance, string? ErrorCode, string? DocumentNumber = null);
```

- `userId` — Id пользователя из JWT (claim `NameIdentifier`), сохраняется в `MovementDocuments.UserId`. Пользователь должен существовать и быть активным (`USER_NOT_FOUND`, `USER_INACTIVE`).
- `CounterpartyId` необязателен; если указан, тип должен соответствовать операции (`COUNTERPARTY_KIND_MISMATCH`).
- Ошибки возвращаются кодом в `ErrorCode`, исключения — только для `null`-запроса (`ArgumentNullException`) и отмены (`OperationCanceledException`). Коды и HTTP-статусы — в [api.md](api.md#коды-ошибок-и-http-статусы).
- Повтор с тем же `MovementDocumentId` не проводит документ второй раз (`DUPLICATE_DOCUMENT`).
- Версия контракта: **2** (добавлены `userId`, `CounterpartyId`, `Comment` у прихода, `DocumentNumber`). Версия 1 — протоколы ниже.

---

## Исходное проектирование (этап 1)

В этом документе описаны протоколы взаимодействия между модулями системы учёта товаров на складе.

Каждый протокол содержит:

1. инициатора и получателя;
2. назначение;
3. транспорт или механизм вызова;
4. точку входа;
5. формат запроса;
6. формат успешного ответа;
7. ошибки и их представление;
8. таймаут;
9. правила повторной отправки;
10. требования к аутентификации;
11. версию контракта;
12. пример обмена.

---

## Протокол № 1. Регистрация прихода товара (Оприходование)

### 1. Инициатор и получатель

- **Инициатор:** `MovementModule`
- **Получатель:** `InventoryModule`

### 2. Назначение

Протокол используется при проведении документа поступления. Необходимо увеличить остаток товара на указанном складе.

### 3. Механизм вызова

Асинхронный вызов через интерфейс C#: `IStockUpdateService`.
Зависимость передаётся через механизм Dependency Injection.

### 4. Точка входа

```csharp
Task<StockUpdateResult> AddStockAsync(
    AddStockRequest request,
    CancellationToken cancellationToken);
```

### 5. Формат запроса

```json
{
  "itemId": "8939af05-2a59-4758-a263-75df01c6d3f0",
  "warehouseId": "4f7fb20d-b92c-4082-a031-7eb643216a18",
  "quantity": 50.00,
  "movementDocumentId": "11223344-5566-7788-99aa-bbccddeeff00"
}
```

### 6. Формат успешного ответа

```json
{
  "success": true,
  "newBalance": 150.00,
  "errorCode": null
}
```

### 7. Ошибки

| Код | Описание |
|-----|----------|
| `ITEM_NOT_FOUND` | Товар не существует |
| `WAREHOUSE_NOT_FOUND` | Склад не существует |
| `INVALID_QUANTITY` | Количество меньше или равно нулю |

Пример ответа с ошибкой:

```json
{
  "success": false,
  "newBalance": 0,
  "errorCode": "ITEM_NOT_FOUND"
}
```

### 8. Таймаут

Операция должна завершиться не более чем за **2 секунды**.

### 9. Повторная отправка

Автоматический повтор не выполняется.
Повтор возможен только при ошибке таймаута, с предварительной проверкой статуса документа.

### 10. Аутентификация

Внутренняя аутентификация не требуется (вызов между модулями одного процесса).

### 11. Версия контракта

`StockUpdateContract v1`

### 12. Пример обмена

**Запрос:**

```json
POST /internal/stock/add
{
  "itemId": "8939af05-2a59-4758-a263-75df01c6d3f0",
  "warehouseId": "4f7fb20d-b92c-4082-a031-7eb643216a18",
  "quantity": 50.00,
  "movementDocumentId": "11223344-5566-7788-99aa-bbccddeeff00"
}
```

**Ответ (успех):**

```json
{
  "success": true,
  "newBalance": 150.00,
  "errorCode": null
}
```

---

## Протокол № 2. Регистрация расхода товара (Отгрузка)

### 1. Инициатор и получатель

- **Инициатор:** `MovementModule`
- **Получатель:** `InventoryModule`

### 2. Назначение

При проведении документа отгрузки необходимо проверить достаточность остатка и уменьшить его.

### 3. Механизм вызова

Асинхронный вызов через интерфейс: `IStockUpdateService`.

### 4. Точка входа

```csharp
Task<StockUpdateResult> DeductStockAsync(
    DeductStockRequest request,
    CancellationToken cancellationToken);
```

### 5. Формат запроса

```json
{
  "itemId": "8939af05-2a59-4758-a263-75df01c6d3f0",
  "warehouseId": "4f7fb20d-b92c-4082-a031-7eb643216a18",
  "quantity": 10.00,
  "movementDocumentId": "aabbccdd-1122-3344-5566-778899001122"
}
```

### 6. Формат успешного ответа

```json
{
  "success": true,
  "newBalance": 140.00,
  "errorCode": null
}
```

### 7. Ошибки

| Код | Описание |
|-----|----------|
| `ITEM_NOT_FOUND` | Товар не существует |
| `INSUFFICIENT_STOCK` | Недостаточно товара на складе |
| `INVALID_QUANTITY` | Некорректное количество |

Пример ответа с ошибкой:

```json
{
  "success": false,
  "newBalance": 0,
  "errorCode": "INSUFFICIENT_STOCK"
}
```

### 8. Таймаут

Максимальное ожидаемое время выполнения: **2 секунды**.

### 9. Повторная отправка

Не допускается. При ошибке `INSUFFICIENT_STOCK` документ расхода не проводится.

### 10. Аутентификация

Внутренняя аутентификация не требуется.

### 11. Версия контракта

`StockUpdateContract v1`

### 12. Пример обмена

**Запрос:**

```json
POST /internal/stock/deduct
{
  "itemId": "8939af05-2a59-4758-a263-75df01c6d3f0",
  "warehouseId": "4f7fb20d-b92c-4082-a031-7eb643216a18",
  "quantity": 10.00,
  "movementDocumentId": "aabbccdd-1122-3344-5566-778899001122"
}
```

**Ответ (успех):**

```json
{
  "success": true,
  "newBalance": 140.00,
  "errorCode": null
}
```

**Ответ (ошибка — недостаточно товара):**

```json
{
  "success": false,
  "newBalance": 0,
  "errorCode": "INSUFFICIENT_STOCK"
}
```

---

## Общий сценарий создания документа расхода

После определения протоколов процесс отгрузки выглядит следующим образом:

```
Клиент
    │
    │ Запрашивает отгрузку
    ▼
  ApiHost
    │
    ▼
  MovementModule
    │
    ├──────────────► CounterpartyModule
    │                 Проверка контрагента
    │
    ├──────────────► CatalogModule
    │                 Проверка существования товара
    │
    ├──────────────► InventoryModule
    │                 Проверка остатка и списание
    │
    │ Создание MovementDocument
    │
    └──────────────► (Сохранение в БД)
```

Результатом операции является проведённый документ расхода и уменьшенный остаток товара.

---

## Связь с моделями DTO

Описанные протоколы используют следующие DTO, определённые в проекте `WarehouseInventory.Contracts`:

- `RegisterReceiptRequest` — запрос на оприходование;
- `RegisterShipmentRequest` — запрос на отгрузку;
- `MovementResult` — результат проведения документа;
- `MovementDocumentDto` — представление проведённого документа.

Полное описание DTO приведено в разделе 9 основной документации проекта.