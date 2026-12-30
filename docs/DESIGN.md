# Дизайн LCE

WPF, Renga.WPF.Styles, язык ru-RU. Размеры интерфейса — DIP; размеры геометрии — мм.
[Архитектура](ARCHITECTURE.md) · [Горячие клавиши](HOTKEY.md)

## Цвета и типографика

Тема: [EditorTheme.xaml](../src/LibraryComponentEditor/UI/Themes/EditorTheme.xaml). Шрифт и базовые цвета наследуются от WPF/Renga. Исходники: Consolas 13, номера строк.

| Роль | Ресурс с префиксом `Renga.WPF.Styles.Brush.` |
| --- | --- |
| Фон окна, заголовки таблиц и панели | `WindowBackground` |
| Поля, таблицы и рабочие панели | `ControlBackground` |
| Рамки, разделители | `ControlBorder` |
| Текст и символы | `Glyph` |
| Выделение и наведение | `SelectedItemBackground` |
| Неактивный текст | `DisabledForeground` |

Иконки: ![#697C8B](assets/colors/697c8b.svg) `#697C8B`. Рамка полосы прокрутки: ![#D7DDE0](assets/colors/d7dde0.svg) `#D7DDE0`. Единицы измерения и подсказки формул: ![Gray](assets/colors/808080.svg) Gray.

## Рабочая область

[EditorWindow.xaml](../src/LibraryComponentEditor/EditorWindow.xaml) · [EditorWindow.Layout.cs](../src/LibraryComponentEditor/EditorWindow.Layout.cs)

| Область | Размеры |
| --- | --- |
| Окно | Min 720 × 500; ширина уточняется по содержимому; отступ 11 |
| Дерево и карточка построения | Колонка `*`, MinWidth 190; MinHeight 90 и 150 |
| 3D-вид и исходники | Колонка `3*`, исходный MinWidth 218; строки `3*` / `*`, MinHeight 150 / 90 |
| Метаданные, параметры, порты, проверка типоразмера | Колонка `1.1*`, минимум по содержимому |
| Разделители панелей | Зона перетаскивания 9 |
| Вкладки | Рамка 1; Padding 8,4; высота от 28 |

## Компоненты WPF

Общие ресурсы: [UI/Themes](../src/LibraryComponentEditor/UI/Themes), классы: [UI/Controls](../src/LibraryComponentEditor/UI/Controls). Переиспользуйте ресурсы по назначению.

| Компонент / ресурс | Размеры и особенности |
| --- | --- |
| [WorkspacePanes.xaml](../src/LibraryComponentEditor/UI/Themes/WorkspacePanes.xaml) | `PaneSurface`, `PaneSplitter`, `PaneTabs`, `PaneTab` |
| [EntryLists.xaml](../src/LibraryComponentEditor/UI/Themes/EntryLists.xaml) | `EntryActionButton` 30 × 28, Padding 2,0; иконка 24; `EntryActionBar` Margin 0,3,0,4 |
| [EntryTable.xaml](../src/LibraryComponentEditor/UI/Themes/EntryTable.xaml) | Строка 24, заголовок 26; линии 1; Padding текста 4,0, заголовка 5,0; зона захвата столбца 8; базовая высота 52–268 |
| `EntryTableEditor`, `EntryTableComboBox` | TextBox Padding 4,0; ComboBox на всю ячейку, без вложенной рамки |
| [EntryForm.xaml](../src/LibraryComponentEditor/UI/Themes/EntryForm.xaml) | `EntryDialog` ширина 520; подпись 172, отступ 8; шаг строк 6; `UnitInput` справа 25, единицы справа с отступом 6; кнопки с промежутком 6 |
| [EntryIdentityFields.xaml](../src/LibraryComponentEditor/UI/Controls/EntryIdentityFields.xaml) | Имя и наименование в диалогах группы, параметра и порта; общая подсветка ошибок, правила имён по типу записи |
| [PathPicker.xaml](../src/LibraryComponentEditor/UI/Themes/PathPicker.xaml) | Поле Padding 4,0; кнопка «…» 28 × 24, рамка 1, радиус 3 |
| [ScrollBar.xaml](../src/LibraryComponentEditor/UI/Themes/ScrollBar.xaml) | Толщина 12 |
| [Feedback.xaml](../src/LibraryComponentEditor/UI/Themes/Feedback.xaml) | `StatusFeedback`, `FormFeedback`: перенос текста, пустое скрыто; отступ формы снизу 6 |
| [ViewportTools.xaml](../src/LibraryComponentEditor/UI/Themes/ViewportTools.xaml) | Рамка 1, радиус 2, иконка 22 |

Диалоги: новый шаблон 480 × 240 (Min 410 × 230); RstBuilder 570 × 235 (Min 420 × 205). Отступ панелей параметров/портов 8, метаданных 9.

### Таблицы моделирования

- [DraftCard.xaml](../src/LibraryComponentEditor/ModelingWorkspace/DraftCard.xaml): «Параметр / Значение», минимумы колонок 72 / 64; строка от 24; формулы через `FormulaInput`.
- Выбор параметра Ctrl+Пробел: ширина 170–320, высота до 235; отступ 3; строка от 24, Padding 9,4.
- [FormulaInput.cs](../src/LibraryComponentEditor/ModelingWorkspace/FormulaInput.cs): палитра по первому появлению ссылки в формуле, циклически: ![#A61C00](assets/colors/a61c00.svg) `#A61C00`, ![#CC0000](assets/colors/cc0000.svg) `#CC0000`, ![#E69138](assets/colors/e69138.svg) `#E69138`, ![#F1C232](assets/colors/f1c232.svg) `#F1C232`, ![#6AA84F](assets/colors/6aa84f.svg) `#6AA84F`, ![#45818E](assets/colors/45818e.svg) `#45818E`, ![#3C78D8](assets/colors/3c78d8.svg) `#3C78D8`, ![#3D85C6](assets/colors/3d85c6.svg) `#3D85C6`, ![#674EA7](assets/colors/674ea7.svg) `#674EA7`, ![#A64D79](assets/colors/a64d79.svg) `#A64D79`. Одинаковая ссылка — одинаковый цвет в пределах формулы. Высокий контраст отключает цветовые эффекты.
- [SizeTrialView.xaml](../src/LibraryComponentEditor/ModelingWorkspace/SizeTrialView.xaml): три колонки «Параметр / Значение по умолчанию / Пробное», строка 24, заголовок 26, отступ 8; пробные значения только в текущем шаблоне, без записи в исходники.

## Команды и иконки

- Реестр, источники и лицензии: [Resources/Icons/README.md](../src/LibraryComponentEditor/Resources/Icons/README.md). Логотип — `LceLogo.png`; общие векторные ресурсы — [ActionIcons.xaml](../src/LibraryComponentEditor/Resources/Icons/ActionIcons.xaml).
- Размеры значков: основные команды и списки 24, моделирование 22, дерево и меню 16. Подсказка и AutomationProperties.Name для кнопок без текста. Назначенные [горячие клавиши](HOTKEY.md) автоматически добавляются к подсказкам кнопок; недоступные команды не выполняются.
- Новые значки: процедура согласования, Obra и повторное использование — [AGENTS.md](../AGENTS.md). Совпадающее действие использует один ресурс.
- Верхняя панель: Undo/Redo, создание/открытие шаблона, экспорт RST, габариты, настройки.
- [ModelingPalette.xaml](../src/LibraryComponentEditor/ModelingWorkspace/ModelingPalette.xaml): ширина 150, сетка 135, 5 кнопок в ряду, кнопка 26 × 26, Padding 1; расстояние между панелями 6. Первая строка — параллелепипед, цилиндр, сфера, конус, пирамида; вторая начинается с призмы; третья — порт, система координат. Действия контекстные.
- «Вписать модель» — внизу слева 3D-вида.

## Дерево и контекстное меню

[ConstructionTreeView.xaml](../src/LibraryComponentEditor/ConstructionTree/ConstructionTreeView.xaml) · [ConstructionTreeView.Layout.cs](../src/LibraryComponentEditor/ConstructionTree/ConstructionTreeView.Layout.cs)

| Элемент | Размеры |
| --- | --- |
| Строка / раскрытие / значок | 20 / 16 / 16; отступ значка справа 4 |
| Вложенность | 16 на уровень; ограничена доступной шириной |
| Глазик | Колонка 22, кнопка 22 × 20, значок 16 |
| Закреплённые предки | Тень 6 |
| [Контекстное меню](../src/LibraryComponentEditor/UI/Themes/ContextMenu.xaml) | MinWidth 218; рамка 1, радиус 3, Padding 3 |
| Пункт меню | MinHeight 26, радиус 2, Padding 8,4; колонка значка 24, значок 16; отступ клавиатурной подсказки 22; неактивная иконка 0,45 |

Единое меню дерева и 3D: [ContextCommandMenu.cs](../src/LibraryComponentEditor/UI/Controls/ContextCommandMenu.cs).

- Выделение на всю строку. Дерево в порядке объявления.
- Булевы операнды вложены или показаны ссылкой-цепочкой.
- Формулы: «Назначение параметров».
- Глазик: видно, скрыто, частично скрыто. Выбор независим от видимости.

## 3D-вид

[ScenePalette.xaml](../src/LibraryComponentEditor/Scene3D/ScenePalette.xaml) · [SceneViewport.xaml](../src/LibraryComponentEditor/Scene3D/SceneViewport.xaml) · [SceneViewport.xaml.cs](../src/LibraryComponentEditor/Scene3D/SceneViewport.xaml.cs)

| Слой / маркер | Цвет | Размеры |
| --- | --- | --- |
| Сетка | ![#A9B4BE](assets/colors/a9b4be.svg) `#A9B4BE` | Линии 0,6 / 1,1 |
| Оси XYZ | ![#FA6660](assets/colors/fa6660.svg) `#FA6660` / ![#3A9900](assets/colors/3a9900.svg) `#3A9900` / ![#3F82FF](assets/colors/3f82ff.svg) `#3F82FF` | Глобальные 1,5, длина 1000 мм; локальные 3, контур выбора 6 |
| Тело / ребро | ![#F5F5F5](assets/colors/f5f5f5.svg) `#F5F5F5` / ![#303030](assets/colors/303030.svg) `#303030` | Ребро 1,25 |
| Черновик / выделение | ![#FF36FF](assets/colors/ff36ff.svg) `#FF36FF` (ребро) | Прозрачность чернового тела 0,5; ребро 1,25 |
| Освещение Ambient/Key/Fill | ![#777777](assets/colors/777777.svg) `#777777` / ![#C0C0C0](assets/colors/c0c0c0.svg) `#C0C0C0` / ![#626262](assets/colors/626262.svg) `#626262` | — |
| Габариты | ![#697C8B](assets/colors/697c8b.svg) `#697C8B` | 1,5, пунктир 5,3 |
| Выбор операндов | ![#FF36FF](assets/colors/ff36ff.svg) `#FF36FF` | 1,5, пунктир 4,2 |
| Направляющая поворота | ![Gold](assets/colors/ffd700.svg) Gold | 2, пунктир 5,4 |
| Привязка | ![Black](assets/colors/000000.svg) Black | Диаметр 8 |
| Порт | ![DeepSkyBlue](assets/colors/00bfff.svg) DeepSkyBlue; выбор/черновик ![#FF36FF](assets/colors/ff36ff.svg) `#FF36FF` | Диаметр 8, линия стрелки 2, длина 140 мм; фантом 0,55 |
| Точки Scale | Активная ![#FF36FF](assets/colors/ff36ff.svg) `#FF36FF`, остальные ![Gold](assets/colors/ffd700.svg) Gold | Диаметр 10, обводка ![Black](assets/colors/000000.svg) Black 1 |

- [Сетка XY](../src/LibraryComponentEditor/Scene3D/WorkPlaneGrid.cs): Z=0, 6000 × 6000 мм, шаг 100 / 1000 мм.
- Камера: перспективная FOV 45°, +Z вверх, Turntable, без инерции; ПКМ вращение, СКМ панорама, колесо масштаб, двойной СКМ сброс. Встроенные Helix ViewCube, CoordinateSystem, CameraTarget отключены.
- Радиус попадания по направляющим: 9 DIP, без рисуемого ореола ([ProjectedGuideMarker.cs](../src/LibraryComponentEditor/Scene3D/ProjectedGuideMarker.cs)).
- Локальная СК: фантом трёх осей, XY/XZ/YZ или собственный базис; на грани Z по нормали; отдельный глазик. Вписывание при наличии тел не учитывает вспомогательные оси.
- Placement3D — выбор СК в таблице параметров примитива («Глобальные координаты», именованная либо «Встроенная СК (Lua)»); сфера — Point3D «Центр»; Transform — отдельное действие; порт — собственное размещение.
- Scale: точки показаны для выделенных результатов. Касательные рёбра: модельное действие, узел дерева и Lua.
- Габариты: AABB по мировым XYZ выделенных видимых тел. Без выбора тела — видимые опубликованные тела. Легенда справа внизу. Габариты скрыты при черновике, восстанавливаются после применения или отмены. Сброс при смене шаблона или отсутствии измеряемых тел. Исходники и история неизменны.

## Редактор исходников

[SourceEditorPane.xaml](../src/LibraryComponentEditor/SourceEditor/SourceEditorPane.xaml) — вкладки «Параметры», «Скрипт», «Проверка». [SourceTextEditor.xaml](../src/LibraryComponentEditor/SourceEditor/SourceTextEditor.xaml) — AvalonEdit, Consolas 13, номера строк, Margin заголовка 4,3, автоматическая прокрутка.

| Элемент | [Lua](../src/LibraryComponentEditor/SourceEditor/Lua.xshd) | [JSON](../src/LibraryComponentEditor/SourceEditor/Json.xshd) |
| --- | --- | --- |
| Строки | ![#A31515](assets/colors/a31515.svg) `#A31515` | ![#A31515](assets/colors/a31515.svg) `#A31515` |
| Ключевые слова / литералы | ![#0000AA](assets/colors/0000aa.svg) `#0000AA` | ![#0000AA](assets/colors/0000aa.svg) `#0000AA` |
| Числа | ![#007755](assets/colors/007755.svg) `#007755` | ![#007755](assets/colors/007755.svg) `#007755` |
| Комментарии | ![#007000](assets/colors/007000.svg) `#007000` | — |
| Ключи свойств | — | ![#005A9C](assets/colors/005a9c.svg) `#005A9C` |

## Установщик

[SetupWindow.cs](../tools/Setup/SetupWindow.cs) — WinForms, ширина от 660, внешний отступ 12; кнопки обзора «…» 32 × 24. Логотип LCE в заголовке окна, уведомлениях 32 × 32 и ICO Setup.exe. Онлайн выбран по умолчанию и показывает URL манифеста. Внизу слева ссылка на репозиторий с официальным Invertocat (кнопка 32 × 32, изображение вписано в 24 × 24; [условия использования](../third-party/GitHub.Logo.NOTICE.txt)). [SetupNotice.cs](../tools/Setup/SetupNotice.cs) — модальные уведомления поверх окон, ширина от 400, центр родительского окна.

## Тексты интерфейса

- Используйте единые термины из интерфейса LCE. Подпись команды — короткий глагол действия или название инструмента.
- Подсказка: действие и условие доступности, если оно важно. Не повторяйте подпись без дополнительной информации.
- Ошибка: что не выполнено, почему и что сделать. Если причина неизвестна, не выдумывайте её. Сохраняйте точные значения, имена файлов и диагностический идентификатор, если он нужен.
- Подтверждение: объект, последствие и чёткий выбор. Если действие необратимо, укажите это. Не скрывайте потерю данных за общей формулировкой.
- Состояние: один факт на предложение. Не сообщайте успех до завершения операции.

Пример: «Не удалось сохранить script.lua: файл изменён извне. Перечитайте исходники и повторите изменение». Это образец формулировки, не новый сценарий поведения.

Для новых и изменённых текстов применяйте [стиль STE](../AGENTS.md#стиль-инструкций-и-отчётов). Не меняйте логику или условия доступности ради текста сообщения.
