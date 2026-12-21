# Changelog

Все заметные изменения Project Forge фиксируются здесь. Формат ориентирован на Keep a Changelog; версии продукта пока не объявляются, поскольку реализация ещё не началась.

## [Unreleased] — 2026-12-21

### Documentation and architecture
- Расширен TDD 1.2 и добавлены спецификации Native ABI и IPC.
- Добавлены отдельные спецификации Platform, Resource Management, Animation, Serialization and Migration.
- Добавлена спецификация модульной системы, реестр модулей и матрица контрактов.
- Опубликован machine-readable registry для 21 модуля и JSON Schema его структуры.
- Зафиксированы in-process и IPC dependency modes, module lifecycle, ownership, failure isolation and versioning.
- Разделены Platform.Contracts и Platform.Host; Asset Pipeline использует Resource Manager по IPC; AI и Build cross-process edges помечены явно.
- Устранены потенциальные циклы Core/Platform и Asset Pipeline/Resource Management на уровне архитектурных контрактов.
- Добавлены контракты lifecycle, performance, errors, ownership and tests для модулей.
- Добавлены правила комментариев для каждой функции/метода, Definition of Done и ведения Work Log.
- Добавлен Project Status tracker и расширен Documentation Audit Report.
- Добавлены JSON Schema для project, scene, prefab, visual graph, IPC envelope и IPC errors.
- Добавлен Dependency Inventory и Owner Decisions Register.

### Validation performed
- Все JSON файлы репозитория разобраны как корректный JSON.
- Module registry: 21 уникальный module ID.
- Все внутренние module dependencies разрешаются.
- Dependency graph не содержит циклов.
- In-process/IPC modes заданы; некорректных cross-process in-process edges не обнаружено.
- Все уникальные specification paths, перечисленные в registry, существуют.
- Проверки выше — одноразовые статические проверки; полноценная JSON Schema Draft 2020-12 validation, CI, сборка и runtime tests ещё не запускались.

### Not changed
- Код движка не создавался.
- Третьесторонние библиотеки не скачивались и не интегрировались.
- Продуктовая лицензия и коммерческая модель остаются открытыми решениями владельца.
