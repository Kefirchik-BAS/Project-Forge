# Фиксированная палитра маркеров редактора 2D

Реальный MainWindow, временный проект, Avalonia Headless/Skia. В viewport
64 или 1024 authored объекта, около 25% — действительные спрайты (один
локальный PNG), остальные — подписи; есть disabled, material tint,
missing asset, выбор/lock. Все объекты видимы, фактическое построение
Border/TextBlock/Image и прежнего painter order. Измеряем
`RenderScene` без изменения сцены, тот же `RenderScene` при
изменяющемся selected UUID/lock и полный синхронный `RefreshHierarchy`
при вводе `U`, `Unit`, `Unit A` с сохранённым выбором. Медиана 3 проходов
после 2 прогревов, 6 операций на проход; Stopwatch elapsed и
managed allocation UI thread, deferred layout/raster вне измерения.
Это не физический FPS, GPU или latency пользовательского ввода.

Контроль: точные RGBA/opacity/placement/rotation, UUID order, text/image
тип, Skia pixels actual SceneCanvas, выбранный/locked/disabled цвет,
material tint, hide/show, появление ранее отсутствовавшего PNG с тем же
asset path, повторный fallback после удаления fixture, pan/zoom и
восстановление. Authored scene и Undo/Redo неизменны. Только временные
синтетические файлы. Никаких пропусков viewport, inspector, bitmap cache,
resource loading, selection, material и transform update.

## Изменение

Раньше каждый marker Border создавал две mutable `SolidColorBrush` для
неизменных цветов, а fallback TextBlock — ещё одну. Теперь восемь
фиксированных ARGB значений представлены общими
`ImmutableSolidColorBrush`. При каждом redraw по-прежнему вычисляются
selected/disabled/locked и выбираются те же brush colors; создаются
новые контролы, их children/transform, вычисляются размеры и порядок.
Материалы с произвольным RGB и opacity, additive image, bitmap/tint,
missing-file retry, collider/handles и inspector не изменены. Это не
кэш сцены или визуальных контролов и не удерживает ресурсы проекта.
Обычный WindowSmoke проверяет два actual selected placeholder: точные
цвета, общие immutable brush identities, разные Border/TextBlock.
Тяжёлый benchmark не входит в обязательный CI.

## Воспроизведение

.NET SDK 10.0.100, Avalonia 12.2.2 Headless/Skia, совместимая Forge ABI,
DejaVu Sans на Linux/Segoe UI на Windows. В отдельной рабочей копии:

```bash
dotnet restore editor/ProjectForge.Editor/ProjectForge.Editor.csproj -p:ForgeEditorTest=true
dotnet build editor/ProjectForge.Editor/ProjectForge.Editor.csproj -c Release --no-restore \
  -p:ForgeEditorTest=true -o out/palette-after
dotnet build benchmarks/managed/editor-marker-palette/EditorMarkerPaletteBenchmarks.csproj -c Release
export FORGE_ABI_LIBRARY_PATH=/absolute/path/libforge_abi.so
export LD_LIBRARY_PATH="$PWD/out/palette-after/runtimes/linux-x64/native${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
dotnet benchmarks/managed/editor-marker-palette/bin/Release/net10.0/EditorMarkerPaletteBenchmarks.dll \
  "$PWD/out/palette-after"
```

Историческая измеренная пара: точная база
`c9c49b0748b5c71e1e3626b7a51daf201db1e11a` (tree
`c4b5788586923e8fafb02037b04f02b80d80f58e`) и локальный кандидат
`f14f3b6d9671babfbdb8a59ecb8b91a8447076a9` (tree
`8c3f42ca5fea2eb96dce3d0cc40d1de821909e89`), одинаковый benchmark
и зависимости. После интеграции production change находится в
`f367ef3e61156deb3cd84ade213acd1d4a954825`. Для новой изолированной пары
на **этом** интегрированном дереве соберите after; в отдельной копии
того же коммита обратите только production diff палитры, не откатывая
другие изменения MainWindow и не удаляя benchmark:

```bash
git show --format= f367ef3e61156deb3cd84ade213acd1d4a954825 --   editor/ProjectForge.Editor/MainWindow.axaml.cs | git apply -R
dotnet build editor/ProjectForge.Editor/ProjectForge.Editor.csproj -c Release --no-restore   -p:ForgeEditorTest=true -o out/palette-before
```

Запускайте before/after по одному, в порядке A/B/B/A. Это способ
повторить эксперимент на интегрированном дереве, а не утверждение,
что приведённые ниже historical measurements уже сделаны на нём.
Не восстанавливайте целиком старый MainWindow: между базой и интеграцией
в нём также появилось включение новой игровой заготовки.

## Реальные результаты (две пары A/B/B/A)

Linux, .NET SDK 10.0.100, Release, viewport 897×520; 15 images /
49 labels на 64 объектах, 255 images / 769 labels на 1024. Медианы ms /
managed bytes на операцию. Обе сборки используют идентичные бинарные
зависимости; пересобран editor с тем же benchmark.

| Сцена | Этап | До A1 (ms / B) | После B1 (ms / B) | До A2 (ms / B) | После B2 (ms / B) |
| --- | --- | ---: | ---: | ---: | ---: |
| 64 | RenderScene | 9.560 / 1213749 | 7.590 / 1104674 | 8.169 / 1213706 | 12.008 / 1104674 |
| 64 | dynamic selection/lock | 7.494 / 1203416 | 8.391 / 1094384 | 9.339 / 1203416 | 12.715 / 1094384 |
| 64 | full refresh | 12.458 / 1358572 | 8.724 / 1249540 | 11.368 / 1358572 | 12.183 / 1249540 |
| 1024 | RenderScene | 215.325 / 19033317 | 154.032 / 17298045 | 150.521 / 19033364 | 168.219 / 17298045 |
| 1024 | dynamic selection/lock | 125.000 / 18999944 | 147.907 / 17264678 | 105.662 / 18999944 | 146.657 / 17264672 |
| 1024 | full refresh | 139.614 / 19364644 | 173.987 / 17629620 | 123.548 / 19364817 | 159.214 / 17629617 |

В прямом actual viewport redraw: −109,032–109,075 B (−9.0%) для 64 и
−1,735,272–1,735,319 B (−9.12%) для 1024. При смене selection/lock:
−109,032 B и −1,735,266–1,735,272 B, соответственно.
В полном synchronous refresh: −109,032 B (−8.0%) /
−1,735,024–1,735,200 B (−8.96%). Аллокации повторяемы; wall time —
нет: direct redraw и малый full refresh смешанные, dynamic selection/lock
на обеих сценах и плотный full refresh медленнее в обеих парах.
Stopwatch elapsed на общем хосте зависит от GC/планировщика и других
сборок; причинность не установлена. Это **не подтверждение ускорения
всего UI, динамических редактирований, CPU latency, FPS или GPU**,
и не подтверждение отсутствия latency-регрессии на физической Windows.
Выигрыш — доказанная устранённая managed аллокация при том же выводе
и актуальных данных.

Все четыре actual процесса PASS с одинаковыми checksum:
64 — `7D3698FD006C97A3`, 1024 — `DFE76905B905B3FB`.
Marker palette, position/rotation/opacity, actual Skia canvas, порядок,
selection/lock/hide, material tint, появление и восстановление missing
sprite, scene/history — PASS.
Обе Release editor сборки (2 прежних AVLN5001 warnings, 0 errors),
standalone Headless runner, `git diff --check` — PASS. Обычная лёгкая
CI-проверка скомпилирована, полный WindowSmoke локально не запускался.
Приёмка большого редактора остаётся отдельной: этот fixture проверяет
до 1024 видимых authored objects, синхронные пути без deferred
layout/composition и не задаёт максимальную ёмкость редактора.
Физическая Windows/RTX-проверка и реальная отзывчивость при серии
вводов/панорамировании необходимы отдельно (не выводятся из таблицы).
