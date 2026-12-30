# ![Логотип LCE](src/LibraryComponentEditor/Resources/Icons/LceLogo.png) Library Component Editor

**LCE** — плагин для Renga, визуальный редактор параметрических шаблонов стилей STDL. Дерево построений и 3D-предпросмотр связаны с `script.lua` и `parameters.json`. RstBuilder собирает RST из этих исходников.

## Документация для разработки

- [DESIGN.md](docs/DESIGN.md) — действующие правила и ресурсы интерфейса.
- [ARCHITECTURE.md](docs/ARCHITECTURE.md) — архитектура, стек, зависимости и границы поддержки.
- [ROADMAP.md](docs/ROADMAP.md) — план развития и состояние задач.
- [CONTRIBUTING.md](CONTRIBUTING.md) — работа с задачами и PR, паттерны реализации и проверки.
- [AGENTS.md](AGENTS.md) — правила работы ИИ-агентов и проектные навыки.
- [HOTKEY.md](docs/HOTKEY.md) — действующие сочетания клавиш.
- [CI.md](docs/CI.md) — задачи CI, группы проверок, условия запуска и публикация пакетов.
- [Ресурсы иконок](src/LibraryComponentEditor/Resources/Icons/README.md) — источники, общие ресурсы и собственные значки LCE.

Код плагина, отдельного процесса LuaParser и нативного модуля находится в [src/](src/), сборка, установщик и автоматические проверки — в [tools/](tools/).

## Целевое окружение

- Windows 10/11 x64, Renga Professional **9.4.34553**, Renga API **2.51**, STDL **4.4**, Lua **5.4.6**.
- C#, .NET Framework 4.8, WPF; локальный предпросмотр не заменяет геометрический расчёт Renga.
- Для сборки: 64-битный Windows PowerShell 5.1, .NET SDK 8 или новее, .NET Framework 4.8 Developer Pack, Visual Studio 2022 C++ tools, CMake и Git.
- [П. 3.5.6 лицензии Renga](https://rengabim.com/files/eula_ru-ru.pdf#page=10): передача SDK/API и их частей третьим лицам запрещена. LCE не включает SDK. Setup использует [официальный архив](https://dl.rengabim.com/previous_versions/sdk/RengaSDK-9.4.34553.zip) или локальный ZIP пользователя. Setup проверяет файлы по SHA-256.
- RstBuilder доступен отдельно в [официальном STDL SDK 4.4](https://dl.rengabim.com/previous_versions/sdk/RengaSTDLSDK-4.4.zip).

## Сборка из исходников

Из корня репозитория:

```powershell
dotnet --list-sdks
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\build.ps1
```

[Скрипт сборки](build.ps1) подготавливает зависимости и собирает плагин и Setup. Пакет: `artifacts\LibraryComponentEditor`.

Если SDK 2.51 распакован, укажите `-SdkDirectory C:\путь\к\SDK`. После подготовки зависимостей откройте [проект плагина](src/LibraryComponentEditor/LibraryComponentEditor.csproj) в Visual Studio 2022 при необходимости.

## Проверки

```powershell
dotnet run --project tools/LogicChecks/LogicChecks.csproj -c Release
powershell.exe -NoProfile -File .\tools\Invoke-QuickCheck.ps1 -Scenario Formulas
```

- [LogicChecks](tools/LogicChecks/README.md): логика без WPF и Renga.
- QuickCheck: четыре группы точечных проверок интерфейса. Выбор: [lce-checks](.agents/skills/lce-checks/SKILL.md#какую-проверку-выбрать) и [матрица](CONTRIBUTING.md#матрица-граничных-проверок).
- [Windows Preview](.github/workflows/windows.yml): две задачи CI (`Headless logic checks` и `build`). В `build` входят сборка, проверки Setup и шесть групп Windows Preview.
- [Boolean prototype (D01)](.github/workflows/boolean-prototype.yml): отдельная проверка Manifold и контрольных RST по путям изменённых файлов. [CI.md](docs/CI.md) описывает условия запуска, отчёты и публикацию пакета.

## Проверка плагина в Renga 9.4.34553

Условия: права записи в `Plugins\LibraryComponentEditor`. Если папки `Plugins` нет, Setup создаёт её.

1. Скачайте артефакт `LibraryComponentEditor` из Windows Preview итогового коммита PR или используйте собственную сборку.
2. Закройте Renga.
3. Распакуйте весь пакет.
4. Запустите `Setup.exe`.
5. Укажите каталог с `Renga.exe`.

- **Онлайн (по умолчанию):** Setup показывает официальный URL и начинает загрузку только после подтверждения установки.
- **Офлайн:** заранее скачайте [официальный архив Renga SDK 2.51 для Renga 9.4.34553](https://dl.rengabim.com/previous_versions/sdk/RengaSDK-9.4.34553.zip). Перенесите ZIP на локальный диск. Укажите ZIP в Setup. Архив, пакет Setup, каталог установки и TEMP должны находиться по прямым локальным путям. Не используйте сетевые или подменённые диски, символические ссылки и точки подключения. Сетевой загрузки нет.

Оба режима сверяют SHA-256 файлов с манифестом. Setup готовит новую установку до замены существующей. Архив SDK не входит в пакет LCE. Если старая резервная копия осталась после обновления, Setup покажет путь для ручной очистки. Новая версия уже установлена.

Для автоматизации укажите режим:

```powershell
.\Setup.exe --install "C:\Program Files\Renga Professional" --online
.\Setup.exe --install "C:\Program Files\Renga Professional" --sdk-zip "C:\Downloads\RengaSDK-9.4.34553.zip"
```

После установки:

1. Запустите Renga.
2. Откройте проект.
3. Вызовите LCE с верхней панели.

Автотесты не заменяют ручную проверку в Renga и импорт RST.

## Лицензия

LCE распространяется под [MIT](LICENSE). Лицензии и уведомления сторонних компонентов находятся в [third-party/](third-party).
