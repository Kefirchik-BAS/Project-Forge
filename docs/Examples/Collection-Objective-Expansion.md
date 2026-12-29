# Расширение цели «Сбор и финиш» / Expanding a collection objective

После создания обычной группы сбора и финиша добавьте в сцену свободные спрайты
с пассивными совместимыми триггерами. В графе откройте «Изменить цель по счётчику».
Для точно распознанной конечной группы доступны дополнительные предметы,
общая выдача и сообщения, порог финиша и уже связанный HUD. Прежние предметы
не удаляются и сохраняют UUID и флаги; у каждого нового предмета свой флаг.
Изменение целиком занимает один Undo.

Старый запас не пересчитывается. Для сохранений текущей исходной редакции
без других писателей порог ограничен меньшей старой/новой выдачей прежних
предметов плюс новой выдачей добавленных. Более ранние редакции и нестандартные
графы требуют отдельной проверки. Изменённый или удалённый предмет, занятый
триггер, несовместимые слои и чужие писатели не подключаются автоматически.
Обычный редактор отдельной цели без распознанной группы остаётся доступен.

In the existing objective editor, expand an exact finite generated pickup group
with unused compatible sprite triggers; edit yield, threshold, messages and the
existing HUD in one Undo. Original identities and saved stock remain intact.
The conservative threshold accounts for old and new yields in the current
revision. Older revisions and custom graphs need separate review.
