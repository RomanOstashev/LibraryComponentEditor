# Архитектура Library Component Editor

LCE — плагин для редактирования шаблонов стилей в **Renga Professional 9.4.34553** (Windows x64). Целевые версии: **Renga API 2.51**, **STDL 4.4**, **Lua 5.4.6**. [Справка API](https://help.rengabim.com/api/_changelog.html) · [Справка STDL](https://help.rengabim.com/stdl/ru/)

## Технологический стек

Правила оформления и переиспользования UI: [DESIGN.md](DESIGN.md).


| Слой | Технология | Назначение |
| --- | --- | --- |
| Интеграция | C#, .NET Framework 4.8, Renga API (COM) | [Точка входа плагина](../src/LibraryComponentEditor/Plugin.cs) и запуск редактора в Renga. |
| Интерфейс | WPF, Renga WPF Styles, Obra Icons | Собственные окна и компоненты LCE, оформление контролов и [векторные иконки](../src/LibraryComponentEditor/Resources/Icons/README.md). |
| Редактор исходников | AvalonEdit 6.3.1.120 | Редактирование и подсветка Lua и JSON. |
| Анализ Lua | Loretta.CodeAnalysis.Lua 0.2.12 | Синтаксический анализ в [отдельном процессе LuaParser](../src/LibraryComponentEditor.LuaParser). |
| 3D-предпросмотр | HelixToolkit.Wpf 2.27.3 | Отображение рассчитанных LCE сеток и управление камерой. |
| Булевы операции | Manifold 3.3.2, C++17 | Вычисление булевых сеток через [LceBooleanNative.dll](../src/LibraryComponentEditor.Native). Manifold статически связан с этой DLL. |
| Проверка и экспорт STDL | RstBuilder из STDL SDK 4.4 | Проверка исходников шаблона и сборка RST внешним процессом. |

Версии закреплены в проектах [плагина](../src/LibraryComponentEditor/LibraryComponentEditor.csproj), [парсера](../src/LibraryComponentEditor.LuaParser/LibraryComponentEditor.LuaParser.csproj) и [ManifoldPin.txt](../tools/Build/ManifoldPin.txt). Лицензия LCE — [MIT](../LICENSE); лицензии и уведомления зависимостей — в [third-party](../third-party).

## От исходников до предпросмотра

- Источник модели — `script.lua` (построения) и `parameters.json` (метаданные, параметры, порты).
- LuaParser возвращает диагностику и распознанные построения, не исполняя произвольный Lua. [Дерево построений](../src/LibraryComponentEditor/ConstructionTree) отображает исходный порядок; вычисление поддерживаемых построений учитывает зависимости. Неподдержанный код диагностируется, а не подменяется другой геометрией.
- Визуальные команды редактируют исходники; сохранённая модель, история, черновики, пробные типоразмеры и состояние представления разделены.
- Manifold вычисляет сетки для предпросмотра, HelixToolkit их отображает. Окончательную геометрию по STDL рассчитывает Renga, а не LCE.
- [Модуль Stdl](../src/LibraryComponentEditor/Stdl) проверяет совместимость RstBuilder и запускает его на снимке сохранённых исходников. Проверка не создаёт RST; экспорт публикует RST после успешной сборки. RstBuilder пользователь получает из [STDL SDK 4.4](https://dl.rengabim.com/previous_versions/sdk/RengaSTDLSDK-4.4.zip), он не входит в поставку LCE.

## Окружение, сборка и проверки

- **Исполнение:** Windows 10/11 x64, целевая версия Renga, .NET Framework 4.8/4.8.1.
- **Сборка:** .NET SDK 8+, .NET Framework 4.8 Developer Pack, Visual Studio 2022 C++ tools, CMake 3.18+, Git. Скрипт PowerShell [build.ps1](../build.ps1) собирает плагин, LuaParser, нативную DLL и установщик. Renga SDK подготавливается отдельно с проверкой контрольных сумм.
- **Установка:** отдельный [Setup.exe](../tools/Setup) на WinForms/.NET Framework 4.8; онлайн из закреплённого источника или офлайн из локального ZIP, единая проверка SHA-256 и предварительная подготовка перед заменой плагина. SDK не включается в дистрибутив.
- **Тестирование:** [LogicChecks](../tools/LogicChecks/README.md) (C#, без Renga и WPF), PowerShell (проверки окна WPF), [GitHub Actions](../.github/workflows/windows.yml) (Windows Preview). Автопроверки не заменяют запуск и проверку модели в Renga.

Инструкция по установке и сборке — в [README](../README.md); порядок разработки и проверок — в [CONTRIBUTING](../CONTRIBUTING.md).
