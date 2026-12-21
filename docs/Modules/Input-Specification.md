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

## 11. Dependencies and lifecycle

Input depends on Platform device/window/focus events and Core event/command/time services. Gameplay Input does not depend on Avalonia Editor UI. Device states follow Discovered → Connected → Active → Suspended → Disconnected. Action maps are versioned project assets; runtime bindings are immutable snapshots during one input frame and remapping changes are committed at a safe boundary. Focus loss releases held actions according to an explicit policy and cannot leave stuck keys/buttons.

## 12. Performance and acceptance extension

Input sampling must have bounded per-frame cost and must not allocate per raw event in steady state. Track event queue depth, dropped/coalesced events, sampling latency and action evaluation time. Tests cover device hotplug, focus loss, remapping while active, duplicate events and event-queue overflow.
