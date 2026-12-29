# 2D · Эстафета на время

В каталоге «Игровые системы и логика 2D» выберите готовый шаблон и создайте отдельный проект.
F5: подойдите вправо к золотому пульту, нажмите E или кнопку «Старт». Шесть секунд идут по игровым тикам.
Пройдите контрольную точку, поверните вверх к верхнему проходу, затем вправо к зелёному финишу.
Маленький индикатор у финиша виден только при активном таймере. HUD показывает оставшиеся секунды и текущую цель.
Если время истекло, игра не заканчивается; вернитесь тем же путём и снова запустите таймер. Повторный ввод не продлевает его.

В самостоятельной игре контрольная точка записывает оставшиеся целые секунды; после перезапуска можно
загрузить автослот через Esc. Дробная часть секунды начинается заново. Пауза останавливает время.

Все действия используют существующие визуальные графы: «Активация · таймер», цель по общему счётчику
с порогом 1, индикатор видимости и HUD миссии. Можно изменить длительность, маршрут и тексты в редакторе;
специальный код/новый runtime не нужен.

## English

Choose **2D · Timed relay**, approach the gold console and start a six-second countdown. Pass the save
point, turn up through the upper passage, then right to the green finish before expiry. Failure is
nonterminal: return and restart. The HUD and indicator show readiness. Standalone checkpoint saves
retain whole seconds and restore the route; pausing stops time. All logic uses editable graph recipes.

## Настройка готовой миссии / Editing the existing mission

В графе готовой эстафеты откройте «Изменить HUD миссии». Мастер распознаёт
три обычные подписи и единственную точную финальную надпись непосредственно
перед победой. Можно изменить начальную, активную и финальную надписи одной
отменой, не меняя общий ключ, UUID, порог реального финиша или сохранённые секунды.
Длительность следующего запуска настраивается отдельно через редактор таймера.
Фактические оставшиеся секунды видны в HUD; старые сохранения не пересчитываются.

In the ready-made relay graph, **Edit mission HUD** supports the exact final
caption immediately before victory, alongside the usual three captions. Edit
them together in one Undo without changing identities, the actual finish condition
or saved countdown. The timer editor separately controls the next activation duration.
