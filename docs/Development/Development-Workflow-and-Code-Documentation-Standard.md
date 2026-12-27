# Development Workflow and Code Documentation Standard

**Версия:** Draft 1.0  
**Статус:** Обязательный процессный baseline для будущей реализации  
**Примечание:** документ описывает правила разработки; код ещё не создавался.

## 1. Основное правило

Каждое изменение должно оставлять проект в понятном состоянии: что изменено, зачем, как проверить, что завершено, что осталось, какие риски появились. Работа не считается законченной только потому, что код написан или компилируется.

## 2. Обязательное документирование функций

**Каждая функция и метод, написанные в рамках Project Forge, должны иметь комментарий-документацию.** Это относится к публичным, внутренним, приватным, статическим, асинхронным, callback и тестовым функциям. Для автоматически сгенерированного кода применяется исключение: документируется генератор/шаблон и публичный контракт результата.

Комментарий должен объяснять:
- назначение и ответственность функции;
- смысл параметров и допустимые значения;
- результат и его ownership/lifetime;
- ошибки, исключения и диагностические коды;
- side effects (файлы, состояние мира, GPU/аудио ресурсы, сеть/IPC);
- thread affinity и concurrency assumptions;
- cancellation/timeout semantics для async операций;
- ограничения или важные инварианты.

Не нужно дублировать очевидное тело функции строка за строкой. Комментарий должен отвечать на вопрос «зачем и какой контракт», а не пересказывать каждую инструкцию.

### 2.1 C# convention

Для всех методов использовать XML documentation comments (summary, param, returns, exception при необходимости). Для private/internal методов также писать summary; краткая форма допустима, если контракт простой.

Пример:

    /// <summary>
    /// Loads a scene into the target world and validates all referenced assets.
    /// </summary>
    /// <param name="world">World that will own the loaded entities.</param>
    /// <param name="sceneId">Stable asset identifier of the scene.</param>
    /// <returns>Load result with diagnostics; does not partially mutate the world on failure.</returns>
    /// <exception cref="ArgumentException">The scene identifier is invalid.</exception>
    public SceneLoadResult LoadScene(World world, AssetId sceneId);

### 2.2 C++ convention

Использовать Doxygen-compatible comments (brief, param, return, throws при необходимости). Все ABI functions и public headers документируются обязательно. Для private helper functions используется краткий brief и описание нетривиальных ограничений.

Пример:

    /// @brief Advances the simulation by one fixed step.
    /// @param world Valid world handle owned by this engine instance.
    /// @param delta_seconds Positive fixed timestep in seconds.
    /// @return Stable ForgeResult; invalid state is reported without throwing across the ABI.
    ForgeResult Forge_StepWorld(ForgeEngineHandle engine, ForgeWorldHandle world,
                                double delta_seconds);

## 3. Комментарии в теле кода

Inline comments обязательны, когда код содержит:
- нетривиальный алгоритм или оптимизацию;
- синхронизацию, lock-free code, atomics или memory ordering;
- ownership transfer и lifetime boundary;
- unsafe/native interop;
- ABI/IPC serialization;
- coordinate conversion;
- GPU resource barriers/lifetime;
- rollback, recovery или data migration;
- workaround внешней библиотеки.

Комментарий должен объяснять причину и инвариант. Устаревший комментарий считается дефектом.

## 4. Документация модулей

Перед реализацией модуля должны быть:
- Module Contract / паспорт;
- module specification;
- публичные API contracts;
- зависимости и ownership;
- lifecycle/error model;
- тест-план и acceptance criteria.

После изменения модуля обновляются:
- спецификация и API reference;
- ADR при изменении архитектурного решения;
- data schema/migration docs при изменении форматов;
- тесты и reference examples;
- user docs, если меняется UX;
- changelog/work log и status tracker.

## 5. Definition of Done

Изменение может быть отмечено Completed только если:
1. код проходит форматирование и статический анализ;
2. проект собирается в затронутых конфигурациях;
3. соответствующие unit/contract/integration tests проходят;
4. функции документированы по этому стандарту;
5. публичные контракты и схемы синхронизированы;
6. диагностика и ошибки понятны;
7. security/privacy implications проверены;
8. performance impact измерен, если затронут критический путь;
9. документация и CHANGELOG обновлены;
10. known issues и follow-up задачи зарегистрированы;
11. проверяемый commit/build/test result приложен к записи работы.

Если тест не был запущен или среда недоступна, это указывается явно; нельзя маркировать проверку Passed.

## 6. Work tracking

Для каждой задачи ведутся:
- ID;
- цель и scope;
- статус: Planned / Ready / In Progress / Blocked / Review / Verified / Done;
- владелец;
- зависимости;
- изменённые файлы;
- commit SHA;
- команды/тесты и фактический результат;
- риски и известные ограничения;
- следующий шаг.

Для каждой сессии обновляется Work Log: дата, выполненное, доказательства проверки, незавершённое и следующий шаг.

## 7. Git workflow

- Небольшие логические коммиты с понятными сообщениями на русском; заголовки PR и итоговых merge-коммитов также на русском.
- В GitHub Actions поддерживать русские отображаемые названия workflow, запусков и собственных шагов. Названия технологий (Windows, Linux, Box2D, Jolt, SDK и др.) не переводить искусственно; технические идентификаторы заданий, артефактов, путей и команд сохранять совместимыми. Автоматические системные сообщения GitHub и внешних Actions могут отображаться на английском.
- Не смешивать несвязанные изменения.
- Для рискованных архитектурных изменений — отдельная ветка и review.
- Перед merge: diff review, build, tests, docs check.
- Не переписывать историю и не удалять данные пользователя без явного согласования.
- Каждая значимая фаза должна иметь стабильную точку возврата.

## 8. Modular implementation workflow

1. Утвердить module contract.
2. Утвердить dependency edges и ownership.
3. Создать минимальный compilable skeleton только после согласования TDD.
4. Добавить contract tests до/вместе с реализацией.
5. Реализовать узкий vertical slice.
6. Пройти tests + diagnostics + performance smoke.
7. Обновить module status, API docs, work log.
8. Только затем подключать следующий модуль.

## 9. Release and status integrity

- Draft ≠ Approved.
- Implemented ≠ Verified.
- Build Passed ≠ Release Ready.
- Planned feature ≠ Available feature.
- Любой статус должен иметь проверяемое основание.
