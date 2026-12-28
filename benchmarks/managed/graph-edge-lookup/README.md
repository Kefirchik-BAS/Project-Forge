# Граф: проверка узлов при перемещении карточек

При обновлении геометрии уже сохранённых линий `TryGetEdgePoints`
проверял наличие двух узлов через `SceneGraphDraft.Find` на каждую
связь. Find выполняет FirstOrDefault с замыканием и линейным поиском.
В одном синхронном `DrawEdges` для менее чем 32 связей используется
линейная проверка без замыкания; для больших графов — локальный HashSet
UUID текущего документа. Он не сохраняется между вызовами. Для
сменившегося документа остаётся прежняя проверка живого draft.
Пересоздание линий при изменении источника, порядок вставки, parent Canvas,
актуальные карточки, port anchors, selected/armed highlight и undo
не меняются. Лимиты графа прежние (256 узлов/512 связей).

## Воспроизведение

Точная база PR #495 `7ed8ef1101e2548efc39a299dd8440be51f35aaf`,
tree `11d4dcef8b0992ce80ed0c6a0df742398324a8fd`.
Контроль содержит только тестовый benchmark
`421c3a1796fc141206301715a2762d081f51ab6d` (tree
`778a94beed02c31e4f519f4a30aab880c3afcc6b`);
изменение production и обычный smoke —
`3be33b25ba6695863bb755ecedc59efd70e2a4d3` (tree
`74b98d783242559c4a33bff9f31681a58b81a7f9`).
Эти версии восстановлены после сброса workspace; ниже свежие измерения,
не приписанные утраченной исторической версии.

Используется существующий реальный
[GraphEdgeDragBenchmarks](../graph-edge-drag/README.md).
В каждой версии собрать Release редактор с `ForgeEditorTest=true`;
тот же runner, совместимая Forge ABI, отдельный чистый XDG-профиль
на каждый процесс. Например:

```bash
dotnet restore editor/ProjectForge.Editor/ProjectForge.Editor.csproj -p:ForgeEditorTest=true
dotnet build editor/ProjectForge.Editor/ProjectForge.Editor.csproj -c Release --no-restore \
  -p:ForgeEditorTest=true -o out/edge-after
dotnet build benchmarks/managed/graph-edge-drag/GraphEdgeDragBenchmarks.csproj -c Release
profile=$(mktemp -d)
export XDG_DATA_HOME="$profile/data" XDG_CONFIG_HOME="$profile/config" XDG_CACHE_HOME="$profile/cache"
mkdir -p "$XDG_DATA_HOME" "$XDG_CONFIG_HOME" "$XDG_CACHE_HOME"
export FORGE_ABI_LIBRARY_PATH=/absolute/path/libforge_abi.so
export LD_LIBRARY_PATH="$PWD/out/edge-after/runtimes/linux-x64/native${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
dotnet benchmarks/managed/graph-edge-drag/bin/Release/net10.0/GraphEdgeDragBenchmarks.dll "$PWD/out/edge-after"
```

Actual GraphEditorWindow, 16/240 узлов и столько же связей,
40 перемещений карточки, 2 прогрева, медиана 3 замеров.
Измеряется production DrawEdges после Canvas.SetLeft/Top, как в
PointerMoved, а не физический ввод мыши. Deferred layout и Skia raster
вне измерения времени. Отдельная диагностика после замера проверяет
тот же набор endpoint UUID через Find (0), линейный проход (1), локальный
set (2). Не FPS, не профиль GPU, не общая отзывчивость GUI.

## Свежие реальные измерения A/B/B/A

Linux, .NET SDK 10.0.100, Release, Avalonia Headless 12.2.2/Skia,
1120×750, default JIT; шесть managed project dependencies
побайтно одинаковы. Медианы elapsed ms / managed bytes на redraw:

| Граф | A1 до | B1 после | B2 после | A2 до |
| --- | ---: | ---: | ---: | ---: |
| 16 | 0.064 / 3526 | 0.062 / 454 | 0.079 / 454 | 0.074 / 3526 |
| 240 | 4.222 / 46546 | 1.084 / 8786 | 0.603 / 8786 | 1.255 / 46546 |

Аллокации −87,1% при 16 связях, −81,1% при 240 в обеих парах.
Dense DrawEdges быстрее в обеих парах, но абсолютное elapsed
различается на общем хосте; малый граф elapsed практически одинаков
с небольшими колебаниями. О переносе этого выигрыша на весь UI,
Windows/RTX или FPS вывода нет.

Отдельная проверка endpoint membership (240; ms / bytes на проход):

| Процесс | Find | Linear | Set |
| --- | ---: | ---: | ---: |
| A1 | 0.331 / 46080 | 0.163 / 0 | 0.015 / 8320 |
| B1 | 0.538 / 46080 | 0.162 / 0 | 0.011 / 8320 |
| B2 | 0.440 / 46080 | 0.129 / 0 | 0.015 / 8320 |
| A2 | 0.129 / 46080 | 0.152 / 0 | 0.012 / 8320 |

В малом графе Find стабильно 3072 B, линейный проход 0 B,
set 592 B; поэтому порог не заставляет маленькую схему выделять
коллекцию. Все 4 процесса PASS: одинаковые checksum 16 —
`1FE872F925DD9EE0`, 240 — `69E09D3A0B6C2F5C`; точные Skia
pixels видимого scroll viewport и координаты/цвета/порядок.
Проверены движение, resize, topology disconnect, same-count replacement,
Undo, исходный документ/история, selection/armed, неактивный hit test
линий. Подмена узла в массиве при оставшейся карточке удаляет
соответствующие связи; восстановление возвращает точные endpoints.
Обычный `VerifyGraphMeasuredLayoutAsync` с лёгкой stale-node проверкой
фактически выполнен в отдельном Headless процессе, PASS. Тяжёлый
benchmark не добавлен в обязательный CI. Обе сборки PASS
(2 существующих AVLN5001 warnings, 0 errors).
