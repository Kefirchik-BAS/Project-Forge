# DIST-01 · Уведомления сторонних зависимостей Windows
Для обычной автономной сборки win-x64 и Game.exe фактический состав берётся из
`Editor/ProjectForge.Editor.deps.json`. Инструмент `tools/DistributionNotices`
без сетевых запросов собирает оригинальные файлы лицензий из восстановленных
NuGet-пакетов и проверенных источников. Неизвестный пакет/версия, отсутствующее
уведомление и неполная сборка останавливают упаковку. Уже существующая папка
уведомлений не перезаписывается; для повторной упаковки нужен чистый каталог.

Содержимое `Editor/ThirdPartyNotices/index.json` — точные версии зависимости,
относительные пути оригинальных уведомлений и SHA-256 фактически скопированных
байтов. Список `Engine/runtime-files.txt` создаётся *после* них; GameExport
переносит эти файлы вместе с runtime. Проверка Adventure из настоящего
Windows package сверяет зависимость, индекс, каждый хеш и байты экспорта.
Оригинальные уведомления Box2D, Jolt и miniaudio остаются на прежних местах.

## Проверенные источники
- .NET 10.0.x, пакет `Microsoft.NETCore.App.Runtime.win-x64` из фактической
  версии self-contained publish: `LICENSE.TXT`, `THIRD-PARTY-NOTICES.TXT`.
  Для 10.0.16 проверено, что эти документы совпадают с Windows apphost pack
  той же версии. Обновление основной/второстепенной версии требует ревизии.
- Avalonia 12.2.2: 11 пакетов из одного исходного репозитория, оригинальный
  [MIT licence.md](https://github.com/AvaloniaUI/Avalonia/blob/544998eebf83ef4682b3201b40118a5554f9a69d/licence.md)
  сохранён в `third_party/licenses/managed/avalonia-12.2.2.txt`.
- Avalonia.Angle.Windows.Natives 2.1.27548.20260419: полный LICENSE из NuGet
  пакета (не заменять общей MIT лицензией Avalonia).
- HarfBuzzSharp 8.3.1.3, SkiaSharp 3.119.4 и их NativeAssets.Win32: точные
  LICENSE.txt; native packages дополнительно THIRD-PARTY-NOTICES.txt
  (имя файла в пакете `THIRD-PARTY-NOTICES.txt`). Не сокращать их до MIT.
- MicroCom.Runtime 0.11.7:
  [LICENSE](https://github.com/kekekeks/MicroCom/blob/cd2fa3c89525fbe7b46bd13f9ec8c77bd829e815/LICENSE).
- Tmds.DBus.Protocol 0.94.1:
  [COPYING](https://github.com/tmds/Tmds.DBus/blob/b4a7fed0b878f74cb54f7cca84d2889af4e596ba/COPYING).

Оригинальные тексты трёх лицензий, которых нет в соответствующих NuGet
архивах, хранятся отдельно в `third_party/licenses/managed`. При изменении
версий пакетных ссылок необходимо проверить первоисточники, обновить
соответствие в инструменте и прогнать его self-test и Windows package/export CI.

Это технический механизм сохранения уведомлений, а не лицензия самого
Forge, разрешение на распространение любых импортированных спрайтов/звуков,
проверка патентоспособности или гарантия юридического соответствия. Для
опционального bgfx/GPU-пакета, MSVC toolchain и пользовательских ресурсов
требуется отдельная проверка условий; существующий `THIRD_PARTY_NOTICES.md`
документирует optional renderer, но не заменяет runtime index.

## Отдельная GPU-диагностическая сборка
При `-GpuDiagnostics` дополнительно включается проверенный исходный набор
`third_party/licenses/renderer`, индекс `RendererNotices` и контроль SHA-256
в Windows GPU CI. В обычной сборке список пуст, дополнительные файлы не
копируются. Это консервативный набор уведомлений условных заголовков и
рендерерных исходников, а не утверждение, что все они статически включены
в DLL. Полная проверка link-map и исходного происхождения встроенного VGA
шрифта остаётся отдельной задачей перед production-enable.
