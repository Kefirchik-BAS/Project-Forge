# ECS Specification

**Статус:** Draft 1.0  
**Основа:** TDD 1.2, ADR-0011.

## 1. Цель и решение

На первом этапе используется собственная ECS. Причина — необходимость согласовать идентичность сущностей, сериализацию, инспекторы, undo/redo и Native/Managed boundary. Сторонняя ECS может быть рассмотрена только после сравнительного benchmark и ADR.

## 2. Модель данных

- World: изолированный контейнер сущностей, компонентных storage и систем.
- Entity: индекс + generation + world ID.
- Component: типизированные данные без скрытого владения ресурсами.
- System: логика обработки query.
- Query: выборка по required/optional/excluded component sets.
- Command Buffer: структурные изменения, применяемые в безопасной точке.
- Archetype/Storage: внутренний механизм хранения; публичный API от него не зависит.

## 3. Entity identity

Entity ID не является указателем. Destroy увеличивает generation. Повторное использование индекса не делает старый ID валидным. Entity UUID используется для сериализации и cross-scene references; runtime handle — для быстрого доступа.

## 4. Component rules

- Компонент имеет стабильный type ID.
- Компонентная схема версионируется.
- Сериализуемые поля имеют явные правила.
- Ссылки на ресурсы хранят UUID, а не адрес в памяти.
- Компоненты не должны напрямую владеть backend objects.
- Ресурсы представлены handles/references через Resource Manager.

Начальные компоненты: Transform, Camera, SpriteRenderer, MeshRenderer, Rigidbody2D, Collider2D, Rigidbody3D, Collider3D, Animator, AudioSource, AudioListener, Light, Script, UIElement, NavigationAgent.

## 5. Storage

Начальный storage — archetype/chunk-oriented или sparse-set вариант, выбранный по benchmark прототипа. Архитектурный контракт не должен зависеть от выбора. Критерии выбора:
- простота сериализации;
- быстрый iteration;
- эффективное добавление/удаление;
- стабильность component handles;
- безопасный доступ редактора;
- понятная многопоточность.

До измерения запрещено заявлять, что один вариант заведомо быстрее для всех workloads.

## 6. System scheduling

- Systems объявляют read/write access к component types.
- Scheduler строит dependency graph.
- Конфликтующие системы не запускаются одновременно.
- Read-only systems могут параллелиться при отсутствии скрытых side effects.
- Системы имеют phase: PreUpdate, FixedUpdate, Update, PostUpdate, Animation, PhysicsSync, RenderPrep.
- Renderer/physics backend вызываются в своих фазах.

## 7. Structural changes

Entity/component create/destroy во время query iteration выполняется через command buffer. Команды применяются в barrier point. При ошибке команда не должна оставлять частично повреждённую storage structure.

## 8. Thread safety

Каждый component storage имеет access policy. Data race недопустим. В debug build scheduler проверяет конфликтные access declarations. Синхронизация не должна маскировать неправильные зависимости.

## 9. Serialization

Сериализуются:
- entity UUID;
- component type ID и schema version;
- значения полей;
- resource UUID references;
- hierarchy/parent links.

Не сериализуются:
- указатели;
- временные handles;
- allocator internals;
- GPU/physics backend objects.

## 10. Editor integration

Editor получает snapshot/commands через Engine Host. Inspector не держит native pointer. Изменение значения — команда с old/new values, чтобы поддерживать undo. Runtime state и saved scene state различаются явно.

## 11. Acceptance tests

- stale entity ID rejected;
- UUID сохраняется при save/load;
- unknown component fields round-trip;
- add/remove component во время system iteration безопасно;
- system scheduler выявляет read/write conflicts;
- parallel read-only query проходит race tests;
- editor undo восстанавливает component value;
- serialization не содержит native pointers.
