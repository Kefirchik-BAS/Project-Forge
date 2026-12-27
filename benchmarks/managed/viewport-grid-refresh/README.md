# Повторное построение сетки viewport редактора 2D

Проверка реального `MainWindow` в Avalonia Headless/Skia, временный проект,
64 и 1024 видимых authored объекта. Поиск `U`, `Un`, `Unit`, `Unit A`
оставляет тот же список и выделенный UUID. В обычном `RefreshHierarchy`
пересобираются инспектор, маркеры и отдельный `SceneGridCanvas`, хотя
геометрия сетки не зависит от списка, сцены, UUID, ресурсов или инспектора.
Мы отдельно измеряем точный production `RenderSceneGrid` и полный
синхронный `RefreshHierarchy`; deferred layout/composition не включены.
Контроль с изменением pan на каждой итерации проверяет реальную
перестройку геометрии, а не только cache hit. Медиана 3 проходов после
2 прогревов, 80 grid-операций или 8 full refresh на проход; Stopwatch и
managed allocation UI thread. Это не FPS, GPU или latency физического ввода.

Идентичность линий проверяется по координатам и толщине, Skia raster
сетки и viewport — отдельные actual pixels (общий exact checksum).
Проверяются pan, zoom/step, hide/show, восстановление, порядок и идентичность
сущностей, сохранение/сброс selection при фильтре, скрытый и locked маркер,
неизменность authored scene и истории. Возможные задержки общего UI на
облачной машине не следует выдавать за устойчивую экономию времени.

## Изменение

Отдельный `SceneGridCanvas` с `IsHitTestVisible=false` переиспользует
уже построенные линии только при точном совпадении шести входов:
ширина/высота его фактических bounds, show/hide, grid step, camera zoom,
camera offset. При любом изменении используется прежний алгоритм целиком
(включая адаптивный минимальный шаг, положение осей, цвета и толщину).
Ключ — value-type, публикуется только после успешного построения;
нет нового массива линий, геометрии, ресурсов или удерживаемой сцены.
Сами линии уже удерживались отдельным Canvas до следующего redraw.

Не пропускаются `RenderScene`, ресурсы, sprite cache/tint, инспектор,
pinned inspector, selection, collider guides, lock/hidden, hover или
редактирование: при изменении исходных данных они по-прежнему обновляются
прежним путём. Обычный WindowSmoke лёгкой проверкой подтверждает сохранение
identity неизменных grid controls и инвалидирование pan/zoom/step/show,
точное восстановление геометрии и endpoints после реального resize.
Тяжёлый benchmark не включается в Actions.

## Воспроизведение

.NET SDK 10.0.100, Avalonia 12.2.2 Headless/Skia, совместимая Forge ABI,
DejaVu Sans на Linux/Segoe UI на Windows. В отдельной рабочей копии:

```bash
dotnet restore editor/ProjectForge.Editor/ProjectForge.Editor.csproj -p:ForgeEditorTest=true
dotnet build editor/ProjectForge.Editor/ProjectForge.Editor.csproj -c Release --no-restore \
  -p:ForgeEditorTest=true -o out/grid-after
dotnet build benchmarks/managed/viewport-grid-refresh/ViewportGridRefreshBenchmarks.csproj -c Release
export FORGE_ABI_LIBRARY_PATH=/absolute/path/libforge_abi.so
export LD_LIBRARY_PATH="$PWD/out/grid-after/runtimes/linux-x64/native${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
dotnet benchmarks/managed/viewport-grid-refresh/bin/Release/net10.0/ViewportGridRefreshBenchmarks.dll \
  "$PWD/out/grid-after"
```

Базовое сравнение: оставьте тот же test/benchmark, восстановите только
`editor/ProjectForge.Editor/MainWindow.axaml.cs` из точной базы
`dd8940cf57f4e34e78218317c33767bd31d60863` (tree
`48c54079db17ecace9ab3000ddfa1063a1583a29`), соберите Release editor
в `out/grid-before` и запустите обе сборки в порядке A/B/B/A.

## Результаты реального Headless/Skia

Linux, .NET SDK 10.0.100, Release, viewport 897×520, 90 grid controls,
66 scene children для 64 объектов и 1026 для 1024 (включая handles).
Медианы ms / managed bytes на операцию. Измерение времени — Stopwatch
elapsed на UI thread; на общем хосте процесс конкурировал с другими
сборками, поэтому нельзя считать эти цифры гарантированным CPU latency.

| Сцена | Этап | До A1 (ms / B) | После B1 (ms / B) | До A2 (ms / B) | После B2 (ms / B) |
| --- | --- | ---: | ---: | ---: | ---: |
| 64 | grid static | 3.637 / 642527 | 0.000 / 0 | 3.660 / 642524 | 0.000 / 0 |
| 64 | grid pan | 3.071 / 627604 | 10.311 / 627696 | 3.633 / 627604 | 4.997 / 627690 |
| 64 | full refresh | 10.843 / 2009987 | 50.703 / 1367614 | 18.963 / 2009987 | 12.830 / 1367555 |
| 1024 | grid static | 2.967 / 642521 | 0.000 / 0 | 2.765 / 642521 | 0.000 / 0 |
| 1024 | grid pan | 3.918 / 627604 | 3.184 / 627693 | 2.592 / 627604 | 2.772 / 627693 |
| 1024 | full refresh | 102.396 / 20311479 | 120.356 / 19668762 | 118.370 / 20311315 | 146.073 / 19668787 |

A/B/B/A: две сборки, четыре отдельных actual процесса, все PASS.
Неизменная сетка: полностью устранено примерно 642.5 KB managed
аллокаций на вызов и её прежнее построение (время cache hit ниже
точности вывода 0.001 ms, не буквально нулевой elapsed).
В полном синхронном поиске экономия около 642.4 KB на 64 объекта
(−32.0%) и 642.5–642.7 KB на 1024 (−3.16% в плотной сцене).
В контроле с изменением pan сетка действительно перестраивается;
аллокации прежнего пути практически одинаковы (разница ≤92 B, <0.02%).
Время изменяющегося pan и полного refresh **неустойчиво**: малый pan
медленнее в обеих парах, большой pan в одной быстрее и в одной медленнее;
малый full refresh смешанный, большой full refresh медленнее в обеих парах.
Последовательные запуски на общем хосте и различный GC/планировщик между
проходами не позволяют установить причинность; алгоритм перестройки не
изменялся. По этим данным заявляем экономию повторной проекции и памяти
фактического обновления, **не** ускорение полного UI, pan, FPS или GPU.

Exact checksum всех четырёх процессов: 64 — `4BF66BEE59A6AEF7`,
1024 — `8426D514AA1200DF`. Actual line geometry, Skia pixels,
hierarchy records/order, selection exclusion/restoration, visibility,
lock, authored scene/history PASS. Обе Release-сборки editor
(2 прежних AVLN5001 warnings, 0 errors) и отдельный Headless runner PASS;
обычный лёгкий CI guard скомпилирован, полный WindowSmoke не запускался
локально. `git diff --check` PASS.
