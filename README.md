# Link Tracker

Telegram-бот для отслеживания изменений в репозиториях GitHub и вопросах Stack Overflow. Пользователь добавляет ссылку, назначает теги и получает уведомления об обновлениях.

## Как пользоваться

| Команда | Действие |
| --- | --- |
| `/start` | Зарегистрировать чат |
| `/track` | Добавить ссылку и теги в диалоге |
| `/list` | Показать подписки |
| `/untrack https://github.com/dotnet/runtime` | Удалить подписку |
| `/cancel` | Завершить текущий диалог |
| `/help` | Показать справку |

## Запуск в Docker

Для запуска нужны Docker с Linux-контейнерами и Docker Compose v2. Полный состав включает три брокера Kafka и три узла Valkey. При первом запуске загрузка образов и инициализация кластера могут занять несколько минут.

1. Скопируйте `.env.example` в `.env`, если локального файла ещё нет.
2. Укажите в `BOT_TOKEN` токен от [BotFather](https://t.me/BotFather). Запускайте только один экземпляр бота на токен. При запуске бот отключает webhook и начинает получать обновления через long polling.
3. Выполните в корне репозитория

```sh
docker compose up -d --build bot scrapper ai-agent
docker compose ps -a
docker compose logs -f bot scrapper
```

EF Core применяет миграции автоматически. Одноразовые контейнеры `kafka-init` и `valkey-cluster-init` после настройки кластера завершаются с кодом 0. Для запуска Grafana, Prometheus и Kafka UI выполните `docker compose up -d grafana kafka-ui`. Команда `docker compose down` остановит проект и сохранит именованные тома.

Для проверки API без Telegram достаточно `docker compose up -d --build scrapper`. Этот вариант запускает Scrapper и его зависимости. Доставка уведомлений требует работающего бота.

| Параметр в .env | Назначение |
| --- | --- |
| `BOT_TOKEN` | Обязателен для сервиса Bot |
| `GITHUB_TOKEN` | Необязательный токен GitHub API |
| `STACKOVERFLOW_TOKEN` | Необязательный токен Stack Exchange API |
| `POSTGRES_PORT` | Порт PostgreSQL на хосте, по умолчанию 15432 |

Конфигурация Compose предназначена для локальной разработки. Порты опубликованы на 127.0.0.1. У внутренних API нет авторизации. Не открывайте их в интернет. Пароли PostgreSQL и Grafana в Compose демонстрационные.

## Сервисы

| Проект | Задачи |
| --- | --- |
| [Bot](src/LinkTracker.Bot) | Обрабатывает команды, ведёт состояние диалога и отправляет уведомления в Telegram |
| [Scrapper](src/LinkTracker.Scrapper) | Хранит подписки в PostgreSQL, периодически опрашивает API, кэширует списки ссылок по чатам в Valkey |
| [AiAgent](src/LinkTracker.AiAgent) | Читает отдельный поток событий из Kafka, фильтрует, сокращает и группирует сообщения |
| [Messaging.Contracts](src/LinkTracker.Messaging.Contracts) | Содержит общие gRPC-контракты и модели событий |

Bot обращается к Scrapper по gRPC. Для уведомлений Scrapper сначала вызывает Bot по gRPC, затем пробует HTTP и при необходимости Kafka. Основной топик уведомлений — `link-updates`, очередь ошибок — `link-updates-dlq`.

AiAgent читает `link.raw-updates` и пишет в `link.processed-updates`. Этот поток запускается отдельно от основной цепочки уведомлений. По умолчанию текст сокращается локально алгоритмом Truncate.

## Проверка запуска

| Сервис | Адрес на хосте |
| --- | --- |
| Bot | [Состояние](http://localhost:5000/health) · [Метрики](http://localhost:8011/metrics) |
| Scrapper | [Состояние](http://localhost:5001/health) · [Метрики](http://localhost:8010/metrics) · gRPC на порту 5002 |
| AiAgent | [Состояние](http://localhost:5003/health) |
| Наблюдение | [Prometheus](http://localhost:9090/targets) · [Grafana](http://localhost:3000) · [Kafka UI](http://localhost:8080) |

Проверка подписки в PowerShell на локальном тестовом стенде

```powershell
$api = 'http://127.0.0.1:5001'
$chat = 900001
$body = @{ chatId = $chat; url = 'https://github.com/dotnet/runtime'; tags = 'dotnet' } | ConvertTo-Json
Invoke-RestMethod "$api/tg-chat/$chat" -Method Post
Invoke-RestMethod "$api/links" -Method Post -ContentType application/json -Body $body
(Invoke-RestMethod "$api/links").links
Invoke-RestMethod "$api/links" -Method Delete -ContentType application/json -Body $body
Invoke-RestMethod "$api/tg-chat/$chat" -Method Delete
```

## Сборка и тестирование

Установите .NET 9 SDK. Для интеграционных тестов запустите Docker. Testcontainers создаёт отдельные экземпляры PostgreSQL, Kafka и Valkey.

```sh
dotnet restore linktracker.sln
dotnet build linktracker.sln -c Release --no-restore
dotnet test linktracker.sln -c Release --no-build --filter "FullyQualifiedName!~LoadTestDataTests"
```

`LoadTestDataTests` содержит ручные операции заполнения и очистки нагрузочной базы. Используйте для них только отдельную тестовую БД. [Сценарий k6](performance-tests/k6/scenarios.js) проверяет получение списка подписок по gRPC.

Проверенный режим работы с PostgreSQL — `DataAccess:AccessType=ORM`. Старые SQL-репозитории используют другую схему имён таблиц и требуют доработки перед переключением.
