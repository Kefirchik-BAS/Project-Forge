# Команда преобразования ветви 2D: отзывчивость иерархии

Реальный MainWindow, Avalonia Headless/Skia, временный проект, 64 и 1024
authored объекта (8/64 корней, по 8/16 записей). Все записи присутствуют
в иерархии и фактически видимы в viewport (ResetHistory очищает hidden
flags): 66/1026 canvas children с handles. Измеряется
production RefreshHierarchyTransformAction отдельно и полный
RefreshHierarchy при смене выбранного корня; контроль с locked
потомком. Два прогрева, медиана трёх проходов, 40 вызовов eligibility
или 6 полных обновлений; Stopwatch elapsed и managed allocations UI
thread, deferred layout/composition/raster вне измерений.
Не заявляем FPS/GPU или физический latency.

Проверки: фактическая enabled-команда для корня, листа, заблокированного
потомка, другой ветви; выбранный UUID, точный порядок
и identity записей, authored scene/history, actual viewport Skia
pixels. Standalone benchmark отписывает RunSceneSmoke перед Show.
Каждый Linux процесс запускается с отдельным чистым XDG data/config profile;
для повторных запусков используется writable font cache.

## Изменение

При каждом selection refresh обновляется доступность команды
преобразования всей ветви. Раньше она повторно строила и валидировала
полную иерархию через `HierarchyTransformTargets → SceneHierarchy2D.Subtree
→ TreeRows`, даже при неизменных validated records. Для большого дерева
(существующий projection cache от 128 строк), только если
`MatchesHierarchyProjection` подтверждает тот же массив и точные
ссылки всех записей и нет locks, заранее вычисленный набор parent UUID
достаточен: на существующем валидированном дереве у родителя есть
потомок. Small/flat/stale/locked или group paths используют прежний
расчёт. Само действие по-прежнему полностью разрешает/валидирует
ветвь и проверяет locks перед и после диалога. Нет нового кэша,
изменения документов или пропуска viewport/inspector.

Обычный WindowSmoke лёгкой проверкой подтверждает parent/leaf,
locked descendant и замену записи внутри того же массива с ещё
устаревшей проекцией; отдельные существующие тесты выполняют
сам actual branch transform с hidden/inactive/locked descendants.
Тяжёлый benchmark не входит в обязательный CI.

## Воспроизведение

.NET SDK 10.0.100, Avalonia 12.2.2 Headless/Skia, совместимая Forge ABI.
```bash
dotnet restore editor/ProjectForge.Editor/ProjectForge.Editor.csproj -p:ForgeEditorTest=true
dotnet build editor/ProjectForge.Editor/ProjectForge.Editor.csproj -c Release --no-restore \
  -p:ForgeEditorTest=true -o out/action-after
dotnet build benchmarks/managed/hierarchy-action-refresh/HierarchyActionRefreshBenchmarks.csproj -c Release
profile=$(mktemp -d)
export XDG_DATA_HOME="$profile/data" XDG_CONFIG_HOME="$profile/config" XDG_CACHE_HOME="$profile/cache"
mkdir -p "$XDG_DATA_HOME" "$XDG_CONFIG_HOME" "$XDG_CACHE_HOME"
export FORGE_ABI_LIBRARY_PATH=/absolute/path/libforge_abi.so
export LD_LIBRARY_PATH="$PWD/out/action-after/runtimes/linux-x64/native${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
dotnet benchmarks/managed/hierarchy-action-refresh/bin/Release/net10.0/HierarchyActionRefreshBenchmarks.dll \
  "$PWD/out/action-after"
```

Exact base `9f6cf093b7b5e7d855ca2fc980b46c4e8747b38b`, tree
`a2fd26fd5c4a372d164bc529f33f3c6c014e9218`. Before — benchmark-only commit
`674aca9eaf60df94d10e02c658fa4c744e6aabe7` (tree
`60c5a17c558ed10a9610c043d44ed01f0aaaa017`), без изменения production
eligibility; after — его production child. После squash локальный
benchmark-only SHA может быть недоступен: для повторения возьмите отдельный
checkout с текущим benchmark и восстановите только
`editor/ProjectForge.Editor/MainWindow.HierarchyTransform.cs` из точной базы
`9f6cf093…`, затем соберите before с теми же зависимостями; не откатывайте
другие редакторские файлы и не изменяйте рабочий проект.

## Реальные результаты (A/B/B/A)

Linux, .NET SDK 10.0.100, Release, viewport 897×520; четыре отдельных
Headless/Skia процесса без обычного Opened-driven WindowSmoke.
Одинаковые бинарники шести project dependencies. A1 сообщал
Fontconfig о недоступном writable cache при старте; остальные запуски
использовали writable XDG cache. Точный raster/порядок не изменился.
Медианы ms elapsed / managed B на операцию.

| Сцена | Этап | До A1 | После B1 | До A2 | После B2 |
| --- | --- | ---: | ---: | ---: | ---: |
| 64 | eligibility | 0.369 / 45080 | 0.310 / 45080 | 0.339 / 45080 | 0.296 / 45080 |
| 64 | full parent selection | 74.560 / 2364654 | 78.241 / 2364612 | 78.213 / 2364612 | 65.239 / 2364701 |
| 64 | locked descendant | 70.357 / 2466956 | 111.977 / 2466981 | 122.678 / 2466981 | 77.954 / 2466708 |
| 1024 | eligibility | 1.972 / 709608 | 0.001 / 0 | 1.810 / 709608 | 0.002 / 0 |
| 1024 | full parent selection | 224.230 / 27666232 | 213.823 / 26956189 | 217.920 / 27666753 | 221.694 / 26956166 |
| 1024 | locked descendant | 231.643 / 29256926 | 289.441 / 29257625 | 244.976 / 29256973 | 176.529 / 29256781 |

В валидированном неизменном большом дереве без locks команда:
709,608 B → 0 B и 1.810–1.972 → 0.001–0.002 ms изолированного пути.
Полное синхронное переключение selected parent экономит
710,043–710,587 B (≈2.57% в плотной сцене). Small branch eligibility
точно прежние 45,080 B; full small allocation ±89 B; lock controls
сохраняют прежнее построение (разница ≤699 B на большой сцене).
Времена полного обновления/locked control колеблются; нет доказанного
ускорения полного UI/input latency, GPU или FPS, нет утверждения о
физической Windows/RTX. Выигрыш — доказанное устранение повторной
проекции и managed allocation фактического выбранного parent.

Все четыре actual процесса PASS с одинаковыми checksum:
64 — `4D19A48288F84950`, 1024 — `1976FD2D73ED5A67`.
Выбранный/лист/locked descendant/другая ветвь, authored scene/history,
точный порядок и идентичность записей, Skia pixels — PASS.
Обе Release editor сборки (2 прежних AVLN5001 warnings, 0 errors),
standalone runner, `git diff --check` PASS; лёгкий ordinary CI guard
скомпилирован.
