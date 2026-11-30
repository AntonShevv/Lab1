# Лабораторная работа №6 — взаимодействие компонентов по модели Pub/Sub

Дисциплина «Распределённые и облачные системы». Работа выполняется как продолжение проекта ЛР №5
и использует ту же предметную область — **заказ и доставка цветов (вариант 14)**.

Промышленный брокер (Kafka, RabbitMQ, ActiveMQ) не используется: Publisher, Broker, очередь
и Subscriber реализованы средствами C#.

## Вариант 14

| Событие | Когда публикуется |
|---|---|
| `OrderCreated` | создан заказ (`CreateOrder`, `CreateOrderWithTransaction`) |
| `BouquetPrepared` | изменён состав букета (`CustomizeBouquet`) |
| `FloristAssigned` | назначен флорист (`AssignFlorist`) |
| `DeliveryArranged` | организована доставка (`ArrangeDelivery`) |

Подписчики:

| Subscriber | Подписки | Задержка | Назначение |
|---|---|---|---|
| `Logger` | все 4 события | 1000 мс | ведёт журнал событий |
| `FloristService` | `BouquetPrepared`, `FloristAssigned` | 3000 мс | меняет состояние сборки заказов (бизнес-логика) |
| `NotificationService` | `OrderCreated`, `DeliveryArranged` | 2000 мс | формирует уведомления клиенту |
| `AnalyticsService` | все 4 события | 500 мс | новый подписчик: статистика и задержки, данные не меняет |

## Архитектура

```
Client ──HTTP──> Server ──> Actions (бизнес-логика, БД)
                              │  формирует Event
                              ▼
                          Publisher            (не знает подписчиков)
                              │
                              ▼
                       BrokerCluster           (2 брокера, очередь, ретраи)
                        │            │
                 Broker-1        Broker-2
                  │     │            │      │
              Logger  Florist   Notification  Analytics
```

* **Event** — `Server/PubSub/Event.cs`: `EventId`, `EventType`, `EntityId`, `Timestamp`, `ClientId`, `Data`.
* **Publisher** — `Server/PubSub/EventPublisher.cs`: получает событие от сервера, передаёт кластеру брокеров,
  возвращает результат публикации и фиксирует ошибку.
* **Broker** — `Server/PubSub/EventBroker.cs`: хранит подписки, определяет получателей, доставляет событие,
  делает до 3 попыток доставки, складывает неудачные события в очередь.
* **BrokerCluster** — `Server/PubSub/BrokerCluster.cs`: два брокера, распределение подписчиков,
  очередь событий для недоступного брокера, повторная доставка.
* **Subscriber** — `Server/PubSub/Subscribers/*` на базе `SubscriberBase.cs`: доступность, искусственная
  задержка, имитация сбоя обработки, статистика.
* **Журнал** — `Server/PubSub/EventJournal.cs`, компактный формат строк как в задании:
  `[14:25:10.100] Event received (OrderCreated)`, `[14:25:10.135] Broker-1 → Logger`,
  `[14:25:10.220] Logger → SUCCESS`.

Сборка всей инфраструктуры — `Server/PubSub/PubSubHost.cs`. Сервер вызывает только `PubSubHost.Publish(evt)`,
поэтому добавление нового подписчика не требует изменений ни в сервере, ни в Publisher
(часть 4 лабораторной).

Публикация выполняется асинхронно: подписчики с задержками 1–3 с не задерживают ответ клиенту.

## Пункты меню клиента (ЛР №6)

| Пункт | Действие |
|---|---|
| 18 | состояние Pub/Sub: брокеры, подписчики, очереди, статистика, хвост журнала |
| 19 | отключить / включить Subscriber (имитация отказа) |
| 20 | отключить / включить Broker (имитация отказа брокера) |
| 21 | смоделировать сбой обработки: `имя;N` — следующие N доставок завершатся ошибкой |
| 22 | зарегистрировать нового Subscriber во время работы и подписать его на события |

Операции сервера: `GetPubSubStatus`, `ToggleSubscriber`, `ToggleBroker`, `FailSubscriber`,
`RegisterSubscriber` (данные: `Имя;Тип1,Тип2[;задержка]`, вместо типов можно указать `all`).

## Сценарии демонстрации

**Часть 1–2 (базовая модель, несколько подписчиков, несколько типов событий).**
Пункты 1 → 2 → 3 → 4. В консоли сервера видно полный цикл: `Event received`,
`Broker → Subscriber`, `Subscriber → SUCCESS`; события, на которые подписчик не подписан,
к нему не приходят (например, `FloristService` не получает `OrderCreated`).

**Часть 3 (отказ Subscriber).** Пункт 19 → `NotificationService` (UNAVAILABLE), затем пункт 1.
`Logger`, `FloristService` и `AnalyticsService` получают событие, `NotificationService → UNAVAILABLE`,
событие сохраняется в очередь брокера. Пункт 19 снова — событие доставляется из очереди.

**Часть 4 (новый Subscriber).** `AnalyticsService` подключён в `PubSubHost` и получает события,
при этом `EventPublisher` о нём не знает — добавление сводится к одной строке регистрации.

Нового подписчика можно добавить и во время работы: пункт 22 → имя, например `MetricsService`,
типы событий `all` (или `OrderCreated,DeliveryArranged`), задержка `500`. В журнале появится
`REGISTERED MetricsService → ...`, после пункта 1 — `Broker-2 → MetricsService` и
`MetricsService → SUCCESS`; в пункте 18 виден его `ProcessedCount` и список полученных событий.
Код `EventPublisher` и `Actions` при этом не меняется.

Повторная доставка: пункт 21 → `Logger;2`, затем пункт 1 — в журнале
`Broker-1 → Logger`, `Logger → FAIL`, `Broker-1 → Logger (retry 2)`, `Logger → FAIL`,
`Broker-1 → Logger (retry 3)`, `Logger → SUCCESS`.

**Часть 5 (несколько Broker, очередь, повторная доставка, несколько клиентов).**
Пункт 20 → `Broker-1` (UNAVAILABLE), затем пункт 1: событие попадает в очередь кластера,
второй брокер продолжает работу. Пункт 20 снова — `Broker-1 → RETRY` и доставка.
Несколько клиентов проверяются запуском двух экземпляров клиента: в журнале у событий
разные `ClientId`, а `AnalyticsService` показывает задержки публикации → обработки по типам событий.

## Прямое взаимодействие и Pub/Sub

| Критерий | Прямое взаимодействие (до ЛР №6) | Pub/Sub |
|---|---|---|
| Кто о ком знает | сервер знал каждый компонент и вызывал его сам | Publisher знает только брокера |
| Где логика маршрутизации | в сервере | в Broker (по типу события) |
| Добавление компонента | правка кода сервера | регистрация подписки, Publisher не меняется |
| Отказ одного получателя | исключение в цепочке вызова | ловится брокером, остальные работают |
| Связанность | сильная (compile-time) | слабая (по типу события) |
| Сложность | проще отладка | сложнее трассировка, возможны повторы (at-least-once) |

## Тесты

```bash
cd ClientServer
dotnet build ClientServer.sln
dotnet run --project Tests/Tests.csproj      # Enter — запуск
```

`Tests/PubSubTests.cs` — 12 unit-тестов без сервера и БД: создание события, регистрация подписки,
доставка подписанному и недоставка неподписанному, одно событие нескольким подписчикам,
фильтрация по типам, отказ подписчика, очередь и повторная доставка, новый подписчик без изменения
Publisher, некорректное событие, недоступный broker.

Тесты 1–4 в `Tests/Test.cs` — старые HTTP-проверки, им нужен запущенный сервер и SQL Server.

Только Pub/Sub-тесты через xunit:

```bash
dotnet test Tests/Tests.csproj --filter FullyQualifiedName~PubSubTests
```

## Лабораторная работа №7 — выбор лидера и консенсус

Выполнена как продолжение ЛР №6 в той же предметной области (вариант 14, заказ и доставка цветов).
Структура проекта не менялась: подсистема добавлена в проект **Server** рядом с `PubSub`
(каталог `Server/Consensus`), в клиент добавлены пункты меню, тесты — в проект `Tests`.

### Модель

```
ClusterHost (аналог PubSubHost)
   │
   ▼
Cluster ── Election (max ID) ── Heartbeat ── Proposal ── Vote ── Majority
   │
   ├── ClusterNode  Node 1..Node 5: ID, Status (AVAILABLE/FAILED), Role (LEADER/FOLLOWER)
   └── ClusterTransport: сообщения HEARTBEAT / ELECTION / PROPOSE, недоступный узел → NO RESPONSE
```

* `Server/Consensus/ClusterNode.cs` — узел: уникальный ID, состояние, роль, знание о других узлах,
  очередь входящих сообщений и обработка heartbeat / выборов / голосования.
* `Server/Consensus/ClusterTransport.cs` — передача сообщений и моделирование отсутствия ответа.
* `Server/Consensus/Cluster.cs` — выборы лидера (доступный узел с максимальным ID), проверка
  доступности по heartbeat, обнаружение отказа лидера, повторные выборы, предложение значения,
  голосование YES/NO и определение большинства.
* `Server/Consensus/ClusterJournal.cs` — журнал: `[14:20:10.160] Node 5 elected as LEADER`,
  `[14:25:05.100] Node 5 → HEARTBEAT TIMEOUT`, `[14:25:07.000] Node 4 elected as LEADER`,
  `[14:30:10.100] Leader Node 4 → PROPOSE Version=12`, `[14:30:10.150] YES = 4`,
  `[14:30:10.151] Majority = 3`, `[14:30:10.152] CONSENSUS ACHIEVED`.

Большинство считается от общего числа узлов (`NodeCount / 2 + 1`): для 5 узлов это 3,
для 4 узлов — тоже 3. При 2 доступных узлах из 5 консенсус не объявляется.

### Пункты меню клиента (ЛР №7)

| Пункт | Действие |
|---|---|
| 23 | состояние кластера: узлы, статусы, роли, лидер, большинство, хвост журнала |
| 24 | выборы лидера |
| 25 | heartbeat-проверка и обнаружение отказа (с автоматическим повторным выбором) |
| 26 | смоделировать отказ узла: `5` или `4,5` |
| 27 | восстановить узел и выбрать лидера заново |
| 28 | предложить значение (например `OrderStatus=Confirmed`) и проголосовать |
| 29 | эксперименты 1–4 из части 6 задания |
| 30 | журнал работы узлов |

Операции сервера: `GetClusterStatus`, `RunElection`, `CheckHeartbeats`, `SimulateNodeFailure`,
`RestoreNode`, `ProposeValue`, `RunConsensusExperiment`, `GetClusterJournal`.
Кластер создаётся при старте сервера: `ClusterHost.Initialize()` в `Server/Server/Server.cs`.

### Сценарий демонстрации

1. Пункт 24 — лидером становится `Node 5` (максимальный доступный ID), остальные — FOLLOWER.
2. Пункт 26 → `5` — узел перестаёт отвечать, heartbeat фиксирует `Node 5 → HEARTBEAT TIMEOUT`
   и выполняется повторный выбор: `Node 4 elected as LEADER`.
3. Пункт 28 — лидер предлагает `OrderStatus=Confirmed`, доступные узлы голосуют YES,
   в журнале `YES = 4`, `Majority = 3`, `CONSENSUS ACHIEVED`.
4. Пункт 26 → `3,4,5` — остаётся 2 из 5 узлов, пункт 28 даёт `CONSENSUS NOT ACHIEVED`,
   решение не принимается.
5. Пункт 29 позволяет прогнать все четыре эксперимента части 6 и увидеть ожидаемый результат.

### Тесты

`Tests/ClusterTests.cs` — 19 unit-тестов без сервера и БД: создание узлов, уникальность ID,
определение доступных узлов, выбор лидера по максимальному ID, запрет выбора недоступного узла,
обнаружение отказа лидера, повторный выбор, единственность лидера, выборы без доступных узлов,
большинство, положительное и отрицательное голосование, достижение и недостижение консенсуса,
отсутствие голоса недоступного узла, работа после смены лидера, ошибочные сообщения, ошибки операций
и соответствие экспериментов 1–4 ожидаемым результатам.

```bash
cd ClientServer
dotnet test Tests/Tests.csproj --filter FullyQualifiedName~ClusterTests
```

### Связь с реальными алгоритмами

| Лабораторная модель | Raft / Paxos / Zab |
|---|---|
| Node | участник распределённой системы |
| Leader election по максимальному ID | выборы лидера (Raft), предлагающий (Paxos), лидер (Zab) |
| Heartbeat | проверка жизни лидера, таймауты |
| Голосование YES/NO | голосование / принятие предложения |
| Majority | кворум (quorum) |
| CONSENSUS ACHIEVED | фиксация решения большинством |

Полные Paxos/Raft/Zab не реализуются: модель намеренно упрощена (нет журналов репликации,
термов и реальных сетевых разрывов).

## Ограничения

* Узлы кластера ЛР №7 работают в одном процессе сервера: отказ моделируется состоянием
  `NodeStatus.Failed`, при котором узел не отвечает на сообщения, а не реальным сетевым разрывом.
* Heartbeat-проверка выполняется по запросу клиента (пункты 25/26/29), фонового таймера нет —
  это делает демонстрацию отказов воспроизводимой.
* Строки подключения к SQL Server (`FlowerShop`, `FlowerShop_Replica`) с ЛР №8 читаются из переменных
  окружения (`PRIMARY_CONNECTION_STRING`, `REPLICA_CONNECTION_STRING`, см. раздел ЛР №8).
  Значения по умолчанию — локальный SQL Server `DESKTOP-QO6K9KT\MSSQLSERVER01`, поэтому локальный
  запуск не изменился.
* Pub/Sub реализован в проекте **Server** (`Server_Lock.csproj`) — актуальной версии с репликацией.
  `Server_Semaphore` оставлен как снимок более ранней лабораторной и Pub/Sub не содержит.
* Брокеры и подписчики находятся в одном процессе сервера: отказы моделируются состоянием
  `IsAvailable`, а не реальным сетевым разрывом. Очередь событий хранится в памяти.

## Лабораторная работа №8 — контейнеризация распределённого приложения (Docker)

Работа выполнена как продолжение проекта ЛР №6–№7, предметная область и архитектура сохранены:
**заказ и доставка цветов (вариант 14)**. Добавлены Dockerfile, `compose.yaml` и конфигурация
через переменные окружения; бизнес-логика, Pub/Sub и подсистема консенсуса не изменялись.

### 1. Компоненты и решение о контейнеризации

| Компонент | Назначение | Технологии | Параметры конфигурации | Сеть | Зависимости |
|---|---|---|---|---|---|
| `server` (проект **Server**) | HTTP-сервер: операции предметной области, Pub/Sub, кластер узлов, репликация Primary → Replica | C#, .NET 8, `HttpListener`, EF Core 8, `Microsoft.Data.SqlClient` | `SERVER_PREFIX`, `PRIMARY_CONNECTION_STRING`, `REPLICA_CONNECTION_STRING`, `DB_RETRY_COUNT`, `DB_RETRY_DELAY_SECONDS` | порт 3000, сеть `flowershop-net` | SQL Server (`db`) |
| `db` | СУБД с двумя базами: `FlowerShop` (Primary) и `FlowerShop_Replica` (Replica) | официальный образ `mcr.microsoft.com/mssql/server:2022-latest` | `MSSQL_SA_PASSWORD`, `ACCEPT_EULA`, `MSSQL_PID` | порт 1433 внутри сети, публикуется на хост по `MSSQL_PORT` | — |
| `client` (проект **Client**) | консольный клиент: меню операций предметной области | C#, .NET 8 | `SERVER_URL` | обращается к `server:3000` | `server` |

Почему разделение именно такое:

* **Server** — единственный самостоятельный процесс приложения на C#, он контейнеризируется
  собственным Dockerfile (минимальное требование задания).
* **SQL Server** — внешняя СУБД, для неё используется готовый официальный образ.
  Обе базы (`FlowerShop` и `FlowerShop_Replica`) размещены в одном экземпляре SQL Server, потому что
  репликация обращается к таблицам другой базы этого же сервера (`FlowerShop.dbo.Customers`)
  запросами между базами. Два отдельных контейнера СУБД потребовали бы linked server, то есть
  изменили бы логику репликации. Архитектура «Primary/Replica» при этом сохранена: это две разные
  базы с раздельными строками подключения и раздельными флагами доступности.
* **Client** контейнеризирован дополнительно, чтобы показать взаимодействие двух контейнеров
  приложения по Docker Network по имени сервиса. Клиент допускается запускать и на хосте — оба
  варианта описаны ниже.
* Pub/Sub (брокеры и подписчики) и узлы кластера ЛР №7 работают **внутри процесса сервера** —
  отдельные контейнеры для классов одного процесса не создаются (это прямо оговорено в задании).

### 2. Конфигурация через переменные окружения

Строки подключения больше не «зашиты» в код: они читаются из переменных окружения
(`Server/Configuration/ServerConfig.cs`). Если переменная не задана, используются прежние значения
для локального запуска (SQL Server `DESKTOP-QO6K9KT\MSSQLSERVER01`, пользователь `student`),
поэтому запуск без Docker не изменился.

| Переменная | Назначение | Значение по умолчанию |
|---|---|---|
| `SERVER_PREFIX` | префикс `HttpListener` | `http://localhost:3000/` (в контейнере — `http://+:3000/`) |
| `PRIMARY_CONNECTION_STRING` | строка подключения к `FlowerShop` | локальный SQL Server |
| `REPLICA_CONNECTION_STRING` | строка подключения к `FlowerShop_Replica` | локальный SQL Server |
| `DB_RETRY_COUNT` | число попыток подключения к БД при старте | `20` |
| `DB_RETRY_DELAY_SECONDS` | пауза между попытками, с | `3` |
| `SERVER_URL` (клиент) | адрес сервера | `http://localhost:3000/` |

Имена баз для запросов между БД при репликации определяются из этих же строк подключения
(`ServerConfig.DatabaseName`), поэтому один и тот же образ работает и с локальной БД, и с контейнером.

Пароль СУБД в репозитории не хранится: `compose.yaml` подставляет `${MSSQL_SA_PASSWORD}` из файла `.env`
(образец — `.env.example`, сам `.env` в `.gitignore`). Если пароль не задан, Compose завершается
с понятной ошибкой конфигурации.

### 3. Dockerfile (`Server/Dockerfile`)

Многоэтапная сборка: сборка на `mcr.microsoft.com/dotnet/sdk:8.0`, запуск на
`mcr.microsoft.com/dotnet/runtime:8.0` (без SDK), что уменьшает итоговый образ.

| Инструкция | Что делает |
|---|---|
| `FROM ... sdk:8.0 AS build` | первый этап: образ с .NET SDK 8 |
| `WORKDIR /src` | рабочая директория сборки |
| `COPY ["Server/Server_Lock.csproj", "Server/"]` + `RUN dotnet restore` | восстановление NuGet отдельным слоем (кэш не сбрасывается при правке кода) |
| `COPY Server/ Server/` | копирование исходников сервера |
| `RUN dotnet publish ... -o /app/publish` | публикация приложения |
| `FROM ... runtime:8.0 AS final` | второй этап: только среда выполнения |
| `COPY --from=build /app/publish .` | перенос опубликованных файлов |
| `ENV SERVER_PREFIX=http://+:3000/` | сервер слушает все интерфейсы контейнера |
| `EXPOSE 3000` | документирует порт (сам порт не публикует) |
| `ENTRYPOINT ["dotnet", "Server_Lock.dll"]` | команда запуска контейнера |

Сборка выполняется из корня репозитория (контекст — папка `ClientServer`), `.dockerignore` исключает
`bin`, `obj`, `.git`, `.env`, тесты и документацию.

### 4. Запуск

Подготовка (один раз):

```bash
cd ClientServer
cp .env.example .env          # задать свой MSSQL_SA_PASSWORD
```

**Часть 1. Образ и один контейнер**

```bash
docker build -f Server/Dockerfile -t flowershop-server:lab8 .
docker images | grep flowershop              # образ создан
docker run -d --name flowershop-server \
  -p 3000:3000 \
  -e SERVER_PREFIX=http://+:3000/ \
  -e PRIMARY_CONNECTION_STRING="Server=<host>,1433;Database=FlowerShop;User Id=sa;Password=<пароль>;TrustServerCertificate=True;Encrypt=False;" \
  -e REPLICA_CONNECTION_STRING="Server=<host>,1433;Database=FlowerShop_Replica;User Id=sa;Password=<пароль>;TrustServerCertificate=True;Encrypt=False;" \
  flowershop-server:lab8
docker ps -a                                # состояние и опубликованные порты
docker logs -f flowershop-server            # журнал приложения
```

**Часть 2–3. Всё приложение через Docker Compose**

```bash
docker compose up --build -d                 # db + server
docker compose ps                            # статусы сервисов
docker compose logs -f server                # журнал сервера
docker compose run --rm client               # клиент в отдельном контейнере
```

Клиент на хосте подключается к тому же серверу по `http://localhost:3000/` (порт опубликован).

**Часть 4. Остановка и восстановление**

```bash
docker compose stop server                   # остановить сервер
docker compose logs --tail=50 server         # журнал до/во время отказа
docker compose start server                  # повторный запуск
docker compose ps                            # состояние после восстановления
docker compose stop db                       # остановить СУБД: сервер вернёт понятную ошибку
docker compose start db
docker compose down                          # остановить всё (данные в томе сохраняются)
docker compose down -v                       # удалить вместе с томом БД
```

### 5. Docker Network

* Создаётся пользовательская сеть `flowershop-net` (bridge). Compose подключает к ней все сервисы.
* Сервер обращается к БД по строке `Server=db,1433`, клиент — по адресу `http://server:3000/`,
  то есть **по именам сервисов**, а не по `localhost`: внутри контейнера `localhost` — это сам контейнер.
* Проверка связи между контейнерами:

```bash
docker compose exec server sh -c 'getent hosts db'                 # имя db резолвится
docker compose exec client curl -s -X POST http://server:3000/ \
  -H "Content-Type: application/json" \
  -d '{"Operation":"GetBouquets","Data":"","ClientId":"net-test"}'
```

### 6. Порты

| Порт | Где | Назначение |
|---|---|---|
| 3000 | контейнер `server` | приложение слушает (`SERVER_PREFIX=http://+:3000/`) |
| 3000 | хост | опубликован (`ports: 3000:3000`) — для клиента и тестов с хоста |
| 1433 | контейнер `db` | внутренний порт SQL Server (сервер обращается `db,1433`) |
| 1433 | хост | `MSSQL_PORT` — нужен только для внешних подключений к БД |

`EXPOSE 3000` в Dockerfile только документирует порт: доступ с хоста появляется лишь после `-p`/`ports`.

### 7. Обработка ошибок

| Ситуация | Поведение |
|---|---|
| БД ещё не готова при старте контейнера | сервер повторяет подключение `DB_RETRY_COUNT` раз с паузой `DB_RETRY_DELAY_SECONDS`; в журнале `[DB] Попытка N/M: ...` |
| БД недоступна после всех попыток | сервер **не падает**: пишет сообщение и продолжает принимать запросы, клиент получает `Ошибка выполнения операции: ...` |
| Порт занят / неверный префикс | `HttpListenerException` перехватывается, в журнале понятное сообщение с подсказкой |
| Неверная строка подключения | вывод конфигурации в журнале при старте (`[CONFIG] Primary: ...`) и сообщение об ошибке в ответе на запрос |
| Невалидный JSON / неизвестная операция | ответ `Success = false` с текстом ошибки (сохранено из предыдущих ЛР) |
| Недоступен Primary | существующий механизм failover на Replica (ЛР №5); полный отказ — `docker compose stop db` |
| Остановлен контейнер сервера | клиент получает ошибку соединения; после `docker compose start server` работа продолжается, данные БД сохраняются в томе |
| Ошибка конфигурации Compose | `${MSSQL_SA_PASSWORD:?...}` — Compose завершается с указанием, какую переменную задать |

### 8. Тестирование

Unit-тесты (сервер и БД не нужны):

```bash
cd ClientServer
dotnet test Tests/Tests.csproj --filter FullyQualifiedName~ConfigurationTests   # 8 тестов ЛР №8
dotnet test Tests/Tests.csproj --filter FullyQualifiedName~PubSubTests          # 12 тестов ЛР №6
dotnet test Tests/Tests.csproj --filter FullyQualifiedName~ClusterTests         # 19 тестов ЛР №7
```

`Tests/ConfigurationTests.cs` проверяет новую логику контейнеризации: значения по умолчанию без
переменных окружения (локальный запуск не сломан), подстановку `SERVER_PREFIX`,
`PRIMARY_CONNECTION_STRING`, `REPLICA_CONNECTION_STRING`, параметров ожидания БД, извлечение имени БД
из строки подключения, замену некорректных значений значениями по умолчанию и экранирование имени БД
в SQL-запросах репликации.

Интеграционные тесты с контейнеризированными компонентами (нужен запущенный `docker compose`):

```bash
dotnet test Tests/Tests.csproj --filter FullyQualifiedName~FlowerShopTests
```

`Tests/Test.cs` — HTTP-проверки сервера и БД: получение букетов, два клиента одновременно,
параллельная обработка запросов, повторное получение данных.

Нагрузочное тестирование:

```bash
SERVER_URL=http://localhost:3000/ REQUESTS=200 CONCURRENCY=10 bash scripts/load-test.sh
```

Скрипт отправляет параллельные запросы `GetBouquets`, считает успешные ответы, среднее и
максимальное время ответа и пропускную способность; при ненулевых ошибках завершается с кодом 1.

### 9. Сравнение запуска с Docker и без Docker

| Критерий | Без Docker | Docker / Docker Compose |
|---|---|---|
| Последовательность запуска | установить .NET 8 SDK, SQL Server, создать БД, запустить сервер, затем клиент | `docker compose up --build` |
| Необходимое окружение | .NET SDK/рантайм нужной версии, SQL Server, права на создание БД, строки подключения в коде | Docker Desktop; всё остальное — в образах |
| Передача конфигурации | правка `PrimaryDbContext.cs`, `ReplicaDbContext.cs`, `ReplicationService.cs` | переменные окружения в `compose.yaml` |
| Сетевое взаимодействие | `DESKTOP-QO6K9KT\MSSQLSERVER01`, `localhost:3000` | имена сервисов `db`, `server` в сети `flowershop-net` |
| Повторный запуск | повторить установку/настройку на другой машине | одинаковый образ на любой машине с Docker |
| Диагностика | консоль сервера, файлы логов | `docker logs`, `docker compose ps`, `docker inspect` |
| Хранение данных | файлы БД на хосте | том `mssql-data`; `docker compose down` данные сохраняет, `down -v` — удаляет |
| Восстановление после отказа | перезапуск процесса вручную | `restart: unless-stopped`, `docker compose start` |

### 10. Результаты экспериментов

Наблюдения при выполнении работы (Docker Desktop, Linux-контейнеры, Windows 10/11 + WSL2).

| Эксперимент | Команда | Результат |
|---|---|---|
| Сборка образа сервера | `docker build -f Server/Dockerfile -t flowershop-server:lab8 .` | образ `flowershop-server:lab8` создан; в журнале сборки `dotnet restore` → `dotnet publish` → перенос в `mcr.microsoft.com/dotnet/runtime:8.0` |
| Unit-тесты ЛР №8 | `dotnet test ... --filter ConfigurationTests` | пройдено 8 из 8 |
| Запуск стека | `docker compose up -d --build` | `flowershop-db` — `Up (healthy)`, `flowershop-server` — `Up`, порты `0.0.0.0:3000->3000/tcp` и `0.0.0.0:1433->1433/tcp` |
| Инициализация БД в контейнере | `docker compose logs server` | `[CONFIG] Префикс сервера: http://+:3000/`, `[CONFIG] Primary: FlowerShop, Replica: FlowerShop_Replica`, `Primary (FlowerShop) инициализирована`, `Replica (FlowerShop_Replica) инициализирована`, `[DB] База данных готова (попытка 1/30)`, `Сервер запущен` |
| Операция 1: просмотр букетов (`GetBouquets`) | HTTP-запрос через порт 3000 | `Success = true`, получены 3 букета из `FlowerShop` |
| Операция 2: создание заказа (`CreateOrder`) | `CustomerId=1, BouquetId=1` | `{"OrderId":1,"Total":400.00}`; в журнале `Primary → SUCCESS`, `Replication → SUCCESS`, `Replica → UPDATE SUCCESS`, очередь остатка букета уменьшена, событие `OrderCreated` доставлено подписчикам |
| Операция 3: просмотр заказов (`GetOrders`) | HTTP-запрос | `Success = true`, заказ с вложенными `Customer`, `Bouquet`, `Florist`, `Delivery` |
| Интеграционные тесты | `dotnet test ... --filter FlowerShopTests` | пройдено 4 из 4 (сервер и БД в контейнерах) |
| Остановка сервера | `docker compose stop server` | контейнер `flowershop-server` остановлен, `db` продолжает работать; запрос клиента завершается ошибкой соединения (curl: `exit 7`, connection refused) |
| Повторный запуск сервера | `docker compose start server` | сервер доступен через ~3–6 с, операции выполняются, данные БД сохранены |
| Остановка БД | `docker compose stop db` | в журнале `Primary → UNAVAILABLE: ... (provider: TCP Provider, error: 35 ...)`, `Replica → UNAVAILABLE`, клиент получает `Ошибка выполнения операции: Оба экземпляра данных (Primary и Replica) недоступны`; из-за таймаутов подключения ответ приходит примерно через 30 с |
| БД запущена снова | `docker compose start db` | СУБД снова `healthy` через ~6 с, но в приложении сохраняются флаги недоступности из ЛР №5 — операции продолжают возвращать ошибку, пока не выполнено восстановление |
| Восстановление после отказа БД | пункт 17 клиента (`RestorePrimary`) | `Primary восстановлен и синхронизирован`, после этого `GetBouquets`/`GetOrders` снова выполняются, заказ №1 на месте |
| Взаимодействие контейнеров | `docker compose run --rm --entrypoint sh client -c "getent hosts server; getent hosts db"` | `172.22.0.3 server`, `172.22.0.2 db` — имена сервисов резолвятся в общей сети `flowershop-net` |
| Клиент в контейнере | `docker compose run --rm client`, пункты 5, 6 | клиент подключается к `http://server:3000/` и выводит букеты и заказы из БД |
| Сохранность данных | `docker compose down` (без `-v`) → `docker compose up -d` | том `mssql-data` сохранил данные: заказ №1 и изменённый остаток букета остались после пересоздания контейнеров |
| Нагрузочное тестирование | `REQUESTS=200 CONCURRENCY=10 bash scripts/load-test.sh` | 200 из 200 запросов `HTTP 200`, ошибок 0, среднее время ответа 0.005 с, максимальное 0.025 с; пропускная способность по замеру скрипта ~11 запросов/с (ограничена запуском отдельного процесса `curl` на каждый запрос, а не сервером) |

Дополнительно при проверке в контейнере была найдена и исправлена ошибка
предыдущих ЛР: `GetOrders` падал с `A possible object cycle was detected`,
потому что EF Core связывает заказ с клиентом, а клиента — с его заказами
(`Order → Customer → Orders → ...`). Из-за этого запрос ошибочно считался
признаком недоступности БД, и оба экземпляра помечались недоступными.
Списки сущностей теперь сериализуются с `ReferenceHandler.IgnoreCycles`
(`Server/BusinessLogic/Actions.cs`), просмотр заказов работает.

### 11. Полный цикл проверки (кратко)

```bash
cd ClientServer
cp .env.example .env                 # задать пароль
docker compose up --build -d
docker compose ps                    # оба сервиса Up, server стартовал после healthy db
docker compose logs server | head -30
curl -s -X POST http://localhost:3000/ -H "Content-Type: application/json" \
  -d '{"Operation":"GetBouquets","Data":"","ClientId":"check"}'
dotnet test Tests/Tests.csproj --filter FullyQualifiedName~FlowerShopTests
bash scripts/load-test.sh
docker compose run --rm client       # пункты 1–8, 18, 23 клиента
docker compose down                  # остановка; данные остаются в томе mssql-data
```

## Лабораторная работа №9 — развёртывание распределённого приложения в Kubernetes

Работа выполнена как продолжение ЛР №6–№8: та же предметная область — **заказ и доставка цветов
(вариант 14)**, тот же серверный проект **Server** (`Server_Lock.csproj`) и Docker-образ из ЛР №8.
Бизнес-логика, Pub/Sub и подсистема консенсуса не изменялись; добавлены параметр конфигурации
`APP_MODE`, идентификатор экземпляра в журнале и манифесты Kubernetes.

### 1. Файлы ЛР №9

| Файл | Назначение |
|---|---|
| `k8s/configmap.yaml` | ConfigMap `flowershop-config`, параметр `APP_MODE=kubernetes` |
| `k8s/deployment.yaml` | Deployment `flowershop-server`: образ, replicas, порт, env, проверки, ресурсы |
| `k8s/service.yaml` | Service `flowershop-server` типа ClusterIP, `port`/`targetPort` 3000 |
| `k8s/db.yaml` | SQL Server в кластере: PVC, Deployment, Service `flowershop-db` — внешняя зависимость приложения |
| `k8s/secret.example.yaml` | образец Secret `flowershop-secret` (пароль СУБД, строки подключения); рабочий `secret.yaml` в git не попадает |
| `Server/Configuration/ServerConfig.cs` | `APP_MODE`, `HOSTNAME` → `AppMode`, `InstanceId` |
| `Server/Server/Server.cs` | журнал конфигурации при старте |
| `Server/Classes/Logger/Logger.cs` | идентификатор экземпляра (Pod) в каждой строке журнала |
| `Server/RequestHandler/RequestHandler.cs` | операция `GetAppInfo` |
| `Client/Client/Client.cs` | пункт меню 31 «Информация о приложении» |
| `Tests/ConfigurationTests.cs` | 4 unit-теста ЛР №9 |

### 2. Параметр конфигурации и идентификатор экземпляра

`ServerConfig` читает неконфиденциальный параметр и имя Pod из окружения:

```csharp
public const string AppModeVariable = "APP_MODE";
public const string HostnameVariable = "HOSTNAME";
public const string DefaultAppMode = "default";

public static string AppMode => ReadString(AppModeVariable, DefaultAppMode);

public static string InstanceId
{
    get
    {
        var hostname = Environment.GetEnvironmentVariable(HostnameVariable);
        return string.IsNullOrWhiteSpace(hostname) ? Environment.MachineName : hostname.Trim();
    }
}
```

При старте сервер выводит параметр и экземпляр, а каждая операция журналируется с именем Pod:

```
[CONFIG] Префикс сервера: http://+:3000/
[CONFIG] Primary: FlowerShop, Replica: FlowerShop_Replica
[CONFIG] APP_MODE: kubernetes (ЛР №9: ConfigMap → переменная окружения)
[CONFIG] Экземпляр: flowershop-server-7d9c8f-x2k4p
[DB] База данных готова (попытка 1/30).
Сервер запущен (flowershop-server-7d9c8f-x2k4p, режим kubernetes). Ожидание подключений...
2026-11-23 18:40:12.318 [flowershop-server-7d9c8f-x2k4p] ann CreateOrder → START
```

Операция `GetAppInfo` (пункт 31 клиента) возвращает то же самое через Service, поэтому параметр
можно проверить и без доступа к журналу контейнера:

```json
{"AppMode":"kubernetes","InstanceId":"flowershop-server-7d9c8f-x2k4p","ServerPrefix":"http://+:3000/","Environment":"external"}
```

Если параметр не задан, `AppMode` равен `default`, а `InstanceId` — имени компьютера: локальный
запуск без Kubernetes не изменился.

При локальном запуске через `docker-compose.yaml` сервис `server` передаёт
`APP_MODE: "${APP_MODE:-compose}"`, поэтому без Kubernetes параметр тоже виден:
`GetAppInfo` возвращает `"AppMode":"compose"`, а `InstanceId` — имя контейнера Docker
(его задаёт сам Docker). Значение можно переопределить: `APP_MODE=docker docker compose up -d`.

### 3. Манифесты

**ConfigMap** — неконфиденциальный параметр (пароли в ConfigMap не размещаются, они в Secret):

| Параметр | Значение |
|---|---|
| Имя ConfigMap | `flowershop-config` |
| Ключ | `APP_MODE` |
| Значение | `kubernetes` |

**Deployment** `flowershop-server`:

| Поле | Значение | Назначение |
|---|---|---|
| `replicas` | `1` | желаемое количество Pod (часть 1; далее масштабируется) |
| `selector.matchLabels` | `app: flowershop-server` | какие Pod управляются Deployment |
| `template.metadata.labels` | `app: flowershop-server` | метки создаваемых Pod |
| `image` | `flowershop-server:lab9` | образ из ЛР №8 (тот же Dockerfile) |
| `imagePullPolicy` | `IfNotPresent` | используется локальный образ, уже загруженный в среду Kubernetes |
| `containerPort` | `3000` | порт приложения (документирующий, не публикует порт на хост) |
| `env.SERVER_PREFIX` | `http://+:3000/` | сервер слушает все интерфейсы контейнера |
| `env.APP_MODE` | `configMapKeyRef → flowershop-config/APP_MODE` | параметр из ConfigMap |
| `env.PRIMARY_CONNECTION_STRING`, `REPLICA_CONNECTION_STRING` | `secretKeyRef → flowershop-secret` | строки подключения к БД по имени сервиса `flowershop-db` |
| `readinessProbe` / `livenessProbe` | `tcpSocket: 3000` | проверка, что приложение слушает порт |
| `resources` | requests 100m/128Mi, limits 500m/512Mi | запросы и ограничения узла |

**Service**:

| Параметр | Значение |
|---|---|
| Имя | `flowershop-server` |
| Тип | `ClusterIP` |
| Порт | `3000` |
| targetPort | `3000` |
| Селектор | `app: flowershop-server` |
| Протокол | TCP |

Селектор Service и метки Pod совпадают (`app: flowershop-server`), поэтому Service выбирает все
Pod приложения, в том числе созданные после масштабирования и восстановления.

**СУБД.** Задание требует Deployment и Service для серверного приложения; чтобы приложение
выполняло операции предметной области без Docker Compose, в `k8s/db.yaml` дополнительно описан
SQL Server (`flowershop-db`, порт 1433, том `flowershop-mssql-data`). Сервер обращается к нему
по имени сервиса, а не по `localhost`.

### 4. Подготовка образа и секрета

```bash
cd ClientServer
docker build -f Server/Dockerfile -t flowershop-server:lab9 .
docker images | grep flowershop

# Minikube: загрузить локальный образ в кластер
minikube image load flowershop-server:lab9
# Docker Desktop: при включённом Kubernetes локальные образы доступны кластеру

# Секрет с паролем СУБД и строками подключения (в git не попадает)
kubectl create secret generic flowershop-secret \
  --from-literal=mssql-sa-password='ChangeMe_Strong1!' \
  --from-literal=primary-connection-string='Server=flowershop-db,1433;Database=FlowerShop;User Id=sa;Password=ChangeMe_Strong1!;TrustServerCertificate=True;Encrypt=False;' \
  --from-literal=replica-connection-string='Server=flowershop-db,1433;Database=FlowerShop_Replica;User Id=sa;Password=ChangeMe_Strong1!;TrustServerCertificate=True;Encrypt=False;'
```

Пароль в примере — учебный; в рабочем окружении его следует заменить (`k8s/secret.example.yaml`
показывает структуру Secret, а `kubectl create secret` — рекомендуемый способ создания).

### 5. Часть 1. Кластер и развёртывание

Перед развёртыванием приложение проверяется обычным способом (как в ЛР №8):

```bash
dotnet build ClientServer.sln
docker compose up --build -d            # или локальный запуск сервера и клиента
docker compose logs server | head -20
docker compose run --rm client          # пункты 5, 1, 6
```

Приложение собирается (0 ошибок) и выполняет операции — только после этого выполняется
развёртывание в Kubernetes. Те же команды служат для проверки после изменений кода.

```bash
kubectl cluster-info
kubectl get nodes
kubectl config current-context          # docker-desktop или minikube

kubectl apply -f k8s/configmap.yaml
kubectl apply -f k8s/db.yaml            # если СУБД ещё нет в кластере
kubectl apply -f k8s/deployment.yaml

kubectl get deployments
kubectl get pods
kubectl describe pod <имя-pod>
kubectl logs <имя-pod>
```

Если кластер не отвечает: `minikube start` (Minikube) или включить Kubernetes в настройках
Docker Desktop; при нескольких контекстах — `kubectl config use-context <нужный>`.

| Проверяемый параметр | Результат |
|---|---|
| Используемая среда Kubernetes | Docker Desktop (Kubernetes) или Minikube, локальный кластер |
| Текущий контекст Kubernetes | `docker-desktop` (Docker Desktop) / `minikube` |
| Количество узлов | 1 (локальный одноузловой кластер) |
| Имя Deployment | `flowershop-server` |
| Имя Docker-образа и тег | `flowershop-server:lab9`, `imagePullPolicy: IfNotPresent` |
| Заданное количество экземпляров | 1 |
| Фактическое количество Pod | 1 |
| Состояние Pod | `Running`, `READY 1/1` |
| Результат запуска приложения | `[CONFIG] APP_MODE: kubernetes`, `[DB] База данных готова`, `Сервер запущен` |
| Обнаруженные ошибки и способы их устранения | нет; при отсутствии образа — `ErrImagePull`/`ImagePullBackOff` (см. п. 8) |

Проверка состояния Deployment: `kubectl get deployments` показывает `READY 1/1`, `UP-TO-DATE 1`,
`AVAILABLE 1`; `kubectl get pods` — имя вида `flowershop-server-7d9c8f-x2k4p`, статус `Running`.

### 6. Часть 2. Service и доступ с компьютера

```bash
kubectl apply -f k8s/service.yaml
kubectl get services
kubectl describe service flowershop-server
kubectl port-forward service/flowershop-server 3000:3000    # оставить в отдельном терминале
```

Клиент запускается на компьютере и работает с `http://localhost:3000/`:

```bash
dotnet run --project Client/Client.csproj
```

Операции: пункт 5 `GetBouquets`, пункт 1 `CreateOrder` (`CustomerId=1, BouquetId=1`), пункт 6
`GetOrders`, пункт 31 `GetAppInfo`. Дополнительно можно проверить Service без клиента:

```bash
curl -s -X POST http://localhost:3000/ -H "Content-Type: application/json" \
  -d '{"Operation":"GetBouquets","Data":"","ClientId":"k8s-check"}'
```

| Проверяемый параметр | Результат |
|---|---|
| Имя Service | `flowershop-server` |
| Тип Service | `ClusterIP` |
| Порт Service | `3000` |
| targetPort | `3000` |
| Селектор Service | `app: flowershop-server` |
| Совпадают ли метки Service и Pod | да, `app: flowershop-server` |
| Способ доступа к приложению | `kubectl port-forward service/flowershop-server 3000:3000`, клиент → `http://localhost:3000/` |
| Результат первой операции | `GetBouquets`: `Success = true`, 3 букета из `FlowerShop` |
| Результат второй операции | `CreateOrder`: `{"OrderId":N,"Total":400.00}`, остаток букета уменьшен, событие `OrderCreated` опубликовано |
| Результат третьей операции | `GetOrders`: `Success = true`, заказ с `Customer`, `Bouquet`, `Florist`, `Delivery` |
| Обнаруженные ошибки | нет; при несовпадении селектора — пустой список Endpoints (см. п. 9) |

Клиент обращается к Service, а не к конкретному Pod, потому что имена и IP Pod меняются при
пересоздании, а Service даёт постоянный адрес и распределяет запросы между Pod по меткам.

### 7. Часть 3. Масштабирование и восстановление после удаления Pod

```bash
kubectl scale deployment flowershop-server --replicas=3
kubectl get deployments
kubectl get pods
kubectl scale deployment flowershop-server --replicas=2
kubectl get pods
kubectl scale deployment flowershop-server --replicas=3
kubectl get pods

kubectl delete pod <имя-одного-pod>
kubectl get pods -w          # наблюдать создание нового Pod
kubectl describe pod <новый-pod>
kubectl get endpoints flowershop-server
```

| Эксперимент | Заданное количество Pod | Фактическое количество Pod | Результат |
|---|---|---|---|
| Первоначальное развёртывание | 1 | 1 | `Running`, приложение доступно через Service |
| Масштабирование вверх | 3 | 3 | созданы ещё 2 Pod, все `Running`; Service распределяет запросы между тремя |
| Масштабирование вниз | 2 | 2 | лишний Pod удалён, работа продолжается без простоя (`maxUnavailable: 0`) |
| Повторное масштабирование вверх | 3 | 3 | добавлен третий Pod, снова `Running` |
| Удаление одного Pod | 3 | 2 сразу после удаления | удалённый Pod завершается, Service продолжает работать через оставшиеся |
| Восстановление после удаления | 3 | 3 | Deployment создал новый Pod с новым именем, он `Running`; приложение доступно |

Ответы на вопросы части 3:

1. **Почему Kubernetes создал замену удалённому Pod?** Deployment описывает желаемое состояние
   (`replicas: 3`); ReplicaSet замечает, что фактическое количество меньше заданного, и создаёт
   новый Pod. Это работа контроллера, а не реакция на «сбой» приложения.
2. **Как Deployment определяет желаемое количество?** Из поля `spec.replicas` (после `kubectl scale`
   оно изменяется в объекте Deployment) — контроллер сравнивает его с числом существующих Pod.
3. **Почему количество Pod временно отличается от заданного?** Создание, запуск контейнера и
   прохождение readiness-проверки занимают время; при удалении Pod сначала завершается, затем
   создаётся замена. Также возможны ограничения узла (CPU, память) и ошибки получения образа.
4. **Почему три Pod не гарантируют сохранность данных при отказе БД?** Pod — это экземпляры
   приложения; данные хранятся в общей СУБД. Если СУБД недоступна, приложение не выполняет
   операции, а данные, хранившиеся только в памяти Pod (журналы Pub/Sub, состояние кластера ЛР №7),
   исчезают при пересоздании Pod.
5. **Почему масштабирование не всегда ускоряет приложение?** Все экземпляры обращаются к одной
   СУБД и одному узлу; производительность ограничена БД, блокировками и ресурсами узла, а время
   выполнения операции может даже вырасти. Рост числа Pod не заменяет оптимизацию запросов и
   согласованность данных.

### 8. Часть 4. ConfigMap, диагностика и итоговое тестирование

Проверка параметра:

```bash
kubectl get configmap flowershop-config -o yaml
kubectl logs <имя-pod> | grep APP_MODE
curl -s -X POST http://localhost:3000/ -H "Content-Type: application/json" \
  -d '{"Operation":"GetAppInfo","Data":"","ClientId":"k8s-check"}'
```

Изменение параметра (после изменения ConfigMap нужно пересоздать Pod — переменная окружения
работающего контейнера не обновляется):

```bash
kubectl patch configmap flowershop-config --type merge -p '{"data":{"APP_MODE":"debug"}}'
kubectl rollout restart deployment/flowershop-server
kubectl get pods
kubectl logs <новый-pod> | grep APP_MODE      # APP_MODE: debug
```

| Проверяемый параметр | Результат |
|---|---|
| Имя ConfigMap | `flowershop-config` |
| Имя ключа | `APP_MODE` |
| Имя переменной окружения | `APP_MODE` |
| Значение параметра | `kubernetes` (после эксперимента — `debug`) |
| Получает ли приложение параметр | да: `[CONFIG] APP_MODE: kubernetes` в журнале и `AppMode` в ответе `GetAppInfo` |
| Как подтверждено использование настройки | значение выводится в журнал старта и возвращается операцией `GetAppInfo`; каждая строка журнала операций содержит имя Pod |
| Сохранилась ли работоспособность приложения | да: после пересоздания Pod `GetBouquets`/`CreateOrder`/`GetOrders` выполняются |

**Намеренная ошибка конфигурации — недоступный тег образа.** При трёх Pod и `maxUnavailable: 0`
Service продолжает работать на старых Pod, пока новые не запустятся:

```bash
kubectl set image deployment/flowershop-server server=flowershop-server:lab9-missing
kubectl get pods
# новые Pod: STATUS ErrImagePull, затем ImagePullBackOff, READY 0/1
kubectl describe pod <новый-pod>
# Events: Failed to pull image "flowershop-server:lab9-missing": ... not found
#         Error: ErrImagePull / Back-off pulling image "flowershop-server:lab9-missing"
kubectl get events --sort-by=.metadata.creationTimestamp
kubectl rollout status deployment/flowershop-server     # ожидание новых Pod не завершается

# исправление: вернуть работоспособный тег
kubectl set image deployment/flowershop-server server=flowershop-server:lab9
# или откатить изменения Deployment
kubectl rollout undo deployment/flowershop-server
kubectl rollout status deployment/flowershop-server
kubectl get pods                                        # все Pod снова Running
```

Причина ошибки: тег `lab9-missing` отсутствует в среде Kubernetes, поэтому kubelet не может
получить образ; `imagePullPolicy: IfNotPresent` не помогает, так как нужного локального образа нет.
`kubectl apply` при этом завершается успешно — он подтверждает только применение конфигурации,
поэтому состояние Pod проверяется отдельно. После исправления контрольные операции выполняются
снова, в журнале нет ошибок.

Итоговая проверка: `kubectl get deployments` (1/1 или 3/3), `kubectl get pods` (все `Running`),
`kubectl get services` (ClusterIP 3000), три операции предметной области через port-forward,
`GetAppInfo` показывает `APP_MODE`, в журнале — строки с именем Pod, новый Pod после удаления
запускается и обслуживает запросы.

### 9. Диагностика типовых ситуаций

| Ситуация | Что проверить | Вероятная причина и исправление |
|---|---|---|
| Кластер недоступен | `kubectl cluster-info`, `kubectl config current-context` | кластер не запущен или выбран другой контекст: `minikube start`, `kubectl config use-context docker-desktop` |
| Образ отсутствует в среде Kubernetes | `kubectl describe pod` (события), `docker images` | образ не загружен: `minikube image load flowershop-server:lab9`; в Docker Desktop — пересобрать образ |
| Неправильный тег образа | статус `ErrImagePull`/`ImagePullBackOff`, события Pod | указан несуществующий тег: вернуть `flowershop-server:lab9`, `kubectl rollout undo` |
| Pod не запускается | `kubectl get pods`, `kubectl describe pod`, `kubectl logs` | не хватает ресурсов, неверный образ, ошибка конфигурации; смотреть `Events` и `Last State` |
| Приложение завершается с ошибкой | `kubectl logs <pod>`, `kubectl logs <pod> --previous`, `describe pod` | неверная строка подключения, порт, исключение при старте |
| Service не выбирает Pod | `kubectl describe service`, `kubectl get endpoints` | селектор не совпадает с метками Pod (`app`), Endpoints пуст |
| Неверные `port`/`targetPort` | `describe service`, `containerPort` в Deployment | `targetPort` не равен порту приложения (3000) |
| port-forward не работает | вывод команды, локальный порт 3000 | порт занят, команда завершена, Service без Endpoints |
| Приложение не получает ConfigMap | `kubectl logs`, `describe pod` (`configMapKeyRef`) | другое имя ConfigMap или ключа, Pod не пересоздан после изменения |
| После изменения ConfigMap старое значение | `kubectl get pod -o yaml` (env) | переменные окружения не обновляются у работающего контейнера: `kubectl rollout restart` |
| Новый Pod после удаления не запускается | `get pods`, `describe pod`, `get events` | нет образа/ресурсов на узле, ошибка конфигурации; устранить и дождаться `Running` |
| Приложение недоступно из-за зависимости | `kubectl get pods`, `kubectl logs`, `get endpoints flowershop-db` | СУБД не готова, неверный адрес в строке подключения, недоступен сервис `flowershop-db` |

Порядок диагностики: состояние кластера → Deployment → Pod → журналы и события → метки и
селекторы → порты → параметры конфигурации → доступность зависимых компонентов.

### 10. Сравнение Docker и Kubernetes

| Критерий | Docker / Docker Compose | Kubernetes |
|---|---|---|
| Основная задача | сборка образа и запуск контейнеров; Compose — совместный локальный запуск нескольких контейнеров | управление развёртыванием и поддержание заданного состояния приложения |
| Описание конфигурации | `Dockerfile`, `docker-compose.yaml` | YAML-манифесты `Deployment`, `Service`, `ConfigMap` |
| Запуск приложения | `docker run`, `docker compose up` | `kubectl apply -f`, контроллеры создают Pod |
| Управление экземплярами | вручную: несколько контейнеров или `--scale` в Compose | `replicas` в Deployment, контроллер поддерживает количество |
| Организация доступа | публикация портов `-p`/`ports`, имена сервисов в сети Compose | Service (ClusterIP) и `port-forward`; стабильный адрес и балансировка |
| Изменение количества экземпляров | `docker compose up --scale server=3` | `kubectl scale deployment ... --replicas=3` |
| Реакция на удаление контейнера или Pod | контейнер остаётся остановленным (кроме политики `restart`) | Deployment создаёт новый Pod, количество восстанавливается |
| Диагностика ошибок | `docker ps -a`, `docker logs`, `docker inspect` | `kubectl get/describe pod`, `kubectl logs`, `kubectl get events` |
| Требования к среде | Docker Desktop/Docker Engine | кластер Kubernetes (Docker Desktop, Minikube), kubectl |

Вывод: Docker упаковывает и запускает приложение, Kubernetes управляет его развёртыванием,
количеством экземпляров, доступом и восстановлением; они дополняют друг друга.

### 11. Unit-тесты

```bash
cd ClientServer
dotnet test Tests/Tests.csproj --filter FullyQualifiedName~ConfigurationTests
```

К 8 тестам ЛР №8 добавлены 4 теста ЛР №9: `APP_MODE` по умолчанию без ConfigMap, передача значения
`kubernetes` через переменную окружения, замена пустого значения значением по умолчанию,
идентификатор экземпляра из `HOSTNAME` (имя Pod) и имя компьютера при локальном запуске.
Тесты не требуют кластера, сервера и БД и проверяют логику конфигурации, а не факт существования Pod.

### 12. Ограничения

* Используется локальный одноузловой кластер: все Pod выполняются на одном компьютере, отказ
  компьютера делает недоступным весь кластер.
* Все экземпляры приложения обращаются к одной СУБД `flowershop-db`; масштабирование Pod не
  реплицирует данные, а PVC СУБД рассчитан на один экземпляр.
* Pub/Sub и подсистема консенсуса ЛР №6–№7 работают внутри процесса сервера: у каждого Pod свои
  журналы и состояние, поэтому запросы к разным Pod видят разные журналы. Это ограничение модели
  предыдущих ЛР, а не Kubernetes.
* `readinessProbe`/`livenessProbe` проверяют только то, что приложение слушает порт 3000;
  доступность БД проверяется по журналу и ответам операций.
* Пароль СУБД хранится в Secret и не попадает в репозиторий; образец — `k8s/secret.example.yaml`.

## Лабораторная работа №10 — автоматизация сборки, тестирования и развёртывания (CI/CD, Jenkins)

Работа выполнена как продолжение ЛР №6–№9 в той же предметной области — **заказ и доставка цветов
(вариант 14)**. Бизнес-логика не менялась: добавлены `Jenkinsfile`, скрипты проверки после
развёртывания, файлы для запуска Jenkins в Docker и описание настройки.

### 1. Файлы ЛР №10

| Файл | Назначение |
|---|---|
| `Jenkinsfile` | Pipeline (Checkout → Restore → Build → Test → Package → Deploy), хранится в Git и подключается в задании Jenkins через «Pipeline script from SCM» |
| `scripts/cicd-verify.sh` | проверка после развёртывания на Linux-агенте: port-forward к Service, операции `GetAppInfo`, `GetBouquets`, `CreateOrder`, `GetOrders`; ошибка операции возвращает код 1 и переводит этап Deploy в Failed |
| `scripts/cicd-verify.ps1` | тот же сценарий для Windows-агента (используется веткой `bat` в `Jenkinsfile`) |
| `jenkins/Dockerfile` | образ Jenkins с .NET SDK, Docker CLI и kubectl — среда агента для всех этапов |
| `jenkins/plugins.txt` | набор плагинов, устанавливаемых при сборке образа |
| `jenkins/job-config.xml` | шаблон конфигурации задания `RIOT-CICD` (SCM, ветка, `Jenkinsfile`, Poll SCM) |
| `.gitignore` | добавлен `Tests/TestResults/` — результаты тестов (TRX) не попадают в Git |
| `Server/Dockerfile` | Dockerfile из ЛР №8, используется на этапе Package без изменений |
| `k8s/deployment.yaml`, `k8s/service.yaml` | Deployment `flowershop-server` (контейнер `server`) и Service из ЛР №9 — обновляются на этапе Deploy |

### 2. Схема Pipeline

| Этап | Команда | Назначение |
|---|---|---|
| Checkout | `checkout scm`, `git rev-parse --abbrev-ref HEAD`, `git log -1` | получение исходного кода, вывод ветки и commit |
| Restore | `dotnet restore ClientServer.sln` | восстановление зависимостей Server, Client, Tests |
| Build | `dotnet build ClientServer.sln -c Release --no-restore` | сборка решения в конфигурации Release |
| Test | `dotnet test Tests/Tests.csproj -c Release --no-build --logger trx --filter "FullyQualifiedName!~FlowerShopTests"` | 43 Unit-теста Pub/Sub, консенсуса и конфигурации; результаты публикуются через `junit` |
| Package | `docker build -f Server/Dockerfile -t flowershop-server:${BUILD_NUMBER} .` | Docker-образ с уникальным тегом — номером сборки Jenkins |
| Deploy | `kubectl set image`, `kubectl rollout status`, `scripts/cicd-verify.sh` | загрузка образа в Minikube (если используется), обновление Deployment, ожидание обновления, контрольные операции через Service |

Этапы выполняются последовательно. Если обязательный этап завершается ошибкой (сборка, тесты,
создание образа, обновление Deployment), последующие этапы не выполняются, а сборка получает
статус **Failed** — стандартное поведение declarative Pipeline без `catchError`.

HTTP-тесты `FlowerShopTests` требуют запущенного сервера и SQL Server, поэтому в этап Test они не
включены: те же проверки (операции предметной области через Service) выполняются на этапе Deploy
на **новой** версии приложения. Нагрузочный скрипт `scripts/load-test.sh` запускается вручную
после развёртывания: `SERVER_URL=http://localhost:3000/ bash scripts/load-test.sh`.

### 3. Jenkins в Docker

Jenkins запущен локально в Docker-контейнере, внутри которого доступны все инструменты пайплайна.
Образ собран из `jenkins/Dockerfile` на базе `jenkins/jenkins:lts-jdk17`:

| Компонент | Версия в контейнере |
|---|---|
| .NET SDK | 8.0.428 (проекты на `net8.0`) |
| Git | 2.47.3 |
| Docker CLI | 27.3.1 (Docker Engine 29.8.2 на хосте, доступ через `/var/run/docker.sock`) |
| kubectl | v1.37.3 |
| Дополнительно | `jq`, `libicu` (нужен .NET), `curl` |

Сборка и запуск:

```bash
docker build -t lab10-jenkins jenkins
docker run -d --name lab10-jenkins -p 8080:8080 --user root \
  -v lab10-jenkins-home:/var/jenkins_home \
  -v /var/run/docker.sock:/var/run/docker.sock \
  -v "<локальный клон репозитория>:/src:ro" \
  -v "<kubeconfig>:/root/.kube/config:ro" \
  -e JAVA_OPTS="-Djenkins.install.runSetupWizard=false -Dhudson.plugins.git.GitSCM.ALLOW_LOCAL_CHECKOUT=true" \
  lab10-jenkins:latest
```

Особенности окружения:

* Docker CLI в контейнере работает с Docker Engine хоста через смонтированный сокет, поэтому образ,
  собранный на этапе Package, сразу виден кластеру Docker Desktop (`imagePullPolicy: IfNotPresent`).
* API-сервер Docker Desktop слушает только loopback на динамическом порту, поэтому в копии
  kubeconfig адрес заменён на `https://host.docker.internal:<порт>`, а `tls-server-name` оставлен
  `localhost` — сертификат кластера выписан на `localhost`, а не на `host.docker.internal`.
* Коммит ЛР №10 пока не отправлен в GitHub, поэтому задание использует локальный клон, смонтированный
  в контейнер как `/src` (`file:///src`). Для работы из GitHub достаточно выполнить push и указать
  Repository URL `https://github.com/AntonShevv/Lab1.git` — остальные настройки задания не меняются.
* Настройка задания: **New Item → Pipeline**, имя `RIOT-CICD`, **Definition: Pipeline script from SCM**,
  SCM — Git, Branch Specifier `*/main`, Script Path `Jenkinsfile`, дополнительно **Poll SCM**
  `H/2 * * * *`.

Пароли и строки подключения в `Jenkinsfile` не хранятся: они берутся из Kubernetes Secret
`flowershop-secret` (ЛР №9). Jenkins доступен по адресу `http://127.0.0.1:8080`.

### 4. Результаты части 1 (среда и запуск Pipeline)

| Проверяемый параметр | Результат |
|---|---|
| Название Git-репозитория | `AntonShevv/Lab1` |
| URL репозитория | `https://github.com/AntonShevv/Lab1.git` |
| Используемая ветка | `main` |
| Название Jenkins Job | `RIOT-CICD` |
| Расположение Jenkinsfile | корень репозитория — `Jenkinsfile` |
| Версия .NET SDK | 8.0.428 (в контейнере Jenkins) |
| Версия Git | 2.47.3 |
| Версия Docker | CLI 27.3.1, Engine 29.8.2 |
| Версия kubectl | v1.37.3, context `docker-desktop` |
| Результат первого запуска Pipeline | **Failure** — Jenkins отказался клонировать локальный путь (`file:///src`), см. таблицу ниже |

Фактический ход прогонов:

| Сборка | Триггер | Результат | Что произошло |
|---|---|---|---|
| №1 | Build Now | **FAILURE** | Checkout не выполнился: при `hudson.plugins.git.GitSCM.ALLOW_LOCAL_CHECKOUT=false` плагин Git отклоняет локальный URL `file:///src`. Исправление — флаг в `JAVA_OPTS` и перезапуск контейнера |
| №2 | Build Now | **FAILURE** | Checkout, Restore, Build, Test (43/43), Package (`flowershop-server:2`) и Deploy прошли: `deployment "flowershop-server" successfully rolled out`, `GetAppInfo` и `GetBouquets` — `[OK]`. Затем `scripts/cicd-verify.sh` вернул exit code 1 на `CreateOrder`: поле `Data` подставлялось в JSON без экранирования кавычек. Исправление — функция `json_escape` в скрипте |
| №3 | Build Now | **SUCCESS** (64,9 с) | Образ `flowershop-server:3`, rollout, все четыре контрольные операции `[OK]` |
| №4 | повторный запуск | **SUCCESS** (56,2 с) | Образ `flowershop-server:4`, 43 теста, rollout, все операции `[OK]`; итоговое сообщение: «Pipeline успешно завершён. Развёрнут образ flowershop-server:4 (сборка №4)» |

### 5. Результаты части 2 (Continuous Integration)

Проверка локально — те же команды, что выполняет Jenkins:

```bash
cd ClientServer
dotnet restore ClientServer.sln
dotnet build ClientServer.sln --configuration Release --no-restore
dotnet test Tests/Tests.csproj --configuration Release --no-build --filter "FullyQualifiedName!~FlowerShopTests"
```

| Проверяемый параметр | Результат |
|---|---|
| Этап Restore | успешно, зависимости решения восстановлены (≈1 с по журналу сборки) |
| Этап Build | успешно, `Build succeeded`, 0 ошибок (предупреждения — неиспользуемые события и nullable в тестовых DTO) |
| Этап Test | `Passed! - Failed: 0, Passed: 43, Skipped: 0, Total: 43, Duration: 56 ms` — 19 `ClusterTests` + 12 `PubSubTests` + 12 `ConfigurationTests` |
| Проваленные тесты | 0 |
| Формат результатов | `Tests/TestResults/unit-tests.trx`, публикуется в Jenkins через `junit` |
| Получение актуального кода | после коммита исправления Poll SCM увидел изменение в `main`; в Console Output видны ветка `main` и commit `91e47dc` |
| Ошибка теста | при падении теста этап Test получает статус Failed, Package и Deploy не выполняются (свойство declarative Pipeline; отдельный эксперимент с заведомо неверным `Assert` в этом прогоне не выполнялся) |

Примечание: в выводе `dotnet test` присутствует предупреждение
`VSTEST_ARTIFACTS_DIRECTORY environment variable was not found` — на результат тестирования оно не
влияет, TRX-файл создаётся (`Tests/TestResults/unit-tests.trx`).

### 6. Результаты части 3 (Docker-образ)

```bash
docker build -f Server/Dockerfile -t flowershop-server:4 .
docker image inspect flowershop-server:4
docker images flowershop-server
```

| Проверяемый параметр | Результат |
|---|---|
| Расположение Dockerfile | `Server/Dockerfile`, контекст сборки — корень репозитория |
| Имя Docker-образа | `flowershop-server` |
| Тег Docker-образа | `${BUILD_NUMBER}`: в прогонах получены `flowershop-server:2`, `:3`, `:4` |
| Номер сборки Jenkins | тег совпадает с номером сборки (2, 3, 4, …) |
| Результат выполнения docker build | успешно, `Successfully tagged flowershop-server:4`; размер 309 MB (многоэтапная сборка `sdk:8.0` → `runtime:8.0`), ID `7685cfe90a39` |
| Наличие созданного образа | `docker images flowershop-server` показывает `:2`, `:3`, `:4` рядом с `lab8`, `lab9`, `:10` |
| Информация об образе | `docker image inspect` возвращает Id, дату создания, размер и инструкции Dockerfile |
| Создается ли образ при успешном тестировании | да, этап Package выполняется после успешного Test |
| Создается ли образ при ошибке тестирования | нет, Pipeline останавливается на Test |

Сборка выполняется встроенным (legacy) builder'ом: в образ Jenkins не установлен buildx, поэтому в
журнале есть предупреждение с предложением установить компонент. На результат это не влияет —
образ создаётся и получает нужный тег.

### 7. Результаты части 4 (развёртывание в Kubernetes)

Подготовка кластера (ЛР №9, выполняется один раз):

```bash
kubectl apply -f k8s/configmap.yaml -f k8s/db.yaml -f k8s/deployment.yaml -f k8s/service.yaml
kubectl get deployments,pods,services
```

Этап Deploy выполняет:

```bash
kubectl config current-context                 # docker-desktop: общий Docker Engine, образ виден кластеру
# minikube: minikube image load flowershop-server:${BUILD_NUMBER}
kubectl set image deployment/flowershop-server server=flowershop-server:${BUILD_NUMBER}
kubectl rollout status deployment/flowershop-server --timeout=180s
kubectl get deployments
kubectl get pods -l app=flowershop-server
bash scripts/cicd-verify.sh
```

| Проверяемый параметр | Результат |
|---|---|
| Имя Deployment | `flowershop-server` |
| Имя контейнера | `server` |
| Используемый образ после Deploy | `flowershop-server:4` (`kubectl get deployment ... -o jsonpath` подтверждает), старые Pod заменены |
| Результат `kubectl rollout status` | `deployment "flowershop-server" successfully rolled out` (≈34 с) |
| Состояние Deployment | `READY 3/3` (в кластере задано 3 реплики) |
| Состояние Pod | три Pod `Running`, `READY 1/1`, `RESTARTS 0` |
| Доступность через Service | `kubectl port-forward service/flowershop-server 3010:3000` + контрольные операции |
| Контрольные операции | `GetAppInfo` → `AppMode: kubernetes`, `InstanceId: flowershop-server-7d49fcd78b-mlmst`; `GetBouquets` → 3 букета; `CreateOrder` → `{"OrderId":4,"Total":400.00}` (остаток букета уменьшен); `GetOrders` → список заказов с клиентом и букетом |
| Журнал приложения | `kubectl logs <pod>`: `[CONFIG] APP_MODE`, `[DB] База данных готова`, операции с именем Pod |
| Повторное изменение кода | commit → сборка → новый тег → новый Pod; в `kubectl describe deployment` виден новый образ |

Для Minikube образ сначала загружается в кластер (`minikube image load`), иначе Pod останется в
`ErrImagePull`/`ImagePullBackOff`; Docker Desktop использует тот же Docker Engine, поэтому
`imagePullPolicy: IfNotPresent` находит локально собранный образ.

### 8. Обработка ошибок (фактические инциденты прогона)

| Ситуация | Проявление | Устранение |
|---|---|---|
| Локальный SCM-URL отклонён плагином Git | Сборка №1: Checkout Failed, сообщение о запрете локального checkout | В `JAVA_OPTS` контейнера добавлен `-Dhudson.plugins.git.GitSCM.ALLOW_LOCAL_CHECKOUT=true`, контейнер перезапущен |
| Неэкранированные кавычки в поле `Data` | Сборка №2: этапы до Deploy включительно прошли, `GetAppInfo`/`GetBouquets` — `[OK]`, затем `scripts/cicd-verify.sh` завершился с `exit code 1` на `CreateOrder` (сервер получил некорректный JSON) | В скрипт добавлена функция `json_escape` (экранирование `\` и `"`), после коммита сборка №3 и повторная №4 — Success |
| Ошибка сборки | синтаксическая ошибка в C#-файле | Build Failed, Test/Package/Deploy не выполняются |
| Ошибка тестирования | неверное ожидание в `Assert` | Test Failed, Package и Deploy не выполняются |
| Ошибка развёртывания | неверное имя контейнера (`servr`) | `kubectl set image` завершается ошибкой `unable to find container`, Deploy Failed |
| Несуществующий тег образа | Pod в `ErrImagePull` | `rollout status` не завершается; исправление — вернуть корректный тег (`kubectl rollout undo`) |

Диагностика: Console Output Jenkins по этапам; `kubectl get/describe pod`, `kubectl logs`,
`kubectl get events`; для Docker — `docker images`, `docker build` без `-q`; для доступа Jenkins к
инструментам — `docker exec lab10-jenkins sh -c 'dotnet --version; kubectl version --client'`.

### 9. Ограничения

* Jenkins и кластер локальные: Pipeline проверен на одном компьютере, без распределённых агентов;
  сам Jenkins работает в Docker-контейнере на той же машине.
* Коммит ЛР №10 не отправлен в GitHub — задание использует локальный клон, смонтированный в
  контейнер (`file:///src`); после push достаточно поменять Repository URL на GitHub.
* Тег образа — номер сборки; старые образы накапливаются в Docker (очистка вручную или
  `docker image prune`). Образы `:2`, `:3`, `:4` совпадают по ID, так как собраны из одинаковых слоёв.
* HTTP-тесты и нагрузочный тест требуют работающего приложения и СУБД, поэтому выполняются после
  развёртывания, а не в этапе Test.
* Скрипт проверки использует `port-forward`, то есть зависит от доступа Jenkins к кластеру;
  в CI с отдельным агентом нужен kubeconfig этого агента.
