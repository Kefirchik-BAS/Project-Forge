# CPU/аллокации трассы графовых событий в 2D F5

Для измерения используется существующий реальный сценарий `tint-cache-f5`:
Visual Logic таймер с цепочкой AddInt/SetTint на каждом фиксированном тике
меняет 8 или 120 цветов. Малый event выполняет 18 узлов, плотный — 242.
Работает настоящая native-backed 2D сцена и программное окно F5/Avalonia
Headless/Skia, actor движется, кадр сохраняет точные пиксели и порядок.
Плотный контроль — те же 241 видимый объект без графа. Существующий runner
теперь отдельно измеряет аллокации `update+snapshot`, а также изолированное
`graph-only` исполнение того же скомпилированного графа: реальный Timer/FireTimer,
200 событий за прогон, три прогрева, медиана пяти проходов, checksum порядка
trace/команд, предыдущий trace/Commands не изменяются последующим событием.
Результат `Dispatch` всегда продолжает публиковать независимый массив UUID.

## Оптимизация

Бюджет Dispatch ограничен 256 узлами. Временный `List<Guid>` на каждое событие
и его растущие backing arrays заменены локальным стековым буфером до 4 KiB;
после успешного исполнения публикуется точный независимый массив UUID.
Проверка бюджета до записи и последовательность узлов прежние; нет общей
mutable scratch между вызовами. Результат создаётся до публикации транзакции
переменных/сессии, как раньше. Команды, функции, диагностика, ошибки и
семантика графа не меняются. Видимые кадры и старые immutable snapshots
проверяются существующим графовым сценарием.

## Воспроизведение

.NET SDK 10, совместимая собранная ABI Forge (`libforge_abi.so`/`forge_abi.dll`),
Avalonia Headless 12.2.2, на Linux установлен DejaVu Sans. Пример Linux:

```bash
dotnet restore editor/ProjectForge.Editor/ProjectForge.Editor.csproj -p:ForgeEditorTest=true
dotnet build editor/ProjectForge.Editor/ProjectForge.Editor.csproj -c Release --no-restore \
  -p:ForgeEditorTest=true -o out/trace-f5-after
dotnet build benchmarks/managed/tint-cache-f5/TintCacheF5Benchmarks.csproj -c Release
export FORGE_ABI_LIBRARY_PATH=/absolute/path/libforge_abi.so
export LD_LIBRARY_PATH="$PWD/out/trace-f5-after/runtimes/linux-x64/native${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
dotnet benchmarks/managed/tint-cache-f5/bin/Release/net10.0/TintCacheF5Benchmarks.dll \
  "$PWD/out/trace-f5-after"
```

Для сопоставления в **отдельной копии** рабочего дерева оставьте тот же
benchmark/test и восстановите `GraphInstance.cs` из точной базы
`14ac73c6d77eee0cd9b2730ca228b32f6756a2ad`, затем соберите соответствующий
Release editor вместе с зависимостями в `out/trace-f5-before`. Запустите
before/after по два раза с обратным порядком на одной ОС/SDK/ABI. Checksum
F5/pixel и graph-only trace/commands должны совпасть. Измеряется elapsed CPU
по Stopwatch (включая ожидание планировщика) и managed bytes на поток,
не FPS и не GPU/RTX 3080. В CI нет жёстких временных порогов.

## Измеренные результаты

Linux x64, .NET SDK 10.0.100, нативная ABI без необязательных физических
зависимостей, Avalonia 12.2.2 Headless/Skia. Две пары Release-сборок в порядке
до/после/после/до; каждый прогон содержит прежние 40 кадров F5, а отдельно
200 graph-only событий. Медиана пяти проходов после трёх прогревов.

| Сценарий | Узлов trace | Graph-only, мс/event, пара 1 | Graph-only, мс/event, пара 2 | Alloc graph-only, B/event (до → после, обе пары) | Graph checksum |
|---|---:|---:|---:|---:|---|
| Малый | 18 | 0.004934 → 0.003382 | 0.004323 → 0.004773 | 5528 → 4440 | `0FABA6E64340FFA1` |
| Плотный | 242 | 0.030271 → 0.029767 | 0.029628 → 0.029423 | 81152 → 72824 | `6A9DCDFD838D9261` |

| F5-сценарий | update+snapshot, мс, пара 1 | update+snapshot, мс, пара 2 | Update alloc, B/frame (до → после, обе пары) | F5/pixel checksum |
|---|---:|---:|---:|---|
| Малый 17 entities/8 tint | 0.051 → 0.186 | 0.068 → 0.058 | 7608 → 6520 | `1AE13208205DF607` |
| Плотный 241 entities/120 tint | 0.319 → 0.322 | 0.326 → 0.299 | 107488 → 99160 | `BDB2D374B38FACEE` |
| Контроль без графа, 241 entities | 0.081 → 0.111 | 0.117 → 0.120 | 2272 → 2272 | `EDCCF03260B31666` |

Устойчивая экономия 1088 B/event для 18 узлов (−19.7%) и 8328 B/event для
242 узлов (−10.3%); в реальном F5 ровно та же разница на кадр с одним таким
timer event. В контроле без графа аллокации обновления неизменны. Все пять
checksum совпали во всех четырёх запусках; независимость ранее опубликованных
trace/Commands и кадров, реальные tint/pixel и painter order прошли.
Время исполнения графа мало и варьируется, особенно малый event; не заявляем
устойчивое ускорение CPU всего кадра или FPS. Улучшение измерено прежде всего
в уменьшении управляемых аллокаций при сохранении точного результата.

Обе Release-сборки editor и runner прошли (существующие предупреждения
Avalonia Watermark). Portable EditorHistory Release (`-m:1`) и запуск DLL
прошли с кодом 0, включая существующие Visual Logic тесты транзакций,
бюджетов, таймеров, функций и ошибок. Новый benchmark выполняется отдельно
на реальном native-backed F5; никаких временных порогов в CI.
