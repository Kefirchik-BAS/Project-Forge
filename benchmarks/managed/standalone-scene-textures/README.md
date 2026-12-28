# Бюджет декодированных текстур в самостоятельной 2D-игре

Каждая сцена может укладываться в штатный лимит 256 MiB, но до
исправления `RuntimePreviewWindow.ReplaceWorld` сохранял декодированные
источники предыдущих сцен. Новый уровень мог потерять изображения,
поскольку старые текстуры занимали бюджет; отклонённые пути ещё и
оставались в negative cache до закрытия окна.

Кандидат освобождает текстуры при смене UUID уровня: сначала прежние
world visuals (в том числе TileMap и sprite visual pool), затем старые
HUD-контролы/привязки, производные tint и декодированные источники.
Повтор того же уровня/чекпоинта сохраняет уже декодированные ресурсы.
Закрытие окна также отсоединяет HUD перед штатным освобождением.
Лимит, разрешённые форматы, графовые события, игровой мир, сохранения,
порядок отрисовки и физика не изменены. Это программный 2D путь
самостоятельного окна, не измерение физического GPU.

## Реальное воспроизведение

Точная база `a73084589e4c75024c4e14895f808842bb14bd61`, tree
`6992adbe6aa39e5da6aeae357a96ad6b27c2838d`. Контрольный commit
`389300198e4baf90bb2a1af869c37aa5aaad8b38` (tree
`b4f47e76be43d7b0def710d0b587dccea17f9fcf`) изменяет только тест и
изолированный runner. Кандидат production/ordinary smoke
`17fb900ea82625050794dbce1c30c3dc0ae4bd5f` (tree
`c44b968166593228019ea4b16f3d2bd284549cc0`).

Runner создаёт временные шесть PNG 4096×4096, две сцены по два
world sprite (в том числе tint) и один HUD image из независимых
файлов. Каждый уровень требует 201326592 B (192 MiB) исходных
декодированных текстур. Используются настоящий ExportGameAsync
(временная тестовая заглушка launcher/runtime manifest) и реальный
RuntimePreviewWindow.OpenGame, тот же вход, что у Game.exe.
Graph HUD button действительно меняет уровень во время работы
standalone. Сначала определяется эталон B с отдельным экспортным
entry, затем A → B, retry B, B → A → B; контроль world/HUD pixels
через Skia RenderTargetBitmap, painter order, cached source bytes,
отсутствие stale negative entries, identity источников при retry,
освобождение кеша при close, точные bytes exported Data.
PNG генерируются, в репозиторий не добавляются. Тяжёлый runner
не является обязательным CI. В существующем обычном Box2D portal
smoke уже проверяется HUD-only image второго уровня; лёгкое
дополнительное утверждение проверяет, что после возврата в первый
уровень этот старый источник больше не занимает decoded budget.

.NET 10.0.100, Avalonia Headless 12.2.2/Skia, Release, Linux,
совместимая Forge ABI (проверялось с Box2D). Каждый процесс в чистом
XDG профиле. Нужны сборки baseline/candidate с ForgeEditorTest=true.

```bash
dotnet restore editor/ProjectForge.Editor/ProjectForge.Editor.csproj -p:ForgeEditorTest=true
dotnet build editor/ProjectForge.Editor/ProjectForge.Editor.csproj -c Release --no-restore \
  -p:ForgeEditorTest=true -o out/after
dotnet build benchmarks/managed/standalone-scene-textures/StandaloneSceneTexturesBenchmarks.csproj -c Release
profile=$(mktemp -d)
export XDG_DATA_HOME="$profile/data" XDG_CONFIG_HOME="$profile/config" XDG_CACHE_HOME="$profile/cache"
mkdir -p "$XDG_DATA_HOME" "$XDG_CONFIG_HOME" "$XDG_CACHE_HOME"
export FORGE_ABI_LIBRARY_PATH=/absolute/path/libforge_abi.so
export LD_LIBRARY_PATH="$PWD/out/after/runtimes/linux-x64/native${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
dotnet benchmarks/managed/standalone-scene-textures/bin/Release/net10.0/StandaloneSceneTexturesBenchmarks.dll "$PWD/out/after"
```

## Измеренный baseline

Actual baseline Release build PASS (0 ошибок, 2 существующих
AVLN5001 warnings). Реальный запуск:

| Состояние | World sprites | HUD | Исходный кеш |
| --- | ---: | --- | ---: |
| Fresh B | 2/2 | изображение | 201326592 B / 3 |
| Fresh A | 2/2 | изображение | 201326592 B / 3 |
| A → B | **0/2** | изображение | 268435456 B / 4 |

На A → B пути large-3.png и large-4.png оказались ошибочно
отклонены лимитом; код выхода runner 1 с конкретным assertion.
Это реальное исчезновение картинок второго уровня, который
самостоятельно полностью помещается в лимит.

Эталонные SHA256 фактического world/HUD raster:
- A: `F3A8E46A423B29567ED2CD5E12E973141A2A1B3E07B70985FC9BAE4E09243F2D` /
  `49DBBACAB1ADE5065EFBE76D5D883C6C9A2942990FE36D6B68518B95E8428C3E`
- B: `DA294518C63D6537FFD0D5639B0551A1A0ECF6E2A1C071552BCE38DFB275D4F8` /
  `259A365DA57B16AD495151E90BC6B4D189AAD99B001D9CA9B432647AACD20E29`

## Реальный кандидат

Release-сборка кандидата PASS (0 ошибок, 2 существующих AVLN5001 warnings).
Шесть managed dependency DLL до/после побайтно одинаковы.
В двух фактических независимых процессах (оба PASS, журналы
совпадают побайтно):

| Состояние | World sprites | HUD | Исходный кеш |
| --- | ---: | --- | ---: |
| Fresh B | 2/2 | изображение | 201326592 B / 3 |
| Fresh A | 2/2 | изображение | 201326592 B / 3 |
| A → B | **2/2** | изображение | 201326592 B / 3 |
| Retry B | 2/2 | изображение | 201326592 B / 3 |
| B → A | 2/2 | изображение | 201326592 B / 3 |
| Revisit B | 2/2 | изображение | 201326592 B / 3 |

Во всех состояниях точные world/HUD SHA256 совпадают с эталонами
fresh A/B выше (и с baseline fresh A/B). Negative cache пустой.
При retry того же B проверены точные identity декодированных Bitmap,
т.е. ни лишней загрузки, ни изменившихся пикселей. Close освобождает
источники до нулевых учтённых байт/записей, исходные bytes экспортированного
Data не изменены. Это проверенный бюджет источников, а не измерение
общей памяти процесса, времени компиляции или FPS. Обычный portal
smoke с лёгким утверждением скомпилирован; полный Windows CI
остаётся отдельной проверкой.
