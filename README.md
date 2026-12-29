# ![Логотип LCE](src/LibraryComponentEditor/Resources/Icons/LceLogo.png) Library Component Editor

**LCE** — плагин для Renga, визуальный редактор параметрических шаблонов стилей STDL. Он связывает дерево построений и 3D-предпросмотр с исходниками `script.lua` и `parameters.json`, из которых RstBuilder собирает файл RST.

## Документация для разработки

- [DESIGN.md](docs/DESIGN.md) — действующие правила и ресурсы интерфейса.
- [ARCHITECTURE.md](docs/ARCHITECTURE.md) — архитектура, стек, зависимости и границы поддержки.
- [ROADMAP.md](docs/ROADMAP.md) — план развития и состояние задач.
- [CONTRIBUTING.md](CONTRIBUTING.md) — работа с задачами и PR, паттерны реализации и проверки.
- [AGENTS.md](AGENTS.md) — правила работы ИИ-агентов и проектные навыки.
- [HOTKEY.md](docs/HOTKEY.md) — действующие сочетания клавиш.
- [Ресурсы иконок](src/LibraryComponentEditor/Resources/Icons/README.md) — источники, общие ресурсы и собственные значки LCE.

Код плагина, отдельного процесса LuaParser и нативного модуля находится в [src/](src/), сборка, установщик и автоматические проверки — в [tools/](tools/).

## Целевое окружение

- Windows 10/11 x64, Renga Professional **9.4.34553**, Renga API **2.51**, STDL **4.4**, Lua **5.4.6**.
- C#, .NET Framework 4.8, WPF; локальный предпросмотр не заменяет геометрический расчёт Renga.
- Для сборки: 64-битный Windows PowerShell 5.1, .NET SDK 8 или новее, .NET Framework 4.8 Developer Pack, Visual Studio 2022 C++ tools, CMake и Git.
- [П. 3.5.6 лицензионного соглашения Renga](https://rengabim.com/files/eula_ru-ru.pdf#page=10) запрещает передачу SDK/API Renga и их частей третьим лицам. Поэтому поставка LCE не содержит SDK: Setup загружает его из [официального архива](https://dl.rengabim.com/previous_versions/sdk/RengaSDK-9.4.34553.zip) правообладателя либо использует заранее скачанный пользователем ZIP; файлы проверяются по SHA-256. RstBuilder скачивается отдельно в составе [официального STDL SDK 4.4](https://dl.rengabim.com/previous_versions/sdk/RengaSTDLSDK-4.4.zip).

## Сборка из исходников

Из корня репозитория:

```powershell
dotnet --list-sdks
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\build.ps1
```

[Скрипт сборки](build.ps1) подготавливает зависимости, собирает плагин и Setup. При наличии распакованного SDK 2.51 можно передать `-SdkDirectory C:\путь\к\SDK`. Готовый пакет — `artifacts\LibraryComponentEditor`. После подготовки зависимостей [проект плагина](src/LibraryComponentEditor/LibraryComponentEditor.csproj) можно открыть в Visual Studio 2022.

## Проверки

```powershell
dotnet run --project tools/LogicChecks/LogicChecks.csproj -c Release
powershell.exe -NoProfile -File .\tools\Invoke-QuickCheck.ps1 -Scenario Formulas
```

[LogicChecks](tools/LogicChecks/README.md) проверяет логику без WPF и Renga; вторая команда — пример точечной проверки окна. Порядок выбора сценариев — в [CONTRIBUTING.md](CONTRIBUTING.md#матрица-граничных-проверок) и навыке [lce-checks](.agents/skills/lce-checks/SKILL.md). [Windows Preview](.github/workflows/windows.yml) собирает и устанавливает пакет в тестовую папку и запускает комплекс проверок. [CI.md](docs/CI.md) описывает кеширование, порядок проверок и публикации пакета.

## Проверка плагина в Renga 9.4.34553

Скачайте артефакт `LibraryComponentEditor` из Windows Preview итогового коммита PR или используйте собственную сборку. Закройте Renga, распакуйте весь пакет, запустите `Setup.exe` и укажите каталог с `Renga.exe`. Для установки требуются права записи в `Plugins\LibraryComponentEditor` (Setup создаёт папку `Plugins`, если её нет).

- **Онлайн (по умолчанию):** Setup показывает официальный URL и начинает загрузку только после подтверждения установки.
- **Офлайн:** заранее скачайте [официальный архив Renga SDK 2.51 для Renga 9.4.34553](https://dl.rengabim.com/previous_versions/sdk/RengaSDK-9.4.34553.zip), перенесите ZIP на локальный диск и укажите в Setup. Для архива, распакованного пакета Setup, папки установки и TEMP используйте прямые локальные пути без сетевых/подменённых дисков и символических ссылок или точек подключения. Сетевой загрузки нет.

Оба режима сверяют SHA-256 необходимых файлов с манифестом и готовят новую установку до замены существующей. Архив SDK не входит в пакет LCE. Если после обновления не удалось удалить старую резервную копию, Setup покажет её путь для ручной очистки; новая версия уже установлена. Для автоматизации (выбор режима обязателен):

```powershell
.\Setup.exe --install "C:\Program Files\Renga Professional" --online
.\Setup.exe --install "C:\Program Files\Renga Professional" --sdk-zip "C:\Downloads\RengaSDK-9.4.34553.zip"
```

Запустите Renga, откройте проект и вызовите LCE с верхней панели. Автоматические проверки не заменяют ручную проверку в Renga и импорт собранных RST.

## Лицензия

LCE распространяется под [MIT](LICENSE). Лицензии и уведомления сторонних компонентов находятся в [third-party/](third-party).
