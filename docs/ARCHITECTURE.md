# Architecture

```mermaid
flowchart LR
  subgraph cloud [Tawlah Cloud]
    API[Connector API]
    Pusher[Pusher]
  end
  subgraph pc [Restaurant PC]
    Service[TIC.WindowsService]
    Tray[TIC.Tray]
    Queue[SQLite Queue]
    Discovery[Schema Discovery]
    Driver[Speedo Driver]
  end
  subgraph pos [Speedo SQL Server]
    DB[(Database)]
  end
  API --> Service
  Pusher --> Service
  Tray -->|Named Pipe IPC| Service
  Service --> Queue
  Queue --> Driver
  Driver --> Discovery
  Discovery --> DB
  Driver --> DB
```

## Clean Architecture layers

| Project | Responsibility |
|---------|----------------|
| `TIC.Core` | Domain models, interfaces (`IDriver`, `IQueueStore`, …) |
| `TIC.Application` | Order sync orchestration, simulation |
| `TIC.Infrastructure` | SQL discovery, API client, queue, IPC, health |
| `TIC.Drivers` | Driver registry |
| `TIC.Speedo` | Speedo-specific SQL execution (SP-first) |
| `TIC.Shared` | IPC DTOs, constants |
| `TIC.WindowsService` | Worker host |
| `TIC.Tray` | WPF operator UI |

## Order flow

1. Pusher or polling receives order from Tawlah Connector API
2. Order deduplicated and persisted in SQLite queue
3. Mapping engine resolves Tawlah items → Speedo entities
4. Speedo driver executes discovered stored procedure or safe transactional SQL
5. Connector acknowledges `pos_created` with `pos_reference` to Tawlah API

## Extensibility

New POS systems implement `IDriver` in a separate project (e.g. `TIC.AlBayan`) and register via `AddTicDriver<T>()`. No changes to `TIC.Core` required.
