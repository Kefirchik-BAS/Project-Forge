# Редактор: пакетное обновление ресурсов языка

`EditorLocalization.Apply` публиковал тысячи отдельных ключей в
`Application.Resources`. На открытых окнах каждый ключ приводил к
событию ResourcesChanged и повторному разрешению DynamicResource.
На фактическом старте редактора за одно переключение измерено 3667
уведомлений. Это объясняет значительную цену проверок диалога и F5,
в которых язык меняется несколько раз.

Готовый словарь строится вне дерева, затем публикуется одним локальным
merged provider. Порядок Dialogs → XAML values прежний, как и ключи,
значения и выбор RU/EN. Если корневой словарь уже содержит совпадающий
ключ, он обновляется по прежней семантике (direct выше merged).
Локализованный provider занимает высший merged-приоритет; если после
него добавили сторонний ресурс, новый provider сначала добавляется,
а прежний собственный удаляется. Прочие ключи, кисти и сторонние
providers не заменяются. После переключения остаётся один собственный
актуальный словарь, не коллекция старых языков.

## Реальный вход и контроль

.NET SDK 10.0.100, Release, Avalonia Headless 12.2.2/Skia, Linux.
Используются фактический MainWindow, его ApplyLanguage (тот же метод
обработчиков выбора языка) и EditorLocalization.Apply, а также открытое
вложенное модальное окно с DynamicResource. Это не физический клик.
Измеряются синхронное elapsed, managed bytes UI thread и количество
реальных Application.ResourcesChanged. Layout и raster вне stopwatch.

В тесте специально добавлены существующий direct ключ WelcomeTitle,
поздний merged provider с конкурирующим ButtonCreate, независимые
direct/merged ключи и исходная кисть ForgeAccent. Оба языка должны
дать точный текст главного и вложенного окна, одинаковые значения
ресурсов, сохранить эти сторонние ресурсы и идентичность кисти.
Проверяется полный SHA256 строковых ключей/разрешённых значений
(с учётом merged словарей), initial Apply, число provider после
повторного переключения, SHA256 реальных Skia pixels вложенного
видимого modal panel. Обычный Opened smoke в этом runner отключён.

Точная база `552bb8c9ed0e07dc05b0d429bedc9df4e4106044`,
tree `544376572ee4ab4a720e75174fe1989814c6bfdf`;
production-кандидат `7bbc05d6ff2b2d8d96d5962cbff14925c094f62a`
(tree `9772ba8ab1a27ece037b9c210d8a01ab876641ff`),
runner `5a26bee363adcdb50f175d3d863334449a7f057b`
(tree `29ee47887cfe1507060825705081626dc34eb912`).
В каждом варианте собрать соответствующий редактор с ForgeEditorTest=true,
использовать один и тот же benchmark runner и чистый XDG profile.

```bash
dotnet restore editor/ProjectForge.Editor/ProjectForge.Editor.csproj -p:ForgeEditorTest=true
dotnet build editor/ProjectForge.Editor/ProjectForge.Editor.csproj -c Release --no-restore \
  -p:ForgeEditorTest=true -o out/after
dotnet build benchmarks/managed/editor-language-switch/EditorLanguageSwitchBenchmarks.csproj -c Release
profile=$(mktemp -d)
export XDG_DATA_HOME="$profile/data" XDG_CONFIG_HOME="$profile/config" XDG_CACHE_HOME="$profile/cache"
mkdir -p "$XDG_DATA_HOME" "$XDG_CONFIG_HOME" "$XDG_CACHE_HOME"
export LD_LIBRARY_PATH="$PWD/out/after/runtimes/linux-x64/native${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
dotnet benchmarks/managed/editor-language-switch/bin/Release/net10.0/EditorLanguageSwitchBenchmarks.dll "$PWD/out/after"
```

## Измерения A/B/B/A

Четыре отдельных процесса; актуальные окна, одинаковый runner.
Elapsed ms / managed bytes на переключение с вложенным modal:

| Вход | A1 до | B1 после | B2 после | A2 до |
| --- | ---: | ---: | ---: | ---: |
| MainWindow.ApplyLanguage EN | 23103.838 / 333767392 | 343.456 / 1179760 | 107.860 / 1179760 | 14513.671 / 333767392 |
| EditorLocalization.Apply RU | 16521.803 / 333229968 | 50.799 / 666928 | 46.789 / 666928 | 9502.783 / 333229968 |

В обоих контрольных и обоих новых процессах: 3667 → 3 уведомления
(включая намеренное обновление direct collision), около 332,6 MB
меньше временных аллокаций у MainWindow (−99,65%) и 332,6 MB у
прямого Apply (−99,80%). Времена на общем хосте колеблются; обе пары
сильно быстрее, но не используются как прогноз физической Windows
или FPS. В отдельном первоначальном замере welcome без добавленного
modal старый direct Apply EN/RU 25,926/42,874 с, фактический
MainWindow.ApplyLanguage EN/RU 14,135/15,346 с (3667 событий каждый).

Все четыре процесса PASS. SHA256 одинаковые между версиями:

- Initial resources: `638DEC2932F4A6FB071DE69297F802F46BD9B90904927D22031DE53F40560061`
- EN resources: `160834FD48465ED76424CEAEE825EB6DE4E85CADB7F0D741AD174CF5C3E29CB5`
- RU resources: `443AA37117ECAF77733592C95C5287A1279E4233F6B58D096202759C0E5A55C7`
- EN Skia: `5ACC25A46860E3CACFF39A5657D14133D40F720474BC8892FE0A73FFB0AC3848`
- RU Skia: `E0EC357A34962C26E952F87594C5B2925890C8B3AB6FCCF38B0843E327100CF1`

Сборка кандидата PASS (0 ошибок, 2 существующих AVLN5001 warnings).
Без изменения обычных smoke-методов дополнительно реально выполнены
в отдельных Headless desktop-lifetime процессах с Box2D:
`VerifyExistingDialogueTextAsync` PASS 7,080 с,
`VerifySample2DAsync` PASS 4,142 с. Это реальные существующие
проверки F5, экспортированного OpenGame, графовых диалогов,
масок, кириллицы и проверенного сохранения; тесты не сокращены.
Контрольная диагностическая сборка добавляла только Stopwatch
(не интегрируется): соответствующие этапы 43,765 и 105,314 с,
в том числе F5 startup/glyphs 97,924 с, ExportGameAsync всего 0,088 с.
Изначальная локальная проверка диалога без захвата экрана PASS 42,810 с.
Сравнение длительности smoke ориентировочное, так как хост/порядок
процессов различались. Именно notification/alloc и точные hashes
выше являются воспроизводимым A/B; Windows CI остаётся отдельной
проверкой. Никаких изменений таймаутов или отключения тестов.
