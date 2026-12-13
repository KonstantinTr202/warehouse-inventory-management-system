# Docker

В контейнерах запускаются API и PostgreSQL. WPF-клиент — приложение Windows, он запускается на хосте и подключается к контейнерной базе.

## Файлы

- `Dockerfile` — двухэтапная сборка API (SDK → ASP.NET runtime), порт 8080.
- `docker-compose.yml` — сервисы `db` (PostgreSQL 17, healthcheck) и `api`.
- `.env.example` — шаблон переменных; `.env` не коммитится.
- `.dockerignore` — исключает `bin`, `obj`, `tests`, `docs`.

## Настройка `.env`

```bash
cp .env.example .env
```

| Переменная | Назначение |
|-----------|------------|
| `POSTGRES_PASSWORD` | пароль пользователя `postgres` в контейнере |
| `JWT_KEY` | ключ подписи JWT, ≥ 32 символов (например `openssl rand -base64 48`) |
| `SEED_ADMIN_LOGIN`, `SEED_ADMIN_PASSWORD` | первый администратор (пароль ≥ 8 символов, не демо) |
| `POSTGRES_PORT` | порт базы на `127.0.0.1` хоста, по умолчанию 5432 |
| `API_PORT` | порт API на `127.0.0.1` хоста, по умолчанию 8080 |

Без обязательных переменных `docker compose` не запустится и подскажет, что задать.

## Запуск

```bash
docker compose config          # проверить итоговую конфигурацию
docker compose up --build -d
docker compose ps              # оба сервиса running, db — healthy
docker compose logs api        # «Now listening on: http://[::]:8080»
```

API работает в окружении `Production`: демо-данные не создаются, Swagger выключен, создаётся только первый администратор из `.env`. Swagger доступен лишь при `ASPNETCORE_ENVIRONMENT=Development`.

Проверка:

```bash
curl -s -X POST http://127.0.0.1:8080/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"login":"<SEED_ADMIN_LOGIN>","password":"<SEED_ADMIN_PASSWORD>"}'
```

## Подключение WPF-клиента к контейнерной базе

PostgreSQL опубликован только на локальном интерфейсе (`127.0.0.1:${POSTGRES_PORT}`), поэтому клиент на той же машине подключается так (PowerShell):

```powershell
$env:WAREHOUSE_ConnectionStrings__Default = "Host=127.0.0.1;Port=5432;Database=warehouse;Username=postgres;Password=<POSTGRES_PASSWORD>"
dotnet run --project src/WarehouseInventory.Desktop
```

Войти можно под администратором из `.env`. Клиент на другой машине — только через защищённый канал (VPN/SSH-туннель), базу в сеть не публикуем.

## Данные

Данные лежат в томе `pgdata` и сохраняются при `docker compose down` / `up`. Полное удаление вместе с данными — `docker compose down -v`.

## Безопасность

API и база слушают только `127.0.0.1`. Для доступа из сети нужен обратный прокси с HTTPS — см. [security.md](security.md).

> Результаты проверки развёртывания фиксируются в [протоколе приёмки](acceptance-testing.md).
