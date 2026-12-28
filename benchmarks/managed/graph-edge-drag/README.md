# Отзывчивость графа: связи при перемещении и изменении размеров карточки

Реальный GraphEditorWindow (Avalonia Headless/Skia), временный проект,
16 и 240 узлов, линейная цепочка с ветвлением true/false.
Измеряется production DrawEdges после **тех же** Canvas.SetLeft/Top
изменений, что выполняет PointerMoved карточки. Не моделирование
рендера и не физический ввод мыши. 40 последовательных перемещений,
3 измерения после 2 прогревов, Stopwatch elapsed и managed allocation
UI thread. Deferred layout/raster вне измерения, не FPS/GPU.

Контроль: точные координаты обоих port anchors/линии, толщина/цвет,
неперехватывающая указатель линия, обратный insertion order под
карточками, selected/armed highlight, resize, удаление связи и
same-count замена связи с другим порядком, Undo с исходным документом,
Skia pixels реального видимого окна. Preview перемещения не изменяет
authored draft/history. Временный проект, без обычного MainWindow
Opened-driven smoke. Чистый XDG profile на процесс.

## Изменение

Раньше любой pointer move/resize пересоздавал все Line controls,
даже когда не изменились ни граф, ни большинство координат. Теперь
`DrawEdges` сначала пробует обновить geometry существующих линий.
Только при точном совпадении ссылки каждого immutable GraphConnection,
валидных карточек/узлов, parent Canvas, количества и обратного painter
index используются прежние линии и актуальные port anchors.
Неподходящий count, topology (в том числе same-count replacement),
неактуальный parent/order или отсутствующая карточка приводят к
прежнему полному redraw. Полный `Refresh` как прежде очищает
cards/lines/layouts и строит их заново. Tag линии содержит её текущую
connection reference, нет дополнительной коллекции или накопления
старых графов; границы исходного graph limit не меняются.
Line сохраняет stroke/thickness/IsHitTestVisible, selection и armed
highlight относятся к карточкам и не изменяются. Документ, runtime,
graph execution, Undo/Redo, сохранение, drag/release/resize handlers
не меняются.

Обычный VerifyGraphMeasuredLayoutAsync лёгкой проверкой подтверждает
сохранение identity/порядка линий при перемещении и восстановлении
карточки, точное восстановление endpoints и неизменность draft/
selection. Тяжёлый benchmark не входит в обязательный CI.

## Воспроизведение

.NET SDK 10.0.100, Avalonia 12.2.2 Headless/Skia, совместимая Forge ABI.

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
dotnet benchmarks/managed/graph-edge-drag/bin/Release/net10.0/GraphEdgeDragBenchmarks.dll \
  "$PWD/out/edge-after"
```

Exact base `177356de4548a9eef5d3ca92401117c4a5a12f35`, tree
`c2e0c050ee6a7853f804ec1d181f6a8e8f31e1a0`. Before — benchmark-only commit
`1a398f00008736fc5810346d7315c999e10268ce` (tree
`e4426497ca1235377347287ba3e790b3be64025d`), без изменения production
DrawEdges; after — его production child. Оба используют тот же
benchmark с actual scroll viewport raster (не весь dialog с случайным
UUID в Node Finder).

## Реальные результаты (A/B/B/A)

Linux, .NET SDK 10.0.100, Release, Avalonia Headless/Skia, окно
1120×750; четыре отдельных процесса, одинаковые бинарники шести
managed project dependencies. Ранний pilot с полным dialog raster
исключён (Node Finder отображает случайный UUID; измеряем точные
пиксели actual scroll viewport). Медианы ms elapsed / managed B.

| Граф | До A1 | После B1 | До A2 | После B2 |
| --- | ---: | ---: | ---: | ---: |
| 16 узлов / 16 связей | 3.248 / 115155 | 0.060 / 3526 | 2.880 / 115155 | 0.060 / 3526 |
| 240 узлов / 240 связей | 11.209 / 1717088 | 6.135 / 46546 | 13.518 / 1694048 | 2.931 / 46546 |

При небольшом графе −111,629 B (−96.94%) на повторный drag redraw;
при 240 связях −1,647,502–1,670,542 B (−97.25–97.29%).
Изолированный production drag redraw в обоих размерах быстрее в обеих
парах, но elapsed на общем хосте различается; не переносим этот
результат на полное обновление графа, физическую Windows/RTX или FPS.
Line controls при движении больше не отсоединяются и не создаются,
по-прежнему проверяются текущие узлы/порты и вычисляются endpoints.

Все 4 процесса PASS, одинаковый checksum:
16 — `009215572621ABC1`, 240 — `87FF7E10201F3BA8`.
Actual endpoints, branch colors, reverse z-order, non-hit behavior,
selected/armed highlight, resize, disconnect и same-count replacement
с Undo, source/history и visible Skia scroll raster PASS. Обе Release
editor сборки (0 errors, 2 существующих AVLN5001 warnings), runner,
`git diff --check` PASS. Лёгкий ordinary CI guard скомпилирован.
