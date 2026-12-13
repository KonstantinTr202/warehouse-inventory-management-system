# Спецификация HTTP API

Базовый адрес при локальном запуске: `http://127.0.0.1:5299`, в Docker: `http://127.0.0.1:8080` (порт опубликован только на локальном интерфейсе). Формат обмена — JSON, перечисления передаются строками (`"Receipt"`, `"Shipment"`).

Swagger (`/swagger`) включается **только** в окружении `Development`. В `Production` его нет.

> API предназначен для внешних систем. WPF-клиент работает с базой напрямую через слой `Data`, но проводит документы тем же `MovementService`, поэтому правила для клиента и API одинаковые (см. [ADR-007](decisions/ADR-007-direct-db-client.md)).

## Аутентификация

Все методы, кроме входа, требуют заголовок `Authorization: Bearer <JWT>`.

### POST /api/auth/login

```json
{ "login": "store", "password": "Store123" }
```

Успех, HTTP 200:

```json
{ "token": "eyJhbGciOi...", "expiresAt": "2026-12-13T12:00:00Z", "role": "Storekeeper" }
```

Неверный логин/пароль или отключённая учётная запись — HTTP 401 `{ "message": "Неверный логин или пароль" }`.

Токен подписан HMAC-SHA256 ключом `Jwt__Key` (не короче 32 символов), живёт `Jwt__LifetimeMinutes` минут (по умолчанию 60). В токене: `nameidentifier` (Id пользователя), `name` (логин), `role`.

### Права

| Маршрут | Administrator | Storekeeper | Без токена |
|---------|:-:|:-:|:-:|
| `POST /api/Movement/receipt`, `POST /api/Movement/shipment` | да | да | 401 |
| `GET /api/items`, `/api/stock`, `/api/movements/history`, `/api/movements/{id}`, `/api/counterparties` | да | да | 401 |
| `GET /api/reports/turnover` | да | **403** | 401 |
| `POST /api/movements/{id}/cancel` | да | **403** | 401 |
| `POST /api/inventory`, `POST /api/reservations`, `POST /api/reservations/release` | да | да | 401 |

Пользователь, отключённый после выдачи токена, получает 403 `USER_INACTIVE` при попытке провести документ.

## POST /api/Movement/receipt

Приход товара. Пользователь документа берётся из токена и сохраняется в `MovementDocuments.UserId`.

| Поле | Тип | Обязательно | Описание |
|------|-----|:-:|----------|
| `itemId` | guid | да | товар |
| `warehouseId` | guid | да | склад, к которому относится ячейка товара |
| `quantity` | number | да | > 0, ≤ 999 999 999,999, не более 3 знаков после запятой |
| `movementDocumentId` | guid | да | идентификатор документа, задаёт клиент (идемпотентность) |
| `counterpartyId` | guid | нет | поставщик; если указан — должен существовать и быть поставщиком |
| `comment` | string | нет | до 300 символов |

Успех, HTTP 200:

```json
{ "message": "Оприходование успешно проведено", "newBalance": 47.000, "documentNumber": "ПР-000123" }
```

Ошибка (пример), HTTP 400:

```json
{ "message": "Оприходование невозможно", "error": "CELL_OVERFLOW", "currentBalance": 100.000 }
```

## POST /api/Movement/shipment

Отгрузка. Поля те же, что у прихода; `counterpartyId` — получатель (тип «получатель»).

```json
{ "message": "Отгрузка успешно проведена", "newBalance": 37.000, "documentNumber": "РС-000045" }
```

## Методы чтения

| Метод | Ответ |
|-------|-------|
| `GET /api/items?search=` | `[{ id, sku, name, category, unit, barcode, minQuantity }]` |
| `GET /api/stock` | `[{ itemId, sku, unit, cell, quantity, capacity, status }]` |
| `GET /api/movements/history?type=Receipt&take=100` | `[{ id, number, type, createdAt, counterparty, user, lineCount, totals: [{ unit, quantity }] }]`, `take` 1…500 |
| `GET /api/movements/{id}` | `{ id, number, type, createdAt, userName, counterpartyName, comment, lines: [{ sku, name, unit, quantity }] }`, 404 `DOCUMENT_NOT_FOUND` |
| `GET /api/counterparties` | `[{ id, name, kind, phone }]` |
| `GET /api/reports/turnover?from=2026-12-01&to=2026-12-13` | `[{ sku, name, unit, opening, receipts, shipments, closing }]`, период ≤ 366 дней, иначе 400 `INVALID_PERIOD` |

Итоги в истории даются **по единицам измерения**: штуки, килограммы и литры не складываются.

## Отмена, инвентаризация, резерв

| Метод | Тело | Успех |
|-------|------|-------|
| `POST /api/movements/{id}/cancel` | `{ "reason": "ошибка ввода" }` | 200 `{ message, documentId, documentNumber }`; 404 `DOCUMENT_NOT_FOUND`, 409 `ALREADY_CANCELLED`, 400 `INSUFFICIENT_STOCK` (приход уже отгружен) / `CELL_OVERFLOW` |
| `POST /api/inventory` | `{ "itemId": "…", "actualQuantity": 13, "comment": "…" }` | 200; при расхождении создаётся документ-корректировка, без расхождения `documentId = null`; 400 `RESERVED_EXCEEDS_ACTUAL` |
| `POST /api/reservations` | `{ "itemId": "…", "quantity": 5 }` | 200; 400 `RESERVATION_FAILED` (не хватает свободного остатка) |
| `POST /api/reservations/release` | `{ "itemId": "…", "quantity": 5 }` | 200; 400 `RELEASE_FAILED` |

Отгрузка берёт только свободный остаток (`quantity − reserved`). В `GET /api/stock` есть поля `reserved` и `available`, в истории — `isCancelled`, `isInventory`. Отменённые документы не входят в отчёты.

## Коды ошибок и HTTP-статусы

| Код | HTTP | Когда возникает |
|-----|:-:|-----------------|
| `INVALID_QUANTITY` | 400 | количество ≤ 0, больше лимита, больше 3 знаков, или сумма строк по товару больше лимита |
| `INVALID_DOCUMENT_ID` | 400 | `movementDocumentId` пустой (`00000000-…`) |
| `INSUFFICIENT_STOCK` | 400 | на складе меньше, чем нужно отгрузить |
| `CELL_OVERFLOW` | 400 | товар не помещается в ячейку |
| `CELL_NOT_ASSIGNED` | 400 | товару не назначена ячейка — приход запрещён |
| `WAREHOUSE_MISMATCH` | 400 | ячейка товара на другом складе |
| `COUNTERPARTY_KIND_MISMATCH` | 400 | для прихода указан получатель или наоборот |
| `COMMENT_TOO_LONG` | 400 | комментарий длиннее 300 символов |
| `PRODUCT_NOT_FOUND` | 404 | товар не найден |
| `COUNTERPARTY_NOT_FOUND` | 404 | контрагент не найден |
| `DUPLICATE_DOCUMENT` | 409 | документ с таким `movementDocumentId` уже проведён |
| `CONCURRENCY_CONFLICT` | 409 | конфликт одновременного доступа, документ не проведён, можно повторить |
| `USER_INACTIVE`, `USER_NOT_FOUND` | 403 | учётная запись из токена отключена или удалена |
| — | 401 | нет токена, токен просрочен или подпись неверна |
| — | 500 | `{ "message": "Внутренняя ошибка сервера" }`, подробности только в журнале сервера |

## Повторные запросы и таймауты

- Клиент сам генерирует `movementDocumentId`. Повтор запроса с тем же Id не проводит документ второй раз и возвращает 409 `DUPLICATE_DOCUMENT` — так безопасно повторять запрос после обрыва связи или таймаута.
- При 409 `CONCURRENCY_CONFLICT` документ не проведён, запрос можно повторить с тем же Id.
- Рекомендуемый таймаут клиента — 5 секунд (в исходном проектировании — 2 секунды; на локальной PostgreSQL операция укладывается в него, но под нагрузкой ожидание блокировки строки товара может быть дольше). Отмена запроса клиентом прерывает операцию через `CancellationToken`, транзакция откатывается.

## Безопасность транспорта

API слушает HTTP без TLS. Его нельзя открывать в сеть напрямую: в `docker-compose.yml` порт опубликован только на `127.0.0.1`. Для доступа с других машин нужен обратный прокси с HTTPS (подробнее в [security.md](security.md)).
