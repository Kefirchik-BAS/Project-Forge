# Audio Specification

**Статус:** Draft 1.0  
**Основа:** TDD 1.2, ADR-0015 (backend abstraction).

## 1. Назначение и границы

Forge Audio предоставляет единый runtime API для воспроизведения звука в 2D/3D играх. Первый backend — miniaudio. Публичный SDK и игровые проекты не зависят от типов miniaudio.

Audio Runtime работает в Engine Host. Импорт, waveform preview и редактирование настроек выполняются инструментами Editor, но аудиоустройство и mixer не принадлежат процессу Editor.

## 2. Состав

- Audio Device Manager — выбор, открытие, закрытие и hot-plug устройств.
- Audio Engine — render/mix graph и clock.
- Audio Source — воспроизводимый экземпляр.
- Audio Clip — импортированный звуковой ресурс.
- Audio Listener — точка прослушивания.
- Audio Mixer — buses, routing, volume и effects.
- Streaming Service — потоковая подача больших файлов.
- Audio Events — события завершения, ошибки и смены состояния.
- Diagnostics — устройство, underruns, voice count, CPU и latency metrics.

## 3. Backend policy

- miniaudio — первый backend.
- Точная версия/commit и license notice фиксируются в dependency lock после проверки.
- Все вызовы backend скрыты внутри Forge Audio Backend.
- Не использовать backend-specific handles в публичном SDK.
- Backend можно заменить без изменения игрового API.

## 4. Audio data model

AudioClip metadata:
- asset UUID;
- duration;
- sample rate;
- channel count;
- source encoding;
- import settings;
- streaming recommendation;
- loudness/peak metadata when available.

AudioSource settings:
- clip reference;
- volume;
- pitch;
- looping;
- playback state;
- priority;
- bus routing;
- spatial mode;
- attenuation parameters.

AudioListener settings:
- active state;
- transform;
- listener priority.

## 5. Mixer

Базовая иерархия buses:
- Master;
- Music;
- SFX;
- UI;
- Voice.

Пользователь может добавлять buses и задавать parent routing. Bus поддерживает gain, mute, solo (editor/debug), effect chain и snapshot automation в последующих этапах.

Изменение mixer graph валидируется на циклическую маршрутизацию. Невалидный граф не применяется.

## 6. 2D и 3D audio

2D:
- pan;
- volume;
- pitch;
- attenuation by distance/viewport only when configured.

3D:
- position and velocity;
- listener-relative attenuation;
- configurable distance model;
- optional cone/directivity;
- doppler as opt-in effect.

2D и 3D modes являются явными. Renderer camera не становится автоматически Audio Listener без настройки.

## 7. Threading and callback rules

Audio callback:
- не выполняет file I/O;
- не декодирует compressed files;
- не ждёт mutex/condition variable с потенциальной блокировкой;
- не выделяет память непредсказуемого размера;
- не вызывает Editor/managed UI;
- не выполняет произвольный user script.

Подготовка буферов и декодирование выполняются заранее или асинхронно. Передача команд в audio thread использует bounded lock-free или коротко блокируемую очередь с доказанным worst-case поведением. Переполнение очереди диагностируется.

## 8. Streaming and memory

Короткие clips могут быть декодированы в память. Длинные музыкальные/окружные записи могут стримиться. Решение задаётся import settings и может быть переопределено AudioSource.

- ограниченный decode buffer;
- prefetch;
- cancellation;
- graceful end-of-stream;
- ресурс освобождается только после завершения audio-thread usage.

## 9. Device loss and silent mode

Если устройство отключено:
1. сохранить logical playback state;
2. освободить backend device resources безопасно;
3. выдать diagnostic;
4. перейти в silent mode;
5. повторить обнаружение/инициализацию согласно policy.

Игра продолжает simulation без аудиоустройства. Ошибка backend не должна завершать Engine Host.

## 10. C# SDK surface

Начальные концепты: IAudioService, IAudioClip, IAudioSource, IAudioListener, IAudioMixer, IAudioBus. Все объекты имеют явный lifetime и безопасные handles. API поддерживает Play, Pause, Stop, Seek (если clip/stream поддерживает), Volume, Pitch и Loop.

## 11. Acceptance tests

- открыть/закрыть устройство;
- воспроизвести WAV и OGG импортированные clips;
- проверить loop, pause, stop и volume;
- проверить bus routing;
- проверить 2D pan и 3D attenuation;
- отключить устройство во время playback и продолжить в silent mode;
- подтвердить отсутствие file I/O и user callbacks в audio callback;
- проверить cancellation и освобождение streaming buffers;
- собрать sample без наличия Editor.

## 12. Audio module lifecycle

Audio states: Uninitialized → DeviceDiscovery → Ready/SilentMode → Running → Quiescing → Stopped. Device loss transitions to SilentMode or a recoverable device-reinitialization state; it must not crash the game loop. Shutdown stops new commands, drains/terminates callback work safely, releases voices and streams, then closes the backend. Audio callbacks never call Editor UI or blocking filesystem APIs.

## 13. Performance constraints

Audio processing uses a bounded real-time callback path. No blocking locks, disk I/O, network I/O or unbounded allocation is allowed inside the audio callback. Streaming decode and file access occur on worker threads; callback consumes bounded prepared buffers. Track callback duration, underruns, active voices, stream queue depth, mixer CPU and memory. Device and sample-rate changes are measured separately.

Acceptance extension: stress voice counts, stream underrun recovery, device unplug/reconnect, callback shutdown races and memory pressure.
## 14. Security boundary

- Audio source files are decoded/imported by Asset Worker; Engine Host consumes validated runtime audio artifacts.
- Sample rate, channel count, duration, decoded size, concurrent voices and streaming buffers are bounded.
- Audio events cannot execute arbitrary code or launch external processes.
- Device errors and malformed assets produce diagnostics and safe silence/fallback behavior.


## 15. Error and recovery model

Stable audio diagnostic categories include device unavailable, device lost, unsupported format, decode failed, stream underrun, voice limit reached, buffer allocation failed, callback overrun and shutdown timeout. Device loss transitions to Silent/Recovering and must not block simulation; reconnect attempts are bounded and observable. Malformed or oversized assets are rejected before playback. Callback failures never unwind into the game loop; the affected voice/stream is stopped safely and a diagnostic is emitted.
## AUD-01: импорт

Реализован независимый managed-валидатор RIFF/WAVE PCM16: 1–2 канала, 8–192 кГц, до 64 МиБ, 600 секунд и 256 chunks. Значения fmt, размер RIFF и границы данных проверяются; сжатые форматы и расширенный fmt пока не поддерживаются. Каталог Assets/Audio плоский, до 1024 файлов/512 МиБ при импорте. Импорт выбранного пользователем файла через staging не заменяет другие файлы. Шаблон копирует проверенные ресурсы; редактор показывает метаданные без открытия устройства. Backend, gameplay, микшер, streaming и пространственный звук остаются отдельными этапами.

## AUD-02: native backend

Отдельная CMake-сборка engine/native/audio; C ABI version 1 и непрозрачный контекст, до 16 голосов и 64 МиБ PCM16. Play/Pause/Stop/Loop/Volume/State и безопасное освобождение. Устройство открывается только по явной инициализации; при отсутствии устройства используется silent mode, допускающий ограниченный шаг со сбросом выходного буфера. Входные данные копируются; никакой загрузки/генерации ресурсов в callback. Параллельные вызовы C ABI не допускаются. Горячая смена устройств и полноценный mixer впереди.

## AUD-03: предпрослушивание

Управляющий C# адаптер SafeHandle загружает только явно присутствующий app-local forge_audio. Каталог открывает устройство по кнопке Play, читает точный PCM ресурс вне UI-потока, останавливает/приостанавливает и освобождает контекст при смене ресурса или закрытии. Отсутствие backend/устройства отображается сообщением. Отдельный Windows пакет с лицензией; игровой экспорт пока без backend и без автоматического звука.


## AUD-04: игровой звук из графа

Узлы «Воспроизвести звук» и «Остановить звук» работают с выбранными локальными Assets/Audio/*.wav. Play задаёт громкость 0–100 и каждый раз начинает клип сначала; Stop останавливает и сбрасывает курсор. На сцену выделяется один голос на уникальный ресурс, до 16 голосов и 64 МиБ PCM; исходники проверяются до запуска, загружаются до Start, и успешно завершённые события публикуют только типизированные команды. Пауза приостанавливает только активные голоса, F6 не выводит звук до возобновления; переход/перезапуск/закрытие освобождают весь контекст. Неисправный или отсутствующий backend оставляет симуляцию без звука. Экспорт переносит только явно упомянутые проверенные WAV (до 512 МиБ каталога) и опциональный app-local backend с лицензией в экспериментальной сборке. Экспериментальный пакет совместно включает Box2D и оба соответствующих примера, обычная сборка остаётся бесшумной. Streaming, перекрывающиеся экземпляры одного клипа, микшер, пространственный звук и восстановление устройства впереди.


## AUD-05: повторы и громкость

Play поддерживает необязательный Boolean loop (по умолчанию false для существующих графов), явный запуск всегда сбрасывает предыдущий режим и курсор. Узел forge.audio.set_volume задаёт громкость 0–100 выбранного WAV без повторного запуска, перемотки или изменения режима повтора. Оба свойства редактируются в инспекторе графа. Stop и переход сцены прекращают повтор; пауза сохраняет позицию. В C# silent-тесте повтор переживает длину ресурса, изменение громкости не меняет курсор/состояние, следующий one-shot завершает воспроизведение. Генерация/загрузка звука отсутствует.
