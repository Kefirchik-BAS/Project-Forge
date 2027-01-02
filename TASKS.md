# Project Forge · очередь задач

[Правила](AGENTS.md) · [Передача](PROGRESS.md) · [План](ROADMAP.md)

## Ближайший цикл 2D

[Ориентир для всех окон](docs/dots-2d.md#целевой-опыт-автора-игры) — от выбранного объекта до результата без повторного ввода и ручной передачи данных между системами.

Доводим уже доступные действия до понятного результата без инструкций. Расширение набора функций и примеров приостановлено. Прежняя задача COMBAT-01 снята с исполнения. [Границы и приёмка](docs/dots-2d.md). Перед стартом проверь [ветки](https://github.com/Kefirchik-BAS/Project-Forge/branches) и [PR](https://github.com/Kefirchik-BAS/Project-Forge/pulls) по действию и окну, включая задачи с другим названием.

| ID | Статус | Зависит от | Задача и критерий готовности |
|---|---|---|---|
| STUDIO-10 | На проверке · dot/STUDIO-10 | STUDIO-09 | [Выбор объекта и визуальных параметров при вставке](docs/handoffs/STUDIO-10.md) |
| STUDIO-09 | Готово · [#884](https://github.com/Kefirchik-BAS/Project-Forge/pull/884) | STUDIO-08 | [Настройка шага при добавлении](docs/handoffs/STUDIO-09.md) |
| STUDIO-08 | Готово · [#883](https://github.com/Kefirchik-BAS/Project-Forge/pull/883) | STUDIO-07 | [Поиск по смыслу команды и путь до вставки](docs/handoffs/STUDIO-08.md) |
| STUDIO-07 | Готово · [#882](https://github.com/Kefirchik-BAS/Project-Forge/pull/882) | STUDIO-06 | [Продолжение с выхода карточки](docs/handoffs/STUDIO-07.md) |
| STUDIO-06 | Готово · [#880](https://github.com/Kefirchik-BAS/Project-Forge/pull/880) | STUDIO-05 | [Выражения, поля и проба условий без изменения данных](docs/handoffs/STUDIO-06.md) |
| STUDIO-05 | Готово · [#879](https://github.com/Kefirchik-BAS/Project-Forge/pull/879) | STUDIO-04 | [Клавиша и сообщение на карточке, цели обеих ветвей](docs/handoffs/STUDIO-05.md) |
| STUDIO-04 | Готово · [#868](https://github.com/Kefirchik-BAS/Project-Forge/pull/868) | FLOW-01 | Видимый вход в логику, компактная панель графа, цветовые роли и правка чисел на карточке. [Передача](docs/handoffs/STUDIO-04.md) |
| FLOW-01 | Готово · [#863](https://github.com/Kefirchik-BAS/Project-Forge/pull/863) | UX-01, EVENT-USER-02 | Логика объекта. Понятно, где начать, что запускает действие, на кого оно влияет и куда ведут «Да» и «Нет» |
| DIALOGUE-UX-01 | Готово · [#863](https://github.com/Kefirchik-BAS/Project-Forge/pull/863) | DIALOGUE-EDIT-04, DIALOGUE-GATES-01 | Диалоги. Ввести реплику, добавить два ответа на блоке, увидеть последствия, пройти обе ветви и изменить сохранённый текст |
| HUD-UX-01 | Готово · [#864](https://github.com/Kefirchik-BAS/Project-Forge/pull/864) | HUD-PANEL-COORD-01 | Интерфейс игры. Выбрать экран и элемент, изменить его мышью, понять условия показа и увидеть результат без потери правок |
| HUD-UX-01-VISIBILITY | Готово · [#866](https://github.com/Kefirchik-BAS/Project-Forge/pull/866) | HUD-UX-01, PLAY-VERIFY-01 | Видеть фактическое условие выбранного элемента и переключатель начального состояния без прокрутки инспектора |
| RESUME-01 | Готово · [#877](https://github.com/Kefirchik-BAS/Project-Forge/pull/877) | QUEST-DEFEAT-01, WORLD-STATE-03, QUEST-JOURNAL-01 | При загрузке старого слота заранее проверять общий лимит ключей NPC и разрушаемых объектов; несовместимый слот не закрывает текущую игру. [Передача](docs/handoffs/RESUME-01.md) |
| PLAY-VERIFY-01 | Готово · [#865](https://github.com/Kefirchik-BAS/Project-Forge/pull/865) | FLOW-01, DIALOGUE-UX-01, HUD-UX-01 | Из объекта открыть разговор, выбрать ответ, проверить последствие в игре и повторно открыть его для правки. Устранить разрывы между окнами |
| DIALOGUE-CONTACT-DIRECT-01 | Готово · [#867](https://github.com/Kefirchik-BAS/Project-Forge/pull/867) | DIALOGUE-UX-01, PLAY-VERIFY-01 | Редактирование уже настроенного диалога из существующего меню «Логика +» без промежуточного подменю, с сохранением двух вариантов создания и контекста объекта. |

| EXISTING-SYSTEMS-UX-01 | Готово · [#869](https://github.com/Kefirchik-BAS/Project-Forge/pull/869) | PLAY-VERIFY-01, DIALOGUE-CONTACT-DIRECT-01 | Повторная настройка существующего развития и контакта NPC в прежних окнах, прямой вход в сохранённое задание, сохранение выбранного объекта при сбросе поиска. [Передача](docs/handoffs/EXISTING-SYSTEMS-UX-01.md) |

| EXISTING-SYSTEMS-UX-02 | Готово · [#870](https://github.com/Kefirchik-BAS/Project-Forge/pull/870) | EXISTING-SYSTEMS-UX-01 | Повторная настройка порога отношений NPC в том же окне и сохранение карточки предмета без лишнего применения и потери незавершённых данных. [Передача](docs/handoffs/EXISTING-SYSTEMS-UX-02.md) |

| EXISTING-SYSTEMS-UX-03 | Готово · [#871](https://github.com/Kefirchik-BAS/Project-Forge/pull/871) | EXISTING-SYSTEMS-UX-02, QUEST-JOURNAL-01 | Найти и выбрать настоящие задания без потери предпросмотра; мастер ясно объясняет, почему черновик не готов, не выбирает произвольную награду. [Передача](docs/handoffs/EXISTING-SYSTEMS-UX-03.md) |

| EXISTING-SYSTEMS-UX-04 | Готово · [#872](https://github.com/Kefirchik-BAS/Project-Forge/pull/872) | EXISTING-SYSTEMS-UX-03 | Игровые системы выбирают реальный существующий NPC, независимую зону и контрольную точку вместо повторного создания. [Передача](docs/handoffs/EXISTING-SYSTEMS-UX-04.md) |

| EXISTING-SYSTEMS-UX-05 | Готово · [#873](https://github.com/Kefirchik-BAS/Project-Forge/pull/873) | EXISTING-SYSTEMS-UX-04 | Без потери черновика сохраняются начальные параметры; условие действующего диалога выбирается по названию задания и факту завершения, без внутренних ключей. [Передача](docs/handoffs/EXISTING-SYSTEMS-UX-05.md) |

| EXISTING-SYSTEMS-UX-06 | Готово · [#874](https://github.com/Kefirchik-BAS/Project-Forge/pull/874) | EXISTING-SYSTEMS-UX-05 | Выбор источника HUD и общего параметра сохраняется при поиске; магазин, мастерская и добыча объясняют точную причину ошибки конкретной строки. [Передача](docs/handoffs/EXISTING-SYSTEMS-UX-06.md) |
| EXISTING-SYSTEMS-UX-07 | Готово · [#875](https://github.com/Kefirchik-BAS/Project-Forge/pull/875) | EXISTING-SYSTEMS-UX-06 | Явный запуск текущей или стартовой сцены без потери черновика; при поиске ошибок экспорта восстанавливается точная выбранная ошибка. [Передача](docs/handoffs/EXISTING-SYSTEMS-UX-07.md) |

| EXISTING-SYSTEMS-UX-08 | Готово · [#876](https://github.com/Kefirchik-BAS/Project-Forge/pull/876) | EXISTING-SYSTEMS-UX-07 | Мастер объектов не подменяет выбранный спрайт при поиске, сохраняет параметры каждой роли и показывает конкретную ошибку рядом с созданием. [Передача](docs/handoffs/EXISTING-SYSTEMS-UX-08.md) |

| EXISTING-SYSTEMS-UX-09 | На проверке · dot/EXISTING-SYSTEMS-UX-09 | EXISTING-SYSTEMS-UX-08, RESUME-01 | Точная выбранная запись ресурсов сохраняется при фильтрации, обновлении и смене панели; существующие параметры условий и последствий диалога показывают понятные имена, не меняя ключей. [Передача](docs/handoffs/EXISTING-SYSTEMS-UX-09.md) |

## Реестр выполненных и ранее начатых задач

Сначала сверь статус с ветками и PR. «Очередь» означает предложение к реализации после проверки кода. Зависимости должны быть в main.

| ID | Статус | Зависит от | Задача и критерий готовности |
|---|---|---|---|
| COORD-04 | Готово | COORD-03 | Целевой путь автора игры и сравнение действий до и после |
| COORD-03 | Готово | COORD-02 | Перенос приоритета на удобство и надёжность существующих операций |
| COORD-02 | Готово | AUDIT-01 | Распределение независимых задач, приёмка и передача между сессиями |
| STUDIO-03 | Готово · [#811](https://github.com/Kefirchik-BAS/Project-Forge/pull/811) | GRAPH-02 | Блок-схемы диалогов, отдельные экраны HUD, огонь, взрыв и наведение на запуск |
| GRAPH-05B | Готово · [#813](https://github.com/Kefirchik-BAS/Project-Forge/pull/813) | GRAPH-02 | Каталог событий и вызовы на отдельных ветвях, правка параметров на карточках |
| GRAPH-00 | Готово · [#784](https://github.com/Kefirchik-BAS/Project-Forge/pull/784) | — | Открывать граф без предварительной записи сцены. Явное совместное сохранение и повтор после ошибки |
| GRAPH-01 | Готово · [#787](https://github.com/Kefirchik-BAS/Project-Forge/pull/787) | — | Показать источник Int32 и принимающий вход у SetInt, AddInt и сравнения. Различать константу, переменную и потерянную ссылку. Открытие графа не меняет проект |
| GRAPH-02 | Готово · [#788](https://github.com/Kefirchik-BAS/Project-Forge/pull/788) | GRAPH-01 | Соединять совместимые порты Int32 мышью. Объяснять отказ при несовместимости. Замена и снятие связи отменяются одним шагом, результат сохраняется после открытия и совпадает в правилах и графе |
| GRAPH-03 | Готово · [#790](https://github.com/Kefirchik-BAS/Project-Forge/pull/790) | GRAPH-02 | Перетаскивать объект сцены на цель действия. Показывать имя и миниатюру, если она доступна. Переименование сохраняет цель по UUID, удаление даёт явную диагностику |
| GRAPH-04 | Готово · [#789](https://github.com/Kefirchik-BAS/Project-Forge/pull/789) | GRAPH-02 | При отладке показывать последнее фактическое значение входа и владельца. Различать ноль и отсутствие выполнения. Очищать при новом запуске |
| UI-01 | Готово · [#785](https://github.com/Kefirchik-BAS/Project-Forge/pull/785) | — | Проверить восстановление панелей «Студии» после смены разрешения. Исправить недоступные панели, обеспечить сброс раскладки без изменения сцены |
| GAME-01 | Готово · [#782](https://github.com/Kefirchik-BAS/Project-Forge/pull/782) | — | Игровые зоны, контрольные точки, переходы по UUID, запуск со стартовой сцены, повторное использование игрока и управление уровнями из карты |
| GAME-02 | Готово · [#791](https://github.com/Kefirchik-BAS/Project-Forge/pull/791) | GAME-01, GRAPH-01–04 | Начальные общие значения инвентаря, валюты, параметров и флагов в проекте. Выбор ключей в графе, механиках и HUD, F5 и экспорт, переходы и загрузка сохраняют прогресс; новая игра получает начальные значения |
| GAME-03 | Готово · [#792](https://github.com/Kefirchik-BAS/Project-Forge/pull/792) | GAME-02 | Глобальное событие изменения общего значения (любое, рост, снижение, пересечение границы); точный ключ и условие в графе и правилах, сохранение, F5 и диагностика без циклов реакций |
| GAME-04 | Готово · [#793](https://github.com/Kefirchik-BAS/Project-Forge/pull/793) | GAME-02, GAME-03 | Конструктор диалога существующей сцены: 2–6 этапов, один или два ответа, точные переходы, HUD, сохраняемый прогресс и интерактивный предпросмотр; компиляция и одна отмена |

| UI-02 | Готово · [#794](https://github.com/Kefirchik-BAS/Project-Forge/pull/794) | — | Подгонка коллайдера, света и тени по спрайту/атласу, включая редактор объекта; четыре уровня качества света и тени, мягкие края в F5 и экспорте; сохранение после названия проекта, запуск по центру |

| GRAPH-05 | Готово · [#795](https://github.com/Kefirchik-BAS/Project-Forge/pull/795) | GRAPH-00 | Все входы в граф текущей сцены работают с несохранённым черновиком; сохранение сцены и графа только по явной команде. |

| GAME-06 | Готово · [#796](https://github.com/Kefirchik-BAS/Project-Forge/pull/796) | GRAPH-05, UI-02 | Независимая триггерная зона 2D с геометрией, подгонкой по спрайту, слоями и событиями графа; не заменяет физический коллайдер. |
| GAME-05 | Готово · [#797](https://github.com/Kefirchik-BAS/Project-Forge/pull/797) | GAME-04, GAME-06 | Редактирование готового многоэтапного диалога: тексты и переходы без потери UUID, общей переменной и сохранённой стадии; новые независимые зоны; одна отмена |
| GAME-07 | Готово · [#798](https://github.com/Kefirchik-BAS/Project-Forge/pull/798) | GAME-06, GAME-05 | Готовые графовые механики, условия и диалоги на независимой зоне без замены её геометрии или твёрдого тела |
| GAME-08 | Готово · [#799](https://github.com/Kefirchik-BAS/Project-Forge/pull/799) | GAME-07 | Создание невидимой зоны из мастера; точный предпросмотр, без коллайдера и ассета, подходящий готовый скрипт, одна отмена |

| UI-03 | Готово · [#800](https://github.com/Kefirchik-BAS/Project-Forge/pull/800) | UI-02 | Подгонка по всем кадрам спрайта и анимаций: коллайдер, освещение, тень, зоны; точные области атласов и масштаб |
| GAME-09 | Готово · [#800](https://github.com/Kefirchik-BAS/Project-Forge/pull/800) | GAME-08, UI-03 | Групповое создание и изменение независимых зон с безопасным предпросмотром; один Undo |

| UI-04 | Готово · [#801](https://github.com/Kefirchik-BAS/Project-Forge/pull/801) | UI-03 | Тени по альфа-силуэту спрайта, текущему кадру и области атласа; прозрачность, отражение и мягкость качества; контур редактора |

| UI-05 | Готово · [#803](https://github.com/Kefirchik-BAS/Project-Forge/pull/803) | UI-04 | Сохранение готового набора в библиотеку: результат не исчезает от отложенного уведомления поля; при реальном изменении сбрасывается |

| GAME-10 | Готово · [#804](https://github.com/Kefirchik-BAS/Project-Forge/pull/804) | GAME-06, GAME-09 | Независимая зона и выбранное динамическое тело: направленные вход/выход в графе, фильтры, точный контур посетителя, сохранение ролей переносимых скриптов |

| GAME-11 | Готово · [#805](https://github.com/Kefirchik-BAS/Project-Forge/pull/805) | GAME-05, GAME-08, GAME-10 | Мастер цепочки из 2–6 этапов сдачи ресурсов: независимая зона, общий прогресс, награды, финишное действие, пробная сдача и одна отмена |

| GAME-12 | Готово · [#806](https://github.com/Kefirchik-BAS/Project-Forge/pull/806) | GAME-11 | Изменение требований, наград, названий и завершения уже созданной цепочки; точная структура, UUID и общий прогресс сохраняются, одна отмена |

| GAME-13 | Готово · [#807](https://github.com/Kefirchik-BAS/Project-Forge/pull/807) | GAME-11, GAME-12 | Настраиваемый статус этапов в HUD по точному общему ключу, без сброса прогресса; предпросмотр каждого значения, обновление по событию, одна отмена |

| GAME-14 | Готово · [#808](https://github.com/Kefirchik-BAS/Project-Forge/pull/808) | GAME-11, GAME-13 | Мастер управляемой панели HUD: 2–16 элементов, начальная видимость, клавиша и кнопки открытия/закрытия, существующие механики и подписи сохраняются, одна отмена |

| GAME-15 | Готово · [#809](https://github.com/Kefirchik-BAS/Project-Forge/pull/809) | GAME-13, GAME-14 | Настройка существующих надписей статуса и начальной видимости панели без перестройки графа: точные идентификаторы, фиксированные ключи/элементы/ввод, независимый предпросмотр, одна отмена |


| GAME-16 | Готово · [#810](https://github.com/Kefirchik-BAS/Project-Forge/pull/810) | GAME-03 | Готовое не физическое поведение NPC: патруль, сближение с игроком, возврат к началу, пауза, отдельные скорости, радиус и дистанция остановки; опциональные ключи графа, сохранение, один Undo |


| GAME-17 | Готово · [#812](https://github.com/Kefirchik-BAS/Project-Forge/pull/812) | GAME-16, GAME-03 | Настройка четырёх анимаций NPC по точному ключу состояния, реальные кадры, защита от конкурирующих писателей и клипов, одна отмена |

| GAME-18 | Готово · [#812](https://github.com/Kefirchik-BAS/Project-Forge/pull/812) | GAME-16, GAME-17 | Независимые состояния копий NPC, безопасные массивы и префабы; защита конфликтующих известных писателей при сохранении движения, подсказки RU/EN |

| GAME-19 | Готово · [#812](https://github.com/Kefirchik-BAS/Project-Forge/pull/812) | GAME-16, GAME-18 | Редактируемый 2D маршрут патруля до восьми точек, круговой или туда-обратно, предпросмотр, совместимость схемы 7 и сохранение, одна отмена |
| GAME-20 | Готово · [#814](https://github.com/Kefirchik-BAS/Project-Forge/pull/814) | GAME-14, STUDIO-03 | Интерактивный инвентарь 2–3 фиксированных стопок: иконки, остатки, выбор, применение, открытие/закрытие HUD, проверка сохранения сцены и графа |
| GAME-21 | Готово · [#814](https://github.com/Kefirchik-BAS/Project-Forge/pull/814) | GAME-20 | Пробный интерактивный запуск инвентаря, повторная настройка стоимости и лечения без пересоздания экрана, сохранение UUID и графа |
| AUDIT-01 | Готово | GAME-21 | [Аудит возможностей 2D](docs/audit-2d-2027-01-02.md) |
| UX-01 | Готово · [#816](https://github.com/Kefirchik-BAS/Project-Forge/pull/816) | GRAPH-05B, STUDIO-03 | От объекта выбрать событие взаимодействия, диалог и проверить обе ветви без ручного ввода ключей. Сохранить черновик и Undo |
| STATE-01 | Готово · [#817](https://github.com/Kefirchik-BAS/Project-Forge/pull/817) | GAME-21 | Проверить восстановление инвентаря и задания после перезапуска, определить сохраняемые состояния объектов |
| DATA-01 | Готово · [#817](https://github.com/Kefirchik-BAS/Project-Forge/pull/817) | GAME-21 | Связать описание предмета с подбором, слотом HUD и расходом по одной ссылке. Поддержать старые ключи |
| EVENT-01 | Готово · [#818](https://github.com/Kefirchik-BAS/Project-Forge/pull/818) | GRAPH-05B | Показать несовместимый узел при сохранении события, разделить переносимые операции и привязки сцены |
| SHOP-01 | Готово · [#819](https://github.com/Kefirchik-BAS/Project-Forge/pull/819) | DATA-01, STATE-01, UX-01 | Торговец из объекта с зоной взаимодействия: 1–3 предложения из каталога, валюта, цена, запас, вместимость, HUD, атомарная покупка и сохранение остатков |
| LOOT-01 | Готово · [#819](https://github.com/Kefirchik-BAS/Project-Forge/pull/819) | DATA-01, SHOP-01 | Настраиваемая выдача предметов по игровому событию, веса/условия и защита от повторной награды; использовать общий каталог и сохранения |
| GEAR-01 | Готово · [#819](https://github.com/Kefirchik-BAS/Project-Forge/pull/819) | DATA-01, LOOT-01 | Настраиваемые слоты экипировки и модификаторы, явные ограничения и сохранение, привязка показателей HUD |
| QUEST-01 | Готово · [#819](https://github.com/Kefirchik-BAS/Project-Forge/pull/819) | UX-01, STATE-01, EVENT-01 | Цели задания на обычных событиях (разговор, вход в зону, выполнение действия), однократная награда, отображение и сохранение прогресса |
| ENV-01 | Готово · [#820](https://github.com/Kefirchik-BAS/Project-Forge/pull/820) | EVENT-01 | Настраиваемые время суток, погодные эффекты и переключение декораций с существующими светом, частицами и общими ключами |
| GRAPH-CAP-01 | Готово · [#821](https://github.com/Kefirchik-BAS/Project-Forge/pull/821) | EXPORT-01 | Раздельные лимиты структуры и исполнения; расширение до 1024 узлов с прежним бюджетом 256 шагов |
| UX-02 | Готово · [#821](https://github.com/Kefirchik-BAS/Project-Forge/pull/821) | UX-01, ENV-01 | Единый экран игровых систем: реальные мастера, предпосылки, точный выбор объекта и переход к существующему графу |
| EXPORT-01 | Готово · [#821](https://github.com/Kefirchik-BAS/Project-Forge/pull/821) | SHOP-01, GEAR-01, QUEST-01, ENV-01 | Одна сквозная проверка от пустого проекта через настройку связанных систем к F5 и самостоятельной игре; исправить фактические блокеры без демонстрационной игры |

| PROGRESSION-01 | Готово · [#822](https://github.com/Kefirchik-BAS/Project-Forge/pull/822) | EXPORT-01 | Мастер опыта, уровней, очков и двух настраиваемых рангов; настраиваемые HUD и обычная визуальная логика |
| QUEST-XP | Готово · [#822](https://github.com/Kefirchik-BAS/Project-Forge/pull/822) | PROGRESSION-01, QUEST-01 | Однократная совместная награда предметом и опытом, с проверкой внутренних лимитов |
| LEVEL-GATE | Готово · [#822](https://github.com/Kefirchik-BAS/Project-Forge/pull/822) | PROGRESSION-01, SHOP-01, GEAR-01 | Условия покупки и экипировки по реальному общему ключу и порогу; автоматическое снятие несовместимого предмета |
| NPC-NAV-01 | Готово · [#823](https://github.com/Kefirchik-BAS/Project-Forge/pull/823) | GAME-16, GAME-19 | NPC: связать патруль и преследование с поиском пути по TileMap, ограничить частоту пересчёта; явное поведение при отсутствии пути |
 
| DESTRUCT-01 | Готово · [#824](https://github.com/Kefirchik-BAS/Project-Forge/pull/824) | STATE-01, EXPORT-01 | Разрушаемые 2D преграды: реальная коллизия, прочность, визуальное состояние, граф и сохранение |
| CAPACITY-STATE-01 | Готово · [#825](https://github.com/Kefirchik-BAS/Project-Forge/pull/825) | STATE-01, DESTRUCT-01 | 256 общих чисел и 128 стартовых значений, сохранения и графы; прежний бюджет исполнения |
| BREAK-EVENT-01 | Готово · [#825](https://github.com/Kefirchik-BAS/Project-Forge/pull/825) | CAPACITY-STATE-01, DESTRUCT-01 | Готовое событие разрушения от объекта: выбор действия обычного графа и защита одноразового состояния |

| INVENTORY-SCALE-01 | Готово · [#826](https://github.com/Kefirchik-BAS/Project-Forge/pull/826) | GAME-20, CAPACITY-STATE-01 | 2–8 независимых настраиваемых стопок, компактная двухрядная панель и безопасное редактирование |
| CHECKPOINT-HEALTH-01 | Готово · [#826](https://github.com/Kefirchik-BAS/Project-Forge/pull/826) | STATE-01 | Опциональное сохранение здоровья при достижении контрольной точки, сохранение старого поведения |

| SHOP-SCALE-01 | Готово · [#827](https://github.com/Kefirchik-BAS/Project-Forge/pull/827) | SHOP-01, INVENTORY-SCALE-01 | До 8 товаров в двухрядной панели, точный предпросмотр фактического HUD и сохранение условий покупки |
| QUEST-SCALE-01 | Готово · [#827](https://github.com/Kefirchik-BAS/Project-Forge/pull/827) | QUEST-01, QUEST-XP | До 8 последовательных целей, имена заданий, 6 непересекающихся мест для их HUD |

| NPC-NAV-02 | Готово · [#828](https://github.com/Kefirchik-BAS/Project-Forge/pull/828) | NPC-NAV-01 | Опциональный обход статических сплошных коллайдеров и плиток, ожидание при отсутствии безопасного пути |
| DIALOGUE-LIBRARY-02 | Готово · [#828](https://github.com/Kefirchik-BAS/Project-Forge/pull/828) | UX-02, UX-01 | Самостоятельная библиотека диалогов проекта без выбора персонажа, записи сцены или графа |

| NPC-WIZARD-01 | Готово · [#828](https://github.com/Kefirchik-BAS/Project-Forge/pull/828) | NPC-NAV-02, UX-02 | NPC сразу из мастера объектов или игровых систем: спрайт, патруль, сближение, остановка, возврат, опциональный обход |

| GEAR-SLOTS-02 | Готово · [#828](https://github.com/Kefirchik-BAS/Project-Forge/pull/828) | GEAR-01, INVENTORY-SCALE-01 | Независимый дополнительный аксессуар, общий HUD, сложение двух эффектов и отдельное сохранение/снятие |

| SHOP-SELL-01 | Готово · [#829](https://github.com/Kefirchik-BAS/Project-Forge/pull/829) | SHOP-SCALE-01 | Продажа предметов торговцу по настраиваемой цене, проверка количества, кошелька и запасов, обычный HUD |
| LOOT-SCALE-01 | Готово · [#829](https://github.com/Kefirchik-BAS/Project-Forge/pull/829) | LOOT-01 | До восьми вариантов случайной награды, необязательный пустой исход с точной вероятностью и одноразовым сохранением |
| DIALOGUE-LIBRARY-03 | Готово · [#829](https://github.com/Kefirchik-BAS/Project-Forge/pull/829) | DIALOGUE-LIBRARY-02 | Явное обновление выбранного источника по ревизии отдельно от сохранения новой копии, без изменения уже созданных графов |

| DAY-TIME-02 | Готово · [#830](https://github.com/Kefirchik-BAS/Project-Forge/pull/830) | ENV-01, STATE-01 | Опциональное сохранение оставшихся целых секунд фазы суток, точное восстановление и прежний режим без ключа |
| WEATHER-RANDOM-02 | Готово · [#830](https://github.com/Kefirchik-BAS/Project-Forge/pull/830) | ENV-01 | До шести состояний окружения и 16 пассивных объектов, случайная смена на отличное состояние без повтора |

| QUEST-OPTIONAL-02 | Готово · [#831](https://github.com/Kefirchik-BAS/Project-Forge/pull/831) | QUEST-SCALE-01, QUEST-XP | От одной до восьми целей, необязательный предмет награды, отдельный опыт или завершение без награды |
| ITEM-LIBRARY-02 | Готово · [#831](https://github.com/Kefirchik-BAS/Project-Forge/pull/831) | DATA-01 | Поиск и комбинируемые фильтры карточек, дублирование настроек с независимым UUID и ключом количества |

| ITEM-EFFECT-03 | Готово · [#832](https://github.com/Kefirchik-BAS/Project-Forge/pull/832) | ITEM-LIBRARY-02, INVENTORY-SCALE-01 | Расходуемый предмет увеличивает заданный существующий общий параметр: библиотека, мастер, проба, изменение суммы в готовом графе, атомарные границы |
| CRAFT-ITEMS-01 | Готово · [#832](https://github.com/Kefirchik-BAS/Project-Forge/pull/832) | DATA-01, GAME-20 | Крафт выбирает два исходных предмета и результат из каталога, соблюдает вместимость, сохраняет настройки старых рецептов и UUID |

| QUEST-REWARDS-03 | Готово · [#833](https://github.com/Kefirchik-BAS/Project-Forge/pull/833) | QUEST-OPTIONAL-02, ITEM-LIBRARY-02 | До четырёх предметов, опыта и денег или общего параметра; одновременная проверка всех вместимостей до одной выдачи |
| PROGRESSION-SCALE-02 | Готово · [#833](https://github.com/Kefirchik-BAS/Project-Forge/pull/833) | PROGRESSION-01, QUEST-XP | От одной до шести настраиваемых характеристик, компактное меню, выбранные цены и пределы, восстановление без повторной выдачи |

| GENERIC-PROXIMITY-01 | Готово · [#834](https://github.com/Kefirchik-BAS/Project-Forge/pull/834) | VL-33 | Узел ветвления по расстоянию между точными активными объектами 2D; реальная позиция, границы, выбор обоих объектов |
| NPC-CONTACT-01 | Готово · [#834](https://github.com/Kefirchik-BAS/Project-Forge/pull/834) | GENERIC-PROXIMITY-01 | Настроить игровой контакт NPC из инспектора и игровых систем, обычный редактируемый граф |

| PROGRESSION-PREREQ-03 | Готово · [#835](https://github.com/Kefirchik-BAS/Project-Forge/pull/835) | PROGRESSION-SCALE-02 | Условия улучшения по уровню и рангу предыдущей характеристики, точный отказ до покупки |
| DIALOGUE-EDIT-04 | Готово · [#835](https://github.com/Kefirchik-BAS/Project-Forge/pull/835) | DIALOGUE-LIBRARY-03, UX-01 | Открыть уже созданный диалог объекта в доске, изменить тексты, переходы и действия без пересоздания UUID |

| NPC-RELATION-01 | Готово · [#836](https://github.com/Kefirchik-BAS/Project-Forge/pull/836) | NPC-CONTACT-01, STATE-01 | Отношение NPC по общему числу репутации или фракции; настройка активности существующего поведения и контакта |

| QUEST-EDIT-04 | Готово · [#837](https://github.com/Kefirchik-BAS/Project-Forge/pull/837) | QUEST-REWARDS-03, UX-01 | Настроить выбранное существующее задание: названия, цели, пороги и награды без замены графа и сброса этапа |
| CHECKPOINT-REFRESH-01 | Готово · [#837](https://github.com/Kefirchik-BAS/Project-Forge/pull/837) | STATE-01 | Обновление снимка достигнутой точки при фактическом нахождении в зоне, сравнение сохранённого и текущего прогресса |

| QUEST-ACCEPT-01 | Готово · [#838](https://github.com/Kefirchik-BAS/Project-Forge/pull/838) | QUEST-EDIT-04, DIALOGUE-EDIT-04 | Принятие задания по результату NPC/действия, устойчивое состояние после принятия и сохранения |
| SHOP-DIALOGUE-01 | Готово · [#838](https://github.com/Kefirchik-BAS/Project-Forge/pull/838) | DIALOGUE-EDIT-04, SHOP-SELL-01, GENERIC-PROXIMITY-01 | Торговля того же NPC после завершения диалога, без второй зоны и перекрывающихся приглашений |

| QUEST-DIALOGUE-PICK-01 | Готово · [#839](https://github.com/Kefirchik-BAS/Project-Forge/pull/839) | QUEST-ACCEPT-01, DIALOGUE-EDIT-04 | Выбрать реальный ответ NPC по имени персонажа и тексту ответа, точное условие принятия или цели без ручного ввода ключа |
| DIALOGUE-SHOP-EDIT-01 | Готово · [#839](https://github.com/Kefirchik-BAS/Project-Forge/pull/839) | SHOP-DIALOGUE-01, DIALOGUE-EDIT-04 | Редактировать диалог, связанный с магазином, без изменения защищённого сигнала или внешних ссылок |

| DAY-CYCLE-EDIT-03 | Объединено · #840 | DAY-TIME-02 | Редактирование четырёх существующих фаз, длительности и яркости без замены графа, ключей и источников света |
| GEAR-EDIT-02 | Объединено · #840 | GEAR-01, GEAR-SLOTS-02 | Изменить скорость существующей экипировки и аксессуара с сохранением предметов, условий, выбранных слотов и UUID |

| WEATHER-EDIT-03 | Готово · [#841](https://github.com/Kefirchik-BAS/Project-Forge/pull/841) | ENV-01, DAY-CYCLE-EDIT-03 | Изменять существующие состояния погоды, состав декораций и период, сохраняя ключи и UUID |

| SHOP-EDIT-02 | Готово · [#841](https://github.com/Kefirchik-BAS/Project-Forge/pull/841) | SHOP-DIALOGUE-01, SHOP-SELL-01 | Настроить цены, число предметов сделки и существующие требования магазина, не меняя предметы, запасы и сигнал диалога |

| LOOT-EDIT-02 | Готово · [#842](https://github.com/Kefirchik-BAS/Project-Forge/pull/842) | LOOT-SCALE-01, DATA-01 | Изменение количества и весов существующего выпадения из каталога, с сохранением состояния подбора и UUID |

| WORLD-STATE-02 | Готово · [#842](https://github.com/Kefirchik-BAS/Project-Forge/pull/842) | STATE-01, CHECKPOINT-REFRESH-01 | Опционально сохранять позицию XY и видимость свободных спрайтов между сценами, точками и загрузкой |

| NPC-HEALTH-01 | Готово · [#843](https://github.com/Kefirchik-BAS/Project-Forge/pull/843) | NPC-CONTACT-01, NPC-RELATION-01, STATE-01 | Настроить здоровье, поражение, остановку контакта и поведения, событие награды, сохранение. Целевая проверка EncounterNavSmoke. |

| EVENT-USER-02 | Готово · [#844](https://github.com/Kefirchik-BAS/Project-Forge/pull/844) | EVENT-01, STATE-01, GRAPH-05B | Именованные сигналы сцены: создание, выбор получателя, повторная отправка в одной операции; проверка цикла и общих параметров. |

| WORLD-STATE-03 | Готово · [#845](https://github.com/Kefirchik-BAS/Project-Forge/pull/845) | WORLD-STATE-02, NPC-HEALTH-01 | Полная поза свободных объектов, состояние маршрута NPC и совместимость контрольных точек v1–v4. |

| INVENTORY-SCALE-02 | Готово · [#845](https://github.com/Kefirchik-BAS/Project-Forge/pull/845) | INVENTORY-SCALE-01, STATE-01 | До 12 используемых стопок, три адаптивных ряда, заполнение свободных стопок выбранными предметами из каталога, без перезаписи настроенных. |

| HUD-SCALE-01 | Готово · [#846](https://github.com/Kefirchik-BAS/Project-Forge/pull/846) | INVENTORY-SCALE-02, GAME-02 | Вместимость связанного интерфейса одной сцены, реальные счётчики лимитов; полный инвентарь вместе с остальными механиками и сохранением. |

| LOOT-DEFEAT-01 | Готово · [#847](https://github.com/Kefirchik-BAS/Project-Forge/pull/847) | NPC-HEALTH-01, LOOT-01 | Настроить одноразовую добычу из библиотеки после поражения/разрушения; сохранять ожидающую награду при полном инвентаре, редактировать точную таблицу. |

| NPC-CONTACT-LOS-01 | Готово · [#847](https://github.com/Kefirchik-BAS/Project-Forge/pull/847) | NPC-CONTACT-01, NPC-HEALTH-01 | Необязательная проверка физических преград контакта для динамического игрока, совместимая с существующим состоянием и отношениями NPC. |

| QUEST-DEFEAT-01 | Готово · [#848](https://github.com/Kefirchik-BAS/Project-Forge/pull/848) | NPC-HEALTH-01, DESTRUCT-01, LOOT-DEFEAT-01, QUEST-01 | Цель задания по фактическому поражению NPC или разрушению выбранного объекта; состояние и редактирование сохраняются. |

| HUD-PANEL-COORD-01 | Готово · [#849](https://github.com/Kefirchik-BAS/Project-Forge/pull/849) | HUD-SCALE-01, GAME-02 | Согласовать открытие игровых панелей и перекрытия кнопок: общий интерфейс инвентаря, торговли, диалога и прочих систем. |

| DIALOGUE-GATES-01 | Готово · [#850](https://github.com/Kefirchik-BAS/Project-Forge/pull/850) | GAME-04, GAME-05, NPC-RELATION-01 | Условия начала и отдельных ответов по существующим общим параметрам, пробное прохождение и редактирование с сохранением идентификаторов. |

| QUEST-JOURNAL-01 | Готово · [#851](https://github.com/Kefirchik-BAS/Project-Forge/pull/851) | QUEST-EDIT-04, HUD-PANEL-COORD-01 | Модальный журнал проекта: выбрать действительные задания любых сцен, видеть принятый этап, цель, ожидание награды и завершение по настоящему общему состоянию, менять состав без сброса. |

| SHARED-LOADOUT-01 | Готово · [#852](https://github.com/Kefirchik-BAS/Project-Forge/pull/852) | INVENTORY-SCALE-02, GEAR-EDIT-02, QUEST-JOURNAL-01 | Подключить существующий инвентарь и выбор экипировки из другой сцены, с общим состоянием и локальным HUD; проверка всех писателей ключей и единый черновик. |

| PLAYER-OBJECT-ACTION-01 | Готово · [#852](https://github.com/Kefirchik-BAS/Project-Forge/pull/852) | NPC-HEALTH-01, DESTRUCT-01, DATA-01, GENERIC-PROXIMITY-01 | Действие игрока по списку живых целей, свободный ввод, фактическое расстояние, настраиваемое воздействие и необязательный расход предмета; общий граф и одна отмена. |

| PLAYER-OBJECT-ACTION-EDIT-02 | Готово · [#853](https://github.com/Kefirchik-BAS/Project-Forge/pull/853) | PLAYER-OBJECT-ACTION-01 | Найти и изменить уже существующее действие без новых UUID, событий, слотов или связей. |
| STORAGE-ITEMS-01 | Готово · [#853](https://github.com/Kefirchik-BAS/Project-Forge/pull/853) | SHARED-LOADOUT-01 | Выбор предмета из каталога, отдельный запас станции и ограничения вместимости в готовой механике хранилища. |

| CRAFT-STATION-01 | Готово · [#854](https://github.com/Kefirchik-BAS/Project-Forge/pull/854) | DATA-01, STORAGE-ITEMS-01, HUD-PANEL-COORD-01 | Мастерская с 1–4 рецептами из каталога, 1–3 материалами, условием, реальным HUD и атомарной транзакцией у зоны. |

| SCENE-SIGNAL-ROUTES-01 | Готово · [#854](https://github.com/Kefirchik-BAS/Project-Forge/pull/854) | EVENT-USER-02, GAME-06 | Свободные вводы, кнопки HUD и вход/выход зоны подключаются к одному существующему или новому сигналу; редактирование распознанного действия без смены UUID. |

| SYSTEM-DISCOVERY-01 | Готово · [#855](https://github.com/Kefirchik-BAS/Project-Forge/pull/855) | CRAFT-STATION-01, SCENE-SIGNAL-ROUTES-01 | Поиск механик по цели, состоянию и объекту; четыре последовательности реальных мастеров, явные переходы к предпосылкам, создание объектов/зон/точек, доступ из контекста точного объекта и точное выделение без скрытых изменений проекта. |

| CRAFT-STATION-EDIT-02 | Готово · [#855](https://github.com/Kefirchik-BAS/Project-Forge/pull/855) | CRAFT-STATION-01 | Изменить количества, расход и минимум существующих рецептов через точный распознанный мастер; сохраняются все UUID, связи, состояния и история отмены. |

| RECIPE-LIBRARY-01 | Готово · [#856](https://github.com/Kefirchik-BAS/Project-Forge/pull/856) | CRAFT-STATION-01, CRAFT-STATION-EDIT-02 | Именованные наборы рецептов мастерских, привязанные к UUID и ключам предметов, с переиспользованием в реальной форме. Независимые копии; неподходящие источники и изменённая версия отклоняются. |
| READY-WORLD-ROUTES-01 | Готово · [#856](https://github.com/Kefirchik-BAS/Project-Forge/pull/856) | SYSTEM-DISCOVERY-01, SCENE-SIGNAL-ROUTES-01 | Семь существующих мастеров мира доступны через поиск и объект: переключатель, накопление прогресса, временная активация, запертый и разветвлённый переход, составная цель, повторяемый обмен. |
| INVENTORY-DISCOVERY-01 | Готово · [#856](https://github.com/Kefirchik-BAS/Project-Forge/pull/856) | INVENTORY-SCALE-02, SYSTEM-DISCOVERY-01 | Редактирование точного существующего инвентаря из выбора объекта и игровых систем, отдельное создание новой панели. |

| GUIDED-WORLD-EDIT-01 | Готово · [#857](https://github.com/Kefirchik-BAS/Project-Forge/pull/857) | READY-WORLD-ROUTES-01, STORAGE-ITEMS-01 | Редактирование восьми типов действующих механик мира из выбранного объекта, без выбора узлов вручную. |

| ZONE-SIGNAL-DISCOVERY-01 | Готово · [#858](https://github.com/Kefirchik-BAS/Project-Forge/pull/858) | SCENE-SIGNAL-ROUTES-01, GUIDED-WORLD-EDIT-01 | Точный вход или выход выбранной зоны как закреплённый источник действия; уже связанное событие открывает собственный узел. |
| PLAY-PREPARATION-01 | Готово · [#858](https://github.com/Kefirchik-BAS/Project-Forge/pull/858) | SYSTEM-DISCOVERY-01 | Из пути первой игры открыть реальную карту ввода, вступление и сообщения победы/поражения; никакой замены логики. |

После слияния укажи «Готово» и номер PR в своей строке. При блокировке укажи причину и условие продолжения в PR.
