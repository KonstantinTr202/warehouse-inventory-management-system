# Диаграммы (актуальная версия)

Диаграммы в формате Mermaid — GitHub отображает их прямо на странице. Они построены по текущему исходному коду и заменяют устаревшие `*.png` из этого каталога (те сохранены как исторические).

## Архитектура

```mermaid
flowchart LR
    subgraph Client["Рабочее место (Windows)"]
        WPF["WarehouseInventory.Desktop<br/>WPF, MVVM"]
    end
    subgraph Server["Сервер / Docker"]
        API["WarehouseInventory.Api<br/>ASP.NET Core, JWT"]
    end
    EXT["Внешние системы"] -- "HTTP + JWT" --> API
    API -- "IStockUpdateService" --> CON["WarehouseInventory.Contracts"]
    API --> DATA
    WPF --> DATA["WarehouseInventory.Data<br/>сервисы, EF Core"]
    DATA -. реализует .-> CON
    DATA -- "Npgsql" --> PG[("PostgreSQL 17")]
```

## Классы (слой Data и API)

```mermaid
classDiagram
    class MovementService {
        +RegisterAsync(MovementRequest) MovementResult
        +CancelAsync(documentId, userId, reason) MovementResult
        +RegisterInventoryAsync(productId, actual, userId, comment) MovementResult
        +ReserveAsync(productId, qty) OperationResult
        +ReleaseReservationAsync(productId, qty) OperationResult
        +GetJournalAsync(type, take) List~JournalRow~
        +GetDocumentAsync(id) DocumentDetails
    }
    class DbStockUpdateService {
        +AddStockAsync(AddStockRequest, userId) StockUpdateResult
        +DeductStockAsync(DeductStockRequest, userId) StockUpdateResult
    }
    class IStockUpdateService {
        <<interface>>
    }
    class CatalogService {
        +GetProductsAsync(search) List~ProductRow~
        +SaveProductAsync(Product, newCategory) OperationResult
        +DeleteProductAsync(id) OperationResult
    }
    class WarehouseService {
        +GetMapAsync(warehouseId) List~CellInfo~
        +SaveWarehouseAsync(Warehouse) OperationResult
        +AddCellAsync(warehouseId, code, capacity) OperationResult
        +UpdateCellCapacityAsync(cellId, capacity) OperationResult
        +DeleteCellAsync(cellId) OperationResult
    }
    class ReportService {
        +GetTurnoverAsync(from, to) List~TurnoverRow~
        +GetDailyAsync(days, unit) List~DailyPoint~
        +GetUnitsAsync(days) List~string~
    }
    class CounterpartyService
    class AuthService {
        +LoginAsync(login, password) User
    }
    class DatabaseInitializer {
        +InitializeAsync(today, seedDemoData)
        +EnsureFirstAdministratorAsync(login, password) bool
        +HasDemoCredentialsAsync() bool
    }
    class TokenService {
        +Create(User) Token
    }
    IStockUpdateService <|.. DbStockUpdateService
    DbStockUpdateService --> MovementService
    MovementController --> IStockUpdateService
    OperationsController --> MovementService
    ReadController --> CatalogService
    ReadController --> MovementService
    ReadController --> CounterpartyService
    ReportsController --> ReportService
    AuthController --> AuthService
    AuthController --> TokenService
```

## ER-диаграмма

```mermaid
erDiagram
    Users ||--o{ MovementDocuments : "проводит (UserId)"
    Counterparties ||--o{ MovementDocuments : "CounterpartyId"
    MovementDocuments ||--|{ MovementLines : "строки"
    Products ||--o{ MovementLines : "ProductId"
    Categories ||--o{ Products : "CategoryId"
    Warehouses ||--o{ Cells : "WarehouseId"
    Cells |o--o| Products : "CellId (уникален)"
    Products ||--|| StockBalances : "ProductId"

    Users {
        uuid Id PK
        varchar Login UK
        varchar PasswordHash
        varchar FullName
        varchar Role
        bool IsActive
    }
    Categories {
        uuid Id PK
        varchar Name UK
    }
    Warehouses {
        uuid Id PK
        varchar Name
        varchar Address
    }
    Cells {
        uuid Id PK
        uuid WarehouseId FK
        varchar Code
        numeric Capacity
    }
    Products {
        uuid Id PK
        varchar Sku UK
        varchar Name
        uuid CategoryId FK
        varchar Unit
        numeric MinQuantity
        uuid CellId FK
        varchar Barcode
    }
    StockBalances {
        uuid ProductId PK
        numeric Quantity
        numeric Reserved
    }
    Counterparties {
        uuid Id PK
        varchar Name
        varchar Kind
        varchar Phone
    }
    MovementDocuments {
        uuid Id PK
        varchar Number UK
        varchar Type
        timestamptz CreatedAt
        uuid CounterpartyId FK
        uuid UserId FK
        varchar Comment
        bool IsInventory
        timestamptz CancelledAt
        uuid CancelledByUserId
        varchar CancelReason
    }
    MovementLines {
        uuid Id PK
        uuid DocumentId FK
        uuid ProductId FK
        numeric Quantity
    }
```

## Последовательность: отгрузка через API

```mermaid
sequenceDiagram
    actor Ext as Внешняя система
    participant API as MovementController
    participant S as DbStockUpdateService
    participant M as MovementService
    participant DB as PostgreSQL
    Ext->>API: POST /api/Movement/shipment (Bearer JWT)
    API->>API: проверка токена и роли, userId из claim
    API->>S: DeductStockAsync(request, userId)
    S->>DB: товар, склад ячейки
    S->>M: RegisterAsync(Shipment, userId, ...)
    M->>DB: BEGIN; документ с таким Id?
    M->>DB: пользователь активен? контрагент — получатель?
    M->>DB: SELECT ... FROM Products FOR UPDATE (по возрастанию Id)
    M->>DB: UPDATE StockBalances SET Quantity = Quantity - n WHERE Quantity - Reserved >= n
    alt не хватает
        M-->>S: INSUFFICIENT_STOCK (ROLLBACK)
        S-->>API: ошибка
        API-->>Ext: 400
    else хватает
        M->>DB: nextval(seq_shipment_number); INSERT документ и строки; COMMIT
        M-->>S: успех, остаток
        S-->>API: NewBalance, DocumentNumber
        API-->>Ext: 200
    end
```

## Последовательность: отмена проведения

```mermaid
sequenceDiagram
    actor Admin as Администратор
    participant UI as MovementsViewModel / OperationsController
    participant M as MovementService
    participant DB as PostgreSQL
    Admin->>UI: «Отменить документ», причина
    UI->>M: CancelAsync(id, userId, reason)
    M->>DB: BEGIN; SELECT документ FOR UPDATE
    alt уже отменён
        M-->>UI: ALREADY_CANCELLED
    else
        M->>DB: блокировка товаров; обратное изменение остатков
        M->>DB: CancelledAt, CancelledByUserId, CancelReason; COMMIT
        M-->>UI: успех
    end
```

## Варианты использования

```mermaid
flowchart LR
    K(["Кладовщик"])
    A(["Администратор"])
    E(["Внешняя система"])
    K --> U1["Вход"]
    K --> U2["Карта склада и остатки"]
    K --> U3["Приход / отгрузка"]
    K --> U4["Журнал и карточка документа"]
    K --> U5["Инвентаризация"]
    K --> U6["Резерв товара"]
    K --> U7["Контрагенты (просмотр)"]
    A --> K
    A --> U8["Товары и категории"]
    A --> U9["Склады и ячейки"]
    A --> U10["Контрагенты (правка)"]
    A --> U11["Отчёты, CSV"]
    A --> U12["Отмена проведения"]
    E --> U13["HTTP API с JWT"]
```
