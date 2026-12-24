# Input Specification

**Статус:** Draft 1.0

## 1. Назначение

Forge Input отделяет физические устройства и системные события от игровых действий. Игровая логика использует именованные actions/axes, а не напрямую клавиши конкретной клавиатуры.

Editor input и Game input — разные контексты. При активном viewport Editor явно передаёт фокус игровому окну; ввод не должен случайно одновременно управлять Editor и игрой.

## 2. Поддерживаемые устройства

Первый desktop vertical slice:
- keyboard;
- mouse;
- gamepad.

Touch и platform-specific sensors — последующие milestones. Неизвестные устройства не должны ломать Input System.

## 3. Input Action model

Action:
- stable action ID;
- display name;
- action type: Button, Axis1D, Axis2D;
- bindings;
- interaction settings;
- processor chain;
- context/group;
- optional deadzone.

Binding описывает device, control path, modifiers и composite mapping. User remapping сохраняется отдельно от исходного template, чтобы обновление шаблона не затирало настройки пользователя.

## 4. Contexts and priority

Примеры contexts: Gameplay, UI, Menu, Vehicle, Debug. Активные contexts имеют порядок приоритета. Один физический input может быть consumed более приоритетным context и не попадать в нижележащие contexts.

Context activation/deactivation является явной операцией и диагностируется при отладке.

## 5. Polling and events

Публичный API предоставляет:
- IsPressed / WasPressedThisFrame / WasReleasedThisFrame;
- GetAxis / GetVector2;
- typed input events;
- device connected/disconnected;
- current device/control display metadata.

Снимок input state обновляется в определённой фазе кадра. События имеют timestamp/sequence, чтобы порядок был воспроизводим в пределах одного процесса.

## 6. Focus and capture

- Editor window focus не равен Game viewport focus.
- Mouse capture/grab выполняется только по явному запросу.
- Потеря focus освобождает capture и сбрасывает stuck key/button state.
- При закрытии preview все игровые input contexts деактивируются.
- Editor shortcuts не перехватываются Game без явного режима.

## 7. Remapping UX

- пользователь может переназначить action;
- конфликтующие bindings показываются до сохранения;
- есть reset to template defaults;
- поддерживаются display labels с учётом раскладки клавиатуры;
- сохранённые настройки не зависят от языка интерфейса.

## 8. C# SDK

Начальные концепты: IInputService, InputActionMap, InputAction, InputDeviceInfo. Игровой код обращается к action ID/name, не к платформенному native handle. Сырые device APIs доступны только через расширенный SDK и явно помечаются platform-dependent.

## 9. Error handling

Неизвестный control path, отключённое устройство или конфликт binding возвращают diagnostic. Отсутствие gamepad не является ошибкой запуска игры.

## 10. Acceptance tests

- keyboard/mouse actions работают в sample game;
- gamepad подключается и отключается во время игры;
- remapping сохраняется после перезапуска;
- конфликт binding показывается пользователю;
- focus loss очищает stuck inputs;
- Editor shortcuts не попадают в игру без разрешения;
- input snapshot обновляется в документированной фазе.


## 11. Dependencies and lifecycle

Input depends on Platform device/window/focus events and Core event/command/time services. Gameplay Input does not depend on Avalonia Editor UI. Device states follow Discovered → Connected → Active → Suspended → Disconnected. Action maps are versioned project assets; runtime bindings are immutable snapshots during one input frame and remapping changes are committed at a safe boundary. Focus loss releases held actions according to an explicit policy and cannot leave stuck keys/buttons.

## 12. Performance and acceptance extension

Input sampling must have bounded per-frame cost and must not allocate per raw event in steady state. Track event queue depth, dropped/coalesced events, sampling latency and action evaluation time. Tests cover device hotplug, focus loss, remapping while active, duplicate events and event-queue overflow.
## 13. Scope and security boundary

In scope: input device abstraction, polling/snapshots, action maps, contexts, focus/capture, remapping and typed input events.

Out of scope: UI widget rendering, gameplay action implementation, operating-system global hotkeys without explicit capability and hidden background monitoring.

Security and privacy:
- Device input is untrusted data; values and event rates are bounded and validated.
- Input is delivered only to the focused/authorized application context unless the user explicitly enables a documented global-input capability.
- The runtime does not record or transmit raw input history by default.
- Focus loss/capture release is deterministic and cannot leave stuck actions.


## 14. Реализуемый вертикальный срез INPUT-01

Нативный target forge_input содержит DigitalInput — отдельный экземпляр цифрового
контекста игрового ввода, без доступа к ОС. Привязка использует стабильный ненулевой
числовой ID действия, нормализованный USB HID usage (клавиатура 1–255) или номер
кнопки мыши (1–8). На одну физическую кнопку допускается одно действие в контексте,
несколько кнопок одного действия комбинируются по OR. Конфигурация атомарна,
разрешена только вне фокуса и при пустой очереди.

Хост передаёт события фокуса и кнопок в FIFO и вызывает advance_frame в начале
кадра ввода. Снимок неизменен до следующего кадра, held/pressed/released отражают
все переходы, включая короткий тап между кадрами. Повторный down не создаёт
повторного pressed. Потеря фокуса освобождает все held и публикует released;
события вне фокуса игнорируются. Переполнение отбрасывает пакет, сбрасывает
фокус и действия; необходимо новое явное получение фокуса.

Пределы: 64 действия, 256 привязок, 256 событий на кадр. Очередь и снимки
фиксированного размера, без аллокаций при вводе; один поток-владелец. Диагностика:
глубина очереди, отброшенные события, кадры переполнения, последняя обработанная
последовательность. Сырые события не сохраняются после обработки и не передаются
наружу. Unit-тест проверяет края кадра, повтор, альтернативные привязки, фокус,
переполнение, ошибочные ID и изоляцию экземпляров.

Следующие этапы: адаптер focused game window, интеграция frame runner и Native ABI,
публичный C# SDK, оси, gamepad, приоритеты контекстов и сохраняемый remapping.
До этих этапов управление игрой с клавиатуры не заявляется.


## 15. INPUT-02 — связь с runtime World и ABI 1.4

Каждый ABI World владеет отдельным DigitalInput. ABI принимает нормализованные
привязки и события только от хоста; не читает глобальную клавиатуру/мышь.
UpdateWorld и StepWorld публикуют снимок непосредственно перед вызовом
frame runner (один раз на внешний кадр, независимо от числа fixed substeps).
Запрос флагов не меняет снимок; потеря фокуса очищает held на следующем кадре,
переполнение требует свежего focus gain после обработки. Вызовы сериализуются
общим mutex World, уничтожение World уничтожает его контекст.
Следующий шаг — focused preview adapter, затем управление объектом sample game
через action IDs и C# SDK. При паузе адаптер обязан продолжать обработку
потери фокуса на границе кадра либо очищать контекст до возобновления.


## 16. INPUT-03/04 — управление игроком и настройки клавиш сцены

В F5 игроком является назначенный активный объект сцены (либо выбранный объект,
если назначение отсутствует). Runtime Preview передаёт цифровые actions через
ABI 1.4 и меняет только копию Transform2D в игровом World по числу fixed steps.
Скорость сцены сохраняется отдельно; диагональ нормализуется, пауза и потеря
фокуса поддерживаются. Это прототип движения, не физический контроллер.

В настройках сцены `forge.input.move_keys` хранит четыре уникальные ASCII-буквы
в порядке вверх/влево/вниз/вправо (например IJKL). Отсутствие или невалидное
значение означает WASD; стрелки всегда остаются альтернативными привязками.
Настройка изменяется в инспекторе, сохраняется с текущей сценой и участвует
в undo/redo; сброс удаляет override. Активный runtime использует снимок на
момент F5, GPU diagnostics всегда использует WASD. Клавиши преобразуются в
реальные USB HID usage (A=4, Z=29, стрелки 0x4F–0x52), а не номера слотов.
Физическая клавиша не зависит от раскладки, логическая используется только
при отсутствии физического кода для букв. Нет глобального перехвата.
Это только scene-local настройка четырёх направлений; полноценная action map,
пользовательский профиль remapping, gamepad и C# SDK остаются в планах.
