# Visual Logic Specification

**Статус:** Draft 1.0

## 1. Цель

Visual Logic позволяет создавать игровое поведение без ручного написания C#. Графы сохраняются в проекте, валидируются и исполняются одинаково в preview и standalone runtime.

## 2. Graph model

Graph содержит:
- graph_id и schema_version;
- variables;
- functions;
- events;
- nodes;
- ports;
- connections;
- exposed parameters;
- debug metadata.

Node имеет node_type_id, node_version, position, properties и ports. Port имеет direction, data_type, cardinality и default_value. Connection ссылается на стабильные node/port IDs, не на экранные координаты.

## 3. Типовая система

Базовые типы: Bool, Int32, Int64, Float, Double, String, Vector2, Vector3, Color, EntityRef, AssetRef, ObjectRef и typed arrays.

- Неявные narrowing conversions запрещены.
- Безопасные widening conversions могут быть доступны с явной пометкой.
- Nullability проверяется.
- Generic/custom types регистрируются через SDK.
- Несовместимое соединение блокируется до запуска.

## 4. Категории узлов

Events, Flow Control, Conditions, Math, Variables, Functions, Entity/ECS, Input, Physics, Animation, Audio, UI, Timers, AI Tools (permission-gated), Custom.

## 5. Validation

Проверки:
- missing required input;
- type mismatch;
- missing node/port;
- invalid reference;
- unreachable nodes;
- cycles in execution flow;
- unsafe/infinite loops;
- duplicate IDs;
- unsupported node version;
- invalid event signature.

Data-flow cycles могут быть допустимы только при явном Delay/Frame boundary или bounded iteration node.

## 6. IR

Pipeline:
Graph Parser → Validator → Type Checker → IR Builder → IR Verifier → Runtime Module.

IR должен быть versioned, backend-neutral и сериализуемым для кэша. Он не содержит ссылок на editor UI objects.

## 7. Runtime semantics

- Event graph запускается от событий.
- Execution flow имеет явные лимиты шагов на один tick.
- Data nodes вычисляются по dependency graph.
- Delay/Timer nodes хранят state в world-owned runtime storage.
- Cancellation и world unload очищают graph state.
- Ошибка узла формирует diagnostic с graph/node/entity IDs.

## 8. Debugger

- breakpoints;
- step node;
- step over function;
- current execution path;
- variable watch;
- node value preview;
- execution history с ограниченным buffer.

## 9. Persistence and migration

Graph хранится в JSON с ключами snake_case и валидируется по `schemas/forgeGraph.schema.json`. Node definitions имеют version. Миграция неизвестного node type не удаляет его: узел сохраняется как MissingNode с исходными данными и диагностикой.

## 10. Acceptance

- create/connect/save/load graph;
- type mismatch blocked;
- invalid cycle reported;
- graph executes in editor preview and standalone with same semantics;
- breakpoint pauses correct graph instance;
- missing custom node preserves source data;
- execution budget prevents infinite graph from hanging runtime.


## 11. Ownership and lifecycle

The editor graph document is owned by the project/serialization layer. Compiled IR is an immutable build artifact owned by the Visual Logic compiler/cache. Runtime graph instances own execution state, variable storage and event subscriptions. The debugger observes runtime snapshots and must not mutate compiler-owned IR.

Graph lifecycle: Draft → Validating → Valid → Compiling → Compiled → Instantiated → Running/Paused → Disposed. Any graph edit invalidates dependent compiled artifacts by content hash. Failed compilation preserves the last valid compiled artifact but marks it stale.

## 12. Performance constraints

- Incremental validation recompiles only affected graph regions where dependency analysis permits.
- Runtime execution has instruction/time budgets and cancellation safeguards.
- Graph loops have explicit cycle semantics; unbounded execution is prohibited without a budget.
- Debug snapshots are bounded and sampled.
- Track node count, edge count, validation time, compile time, execution time and memory.

## 13. Testing and acceptance extension

Add positive/negative fixtures for type checking, missing ports, invalid references, cycles, migration and deterministic IR. Runtime tests cover instruction budgets, cancellation, event ordering, debugger pause/resume and preservation of the last valid compiled artifact.

## 11. Ownership and lifecycle

The editor graph document is owned by the project/serialization layer. Compiled IR is an immutable build artifact owned by the Visual Logic compiler/cache. Runtime graph instances own execution state, variable storage and event subscriptions. The debugger observes runtime snapshots and must not mutate compiler-owned IR.

Graph lifecycle: Draft → Validating → Valid → Compiling → Compiled → Instantiated → Running/Paused → Disposed. Any graph edit invalidates dependent compiled artifacts by content hash. Failed compilation preserves the last valid compiled artifact but marks it stale.

## 12. Performance constraints

- Incremental validation recompiles only affected graph regions where dependency analysis permits.
- Runtime execution has instruction/time budgets and cancellation safeguards.
- Graph loops have explicit cycle semantics; unbounded execution is prohibited without a budget.
- Debug snapshots are bounded and sampled.
- Track node count, edge count, validation time, compile time, execution time and memory.

## 13. Testing and acceptance extension

Add positive/negative fixtures for type checking, missing ports, invalid references, cycles, migration and deterministic IR. Runtime tests cover instruction budgets, cancellation, event ordering, debugger pause/resume and preservation of the last valid compiled artifact.
