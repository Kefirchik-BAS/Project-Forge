# Редактор: начальный кадр анимации при обновлении сцены

В `RenderScene` размер маркера и его изображение использовали
`SceneSpriteAnimation.EditorSprite` и `SceneSpriteRegion.Displayed`.
Обе операции независимо читают и проверяют всю библиотеку анимаций
(включая все клипы, регионы и маркеры), поэтому один маркер мог
прочитать библиотеку четыре раза. В больших сценах с анимированными
объектами это существенно увеличивало временные managed-аллокации.

Теперь один синхронный проход построения маркера использует пару
`(Path, Region)`, прочитанную из актуального объекта: сначала полностью
проверенная библиотека и её default initial frame (в том числе reverse),
иначе статический sprite и region. Размер и содержимое используют
эту же пару. Отдельные вызовы для ручек трансформации, hit-test, ghost и
прочих инструментов не менялись; число вызовов GetSpriteBitmap,
поиск отсутствующих ресурсов, отрисовка crop/tint/mirror, ограничения
размеров, порядок, выбор, скрытие и блокировка не менялись.
Не сохраняется ни библиотека, ни новый кеш между объектами или кадрами,
не изменяются валидатор и исходная сцена.

## Что измерено

Actual MainWindow и `RenderScene`, Avalonia Headless 12.2.2/Skia,
.NET SDK 10.0.100 Release, Linux, на каждом процессе чистый XDG-профиль,
автоматический Opened smoke явно отключён. 64 статических объекта
(включая placeholder и отсутствующий sprite), 64 и 1024 смешанных
объекта: почти половина имеет v9 библиотеку из двух клипов по восемь
кадров с crop, reverse, holds и marker; 1/8 legacy reverse без crop,
остальные статические с crop, один отсутствующий sprite и placeholder.
Оба исходных атласа создаются локально, одинаковы во всех процессах.
Весь authored viewport с текущими маркерами, в том числе за границами
видимой области. Никакого изменения реального физического GPU.

Четыре последовательных RenderScene, два прогрева, медиана трёх
замеров. Stopwatch elapsed и GC.GetAllocatedBytesForCurrentThread;
deferred layout, dispatcher jobs и Skia raster вне измерения.
После основного замера отдельная диагностика выполняет старые две
пары EditorSprite/Displayed (0) и одно чтение клипа (1) на каждый объект,
без загрузки ресурсов и создания контролов.

Контроль: точные координаты, размеры, crop, цвета, отсутствие placeholder
при наличии файла, порядок UUID, selected/locked/hidden, актуальные
пиксели Skia, отсутствие изменения authored scene и undo. Смена default
актуального объекта меняет initial region, возврат исходного объекта
восстанавливает crop, предыдущий snapshot остаётся прежним. Копирование
ранее отсутствующего PNG обнаруживается следующим RenderScene; удаление
и ClearSpriteCache возвращают прежний fallback.

Обычный `VerifyAnimationTimelineAsync` дополнительно проверяет
фактический маркер reverse whole-frame → forward crop → предыдущий
snapshot, без изменения истории/файла. Тяжёлый benchmark не добавлен
в обязательный CI.

## Воспроизведение

Точная база `1f213a567ae3ca8f92f8f30a284fa43818a273b3`, tree
`8d5fb807958f94a4118ef9dad9ac0889db4da327`;
baseline benchmark-only `d937641b5449f90c59d9c8a31ee18ae8d751114d`
(tree `2dc8e868840358f81eebd876efe0a55e13326980`),
production и обычный smoke `479d8180f991ab8824700326e8c2fb770a71c225`
(tree `c665f6772a51bfcd23954430bf0a274f514dd3fc`).
В каждом варианте собрать соответствующий редактор с
ForgeEditorTest=true, тот же benchmark runner и совместимая Forge ABI.

```bash
dotnet restore editor/ProjectForge.Editor/ProjectForge.Editor.csproj -p:ForgeEditorTest=true
dotnet build editor/ProjectForge.Editor/ProjectForge.Editor.csproj -c Release --no-restore \
  -p:ForgeEditorTest=true -o out/after
dotnet build benchmarks/managed/editor-sprite-frame/EditorSpriteFrameBenchmarks.csproj -c Release
profile=$(mktemp -d)
export XDG_DATA_HOME="$profile/data" XDG_CONFIG_HOME="$profile/config" XDG_CACHE_HOME="$profile/cache"
mkdir -p "$XDG_DATA_HOME" "$XDG_CONFIG_HOME" "$XDG_CACHE_HOME"
export FORGE_ABI_LIBRARY_PATH=/absolute/path/libforge_abi.so
export LD_LIBRARY_PATH="$PWD/out/after/runtimes/linux-x64/native${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
dotnet benchmarks/managed/editor-sprite-frame/bin/Release/net10.0/EditorSpriteFrameBenchmarks.dll "$PWD/out/after"
```

## Результаты A/B/B/A

Четыре отдельных процесса, шесть managed project dependencies
побайтно одинаковы. Медианы elapsed ms / managed bytes на RenderScene:

| Сцена | A1 до | B1 после | B2 после | A2 до |
| --- | ---: | ---: | ---: | ---: |
| 64 static | 82.278 / 1180298 | 20.587 / 1164506 | 21.703 / 1164250 | 22.578 / 1180490 |
| 64 mixed | 67.087 / 5229648 | 29.306 / 2211480 | 25.812 / 2211480 | 49.089 / 5229904 |
| 1024 mixed | 433.145 / 77978892 | 235.491 / 33018606 | 211.011 / 33038580 | 274.938 / 77938006 |

В обеих парах managed allocations:
64 mixed −57,7% (около 3,02 MB на redraw),
1024 mixed −57,6% (44,90–44,96 MB на redraw),
64 static −1,34–1,38%. При 1024 объектах elapsed также уменьшился
в обеих парах, но абсолютные результаты заметно колеблются на общем
хосте. Это измерение синхронной подготовки UI, а не всего редактора,
физического FPS либо Windows/RTX.

Отдельная диагностика (ms / managed bytes на проход):

| Процесс | 64 mixed: прежние 4 чтения | 64 mixed: одно | 1024 mixed: прежние 4 | 1024 mixed: одно |
| --- | ---: | ---: | ---: | ---: |
| A1 | 25.526 / 4026784 | 6.469 / 1008360 | 251.253 / 60071008 | 34.181 / 15039392 |
| B1 | 61.996 / 4026784 | 21.665 / 1008360 | 101.565 / 60071008 | 44.711 / 15039392 |
| B2 | 38.453 / 4026784 | 8.901 / 1008360 | 175.107 / 60071008 | 31.618 / 15039392 |
| A2 | 25.592 / 4026784 | 9.259 / 1008360 | 130.046 / 60071008 | 31.982 / 15039392 |

64 static: 29024 → 12976 B; 64 mixed и 1024 mixed около 75%
меньше временных байт на сам descriptor. Реальный redraw сохранил
точные контрольные суммы во всех четырёх процессах:
64 static `392473A7374256DD`, 64 mixed `7DB4179DB2ECE5CC`,
1024 mixed `26627A4D3BE16A92`.
Все проверки actual order/state/crop/arrival/pixels PASS. Отдельный
обычный Headless `VerifyAnimationTimelineAsync` PASS. Обе Release
сборки PASS (0 ошибок, 2 существующих AVLN5001 warnings).
