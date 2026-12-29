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
