# Спецификация API

Базовый адрес при локальном запуске: `http://127.0.0.1:5299` (в Docker `http://localhost:8080`). Формат обмена — JSON. Авторизации нет, API предназначен для доверенной сети.

Swagger доступен по адресу `/swagger` в окружении `Development`.

![Swagger](api/swagger.png)

## POST /api/Movement/receipt

Приход товара на склад.

Запрос:

| Поле | Тип | Описание |
|------|-----|----------|
| `itemId` | guid | идентификатор товара |
| `warehouseId` | guid | склад, в котором лежит товар |
| `quantity` | number | количество, больше нуля |
| `movementDocumentId` | guid | идентификатор документа, повтор отклоняется |

Успех, HTTP 200 (пример ответа):

```json
{ "message": "Оприходование успешно проведено", "newBalance": 47.000 }
```

Ошибка, HTTP 400:

```json
{ "message": "Оприходование невозможно", "error": "CELL_OVERFLOW", "currentBalance": 100.000 }
```

## POST /api/Movement/shipment

Отгрузка товара. Запрос такой же, плюс необязательное поле `comment`.

Успех, HTTP 200:

```json
{ "message": "Отгрузка успешно проведена", "newBalance": 37.000 }
```

Ошибка, HTTP 400:

```json
{ "message": "Отгрузка невозможна", "error": "INSUFFICIENT_STOCK", "currentBalance": 47.000 }
```

## Коды ошибок

| Код | Когда возникает |
|-----|-----------------|
| `INVALID_QUANTITY` | количество равно нулю или меньше |
| `INSUFFICIENT_STOCK` | на складе меньше, чем нужно отгрузить |
| `CELL_OVERFLOW` | товар не помещается в ячейку |
| `WAREHOUSE_MISMATCH` | товар лежит на другом складе |
| `DUPLICATE_DOCUMENT` | документ с таким идентификатором уже проведён |
| `PRODUCT_NOT_FOUND` | товар не найден |
| `EMPTY_DOCUMENT` | в документе нет строк |

## Пример

Запросы и ответы из реального запуска на PostgreSQL:

![Запросы curl](api/curl-requests.png)
