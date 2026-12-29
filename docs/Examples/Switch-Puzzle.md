# Пульт, лампа и выход / Switch, indicator and exit

Создайте сцену с назначенным 2D игроком, двумя отдельными пассивными триггерами
(пульт и выход), свободным декоративным спрайтом без коллайдера и, при желании,
кнопкой HUD. Откройте визуальный граф → «Заготовки» → «Пульт, лампа и выход».
Выберите точные объекты, общий ключ, свободную клавишу и/или кнопку HUD, сообщения
и результат: победа или переход в конкретную существующую сцену. В preview есть
все UUID, включая выбранную кнопку и целевую сцену. Создание — одна отменяемая
операция; существующие события не заменяются. Известный писатель выбранного
ключа в текущей сцене запрещён; чтецы HUD допустимы. Внешний C# и записи других
сцен не анализируются автоматически.

Пульт работает только в своей зоне: состояние 0 переключается в 1, любое
ненулевое — в 0. Лампа обновляется при Start и каждые 15 игровых тиков по
условию `>=1`. При выключенном пульте на выходе появляется подсказка и
фактическое состояние; включите его и зайдите на выход снова. Если выбран
переход, ресурс не тратится. Сохранение на обычной контрольной точке переносит
общий ключ; после загрузки лампа сразу соответствует сохранённому значению.
Схема графа и сохранений не меняется: используются уже редактируемые
SharedSwitch, StateIndicator и ObjectiveGate.

## English

Create an assigned 2D player, separate unused passive console and exit zones,
a free nonphysical sprite, and optionally an unbound HUD button. Open the graph
recipe **Switch, indicator and exit**. Choose the exact resources, named state,
unused input, messages, and victory or a specific existing destination. The
preview identifies the resources by UUID; insertion is one Undo.

The console toggles shared state only in proximity. The indicator refreshes
at Start and every 15 game ticks. The gate requires state at least one, or
reports the missing requirement. Checkpoints retain existing session values;
no new runtime, file format or save migration is needed. Known local writers
are rejected; arbitrary C# and other scenes' writers are not inferred.

## Повторная настройка / Re-editing

«Изменить пульт и выход» в дополнительной панели графа доступно для точной
созданной связки. Можно изменить свободную клавишу и/или существующую кнопку HUD
(прежний режим ввода сохраняется), сообщения включения/выключения, отказа и
успеха. Пульт, лампа, выход, общий ключ, порог 1 и сцена назначения остаются
прежними. Сохранённое состояние не пересчитывается, операция занимает один Undo.
Пользовательские дополнительные writers/условия или изменённая структура
отключают мастер, а не исправляются молча.

**Edit switch puzzle** changes unused inputs in the existing mode and feedback
in one Undo. The binary state, threshold, exact object/scene identities and old
saves are unchanged; custom competing writers or predicates are not overwritten.

## Режим на время / Timed mode

В том же мастере выберите «На время», если выход должен быть доступен лишь в
течение 1–300 секунд после запуска. Он создаёт существующие редактируемые
TimedActivation, StateIndicator и ObjectiveGate одной отменой; повторное
нажатие не продлевает активный отсчёт. После истечения можно вернуться к пульту
и начать снова. Значение общего ключа — оставшиеся целые секунды; при желании
привяжите к нему отдельный счётчик HUD. При загрузке контрольной точки сохраняются
целые секунды, дробная часть начинается заново. Длительность и сообщения
существующего таймера изменяются обычным редактором таймера; режим 0/1 прежних
пультов не меняется. Готовая «Эстафета на время» использует ту же композицию.

Choose **Timed** in the same wizard for an exit available for 1–300 seconds
after activation. It composes the existing timer, indicator and gate in one
Undo. Repeated input does not extend an active timer; retry after expiry.
Bind HUD text to the seconds key to show remaining time. Checkpoints retain
whole seconds, and the usual countdown editor can reconfigure new activations.
The built-in Timed Relay uses this same composition.

В готовой точной временной связке обычный редактор таймера также показывает
связанные свободные вводы прежнего режима и сообщения выхода. Измените длительность,
ввод и подсказки одной отменой; ключ, порог 1, лампа, выход и сохранённые секунды
не меняются. Для нового запуска действует новая длительность.

The regular timer editor also edits the exact linked timed puzzle's existing
input mode and exit feedback in one Undo. The new duration applies to future
activations; a saved countdown is not recalculated.
