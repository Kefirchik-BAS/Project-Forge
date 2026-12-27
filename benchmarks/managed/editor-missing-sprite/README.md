# Повторное разрешение отсутствующих спрайтов в редакторе 2D

В текущем viewport `MarkerSize` и `CreateSceneMarkerContent` независимо
вызывают `GetSpriteBitmap` для того же asset path, а выбранный объект
также вычисляет размеры handles. При отсутствии файла
`LoadSpriteBitmap → ProjectSpritePath.Resolve` проверяет атрибуты проекта
и каждого пути, ловит отсутствие файла и возвращает null. Это **не**
добавляется в постоянный кэш ошибок декодирования; следующий redraw
должен вновь обнаружить появившийся ресурс. Поэтому 768 маркеров с тремя
одинаковыми отсутствующими файлами могут повторить одни и те же
неудачные проверки файловой системы тысячи раз за кадр.

Фактический `MainWindow.RenderScene` в Avalonia Headless/Skia, временный
проект, 64 и 1024 видимых объекта:
- repeated: 25% одного действительного PNG, 75% трёх одинаковых
  отсутствующих точных путей;
- unique: тот же PNG и отдельные отсутствующие пути;
- available: все с тем же существующим PNG, прогретый положительный кэш.

Медианы 3 проходов после 2 прогревов, по 4 прямых production redraw.
Измеряем Stopwatch elapsed и managed allocation UI thread, плюс реальные
вызовы `LoadSpriteBitmap` перед `ProjectSpritePath.Resolve` (включая
misses), через test-only счётчик `FORGE_EDITOR_TEST` в обеих сборках.
Это не число syscalls: ptrace/strace недоступен в среде. Deferred
layout/raster вне измерения, не FPS/GPU/полный latency ввода.

Actual marker UUID/order, dimensions/placement, fallback text/image,
Skia pixels, selected UUID, authored scene/history. Файл появляется
**между** RenderScene без сброса кэша, все ссылки на него немедленно
переходят к Image при следующем redraw; удаление fixture с обычным
явным сбросом кэша восстанавливает fallback. Не проверяются внешние
изменения посреди того же синхронного UI redraw (целостное представление
кадра переоценивается при следующем запуске).

## Изменение

Один локальный `SceneSpriteFrame` создаётся после проверки viewport
bounds и перед синхронным обходом маркеров. Передаётся явно только в
marker-size/content и selected handles; **не захватывается** в
отложенном TileMapCanvas, не используется hit-test/ghost/inspector,
resource audit, imports или другие внешние вызовы. Положительный и
существующий постоянный кэш ошибок декодирования по-прежнему проверяются
первыми. В пределах этого кадра только null после `LoadSpriteBitmap`
запоминается как точный unresolved path (Ordinal, размер lazy HashSet
не более 256); после cap новые пути просто снова проверяются. Не
запоминаются bitmap, успешное чтение или исключения. Следующий вызов
RenderScene начинает с пустого frame. Guard — точная ссылка проекта и
версия sprite cache, которая увеличивается при ClearSpriteCache и
инвалидации импортированных ресурсов. Поэтому старый frame не скрывает
изменение проекта/ресурсной версии. На Linux разный регистр пути не
сливается новым отрицательным frame cache.

Одно небольшое обычное WindowSmoke-покрытие проверяет реальное
повторное отсутствие, появление файла в новом кадре, bypass устаревшей
cache revision, exact path/project и bound; тяжёлый benchmark не
входит в обязательный CI. Standalone benchmark явно отписывает
`RunSceneSmoke` перед Show, чтобы обычная оконная проверка не
запускалась в том же процессе, и использует отдельный пустой profile
в каждом Linux процессе.

## Воспроизведение

.NET SDK 10.0.100, Avalonia 12.2.2 Headless/Skia, совместимая Forge ABI,
DejaVu Sans на Linux/Segoe UI на Windows.

```bash
dotnet restore editor/ProjectForge.Editor/ProjectForge.Editor.csproj -p:ForgeEditorTest=true
dotnet build editor/ProjectForge.Editor/ProjectForge.Editor.csproj -c Release --no-restore \
  -p:ForgeEditorTest=true -o out/missing-after
dotnet build benchmarks/managed/editor-missing-sprite/EditorMissingSpriteBenchmarks.csproj -c Release
# Separate empty Linux preferences for each benchmark process:
profile=$(mktemp -d)
export XDG_DATA_HOME="$profile/data" XDG_CONFIG_HOME="$profile/config"
mkdir -p "$XDG_DATA_HOME" "$XDG_CONFIG_HOME"
export FORGE_ABI_LIBRARY_PATH=/absolute/path/libforge_abi.so
export LD_LIBRARY_PATH="$PWD/out/missing-after/runtimes/linux-x64/native${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
dotnet benchmarks/managed/editor-missing-sprite/bin/Release/net10.0/EditorMissingSpriteBenchmarks.dll \
  "$PWD/out/missing-after"
```

Historical exact base: `4d8cbad61a76ba883c29119c90d38183d6e405b3`, tree
`58f5a89f039b7a1fc50daa01038b399ef5393a40`. Базовая сборка — локальный instrumentation-only коммит
`c0a1f4a044c3e463cf206959f3ef917ba46da177` (tree
`c947fc0d432846461a7aaaadb9796db67ea4afe9`): тот же standalone
benchmark, включая отключение обычного smoke handler, и только условный
счётчик loader attempts. В следующем коммите только frame scope,
лёгкая correctness проверка и эти измерения. Для before используйте
именно instrumentation commit, для after — его production child; при
интеграции сохраняйте эквивалентный benchmark/счётчик, не откатывайте
целиком другие файлы редактора.

## Реальные результаты (изолированные A/B/B/A)

Linux, .NET SDK 10.0.100, Release, viewport 897×520. Четыре отдельные
процесса с пустыми отдельными XDG profiles, без обычного Opened-driven
WindowSmoke; одинаковые бинарники шести project dependencies. Ранний
пилот, где обычная проверка окна случайно стартовала вместе с benchmark,
**исключён** из таблицы. Каждая ячейка: ms elapsed / managed B /
фактические loader attempts на один RenderScene.

| Сцена | Этап | До A1 | После B1 | До A2 | После B2 |
| --- | --- | ---: | ---: | ---: | ---: |
| 64 | repeated | 51.730 / 1452588 / 97 | 19.601 / 1132516 / 3 | 24.105 / 1452652 / 97 | 18.276 / 1132516 / 3 |
| 64 | unique | 33.796 / 1452588 / 97 | 24.670 / 1289084 / 48 | 27.597 / 1452588 / 97 | 26.133 / 1289084 / 48 |
| 64 | available | 11.225 / 1070940 / 0 | 16.941 / 1071044 / 0 | 18.524 / 1070940 / 0 | 20.277 / 1071044 / 0 |
| 1024 | repeated | 178.676 / 22920934 / 1537 | 119.761 / 17711718 / 3 | 179.197 / 22922648 / 1537 | 228.876 / 17694740 / 3 |
| 1024 | unique | 264.440 / 22988680 / 1537 | 259.192 / 22120732 / 1280 | 144.783 / 22987908 / 1537 | 133.877 / 22120732 / 1280 |
| 1024 | available | 101.146 / 16884118 / 0 | 98.248 / 16884148 / 0 | 67.625 / 16884108 / 0 | 77.784 / 16884148 / 0 |

Повторяющиеся отсутствующие пути: 97→3 и 1537→3 loader attempts
(96.9% / 99.8% меньше), экономия **320,072–320,136 B** (22.0%) и
**5,209,216–5,227,908 B** (22.7–22.8%) на redraw. В unique control
64: 97→48 и −163,504 B; 1024: 1537→1280 и −867,176–867,948 B
(ограниченный набор 256). В available control как раньше 0 попыток,
аллокации отличаются всего на +104 B / +30–40 B. Время нестабильно
(большой repeated улучшился в первой паре, но ухудшился во второй;
available control также смешан): shared host, GC и планировщик.
Не заявляем устойчивое ускорение CPU/полного UI или FPS/GPU.
Доказаны существенно меньшие actual filesystem-resolution attempts
и managed allocations при неизменной картинке и доступе к ресурсу
в следующем кадре.

Все 4 процесса — PASS, одинаковые checksum:
- 64 repeated `6CFBFC7513D0EC68`, unique `F661794DE6699049`,
  available `C04670E2BBE7C279`;
- 1024 repeated `945988F92297FAE1`, unique `1F9C700AF3344299`,
  available `A95227A835120F1D`.

Actual missing label/image, появление файла в следующем redraw без
сброса кэша, последующее удаление с обычной инвалидацией, порядок,
выбор, scene/history, Skia pixels PASS. Обе Release-сборки editor
с test-only счётчиком (2 существующих AVLN5001, 0 errors), standalone
runner, `git diff --check` PASS. Обычная лёгкая CI-проверка
`VerifyMissingSpriteFrameLookup` скомпилирована; полный WindowSmoke
не запускался внутри standalone benchmark.
