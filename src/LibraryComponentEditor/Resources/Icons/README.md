# Иконки Library Component Editor

Значок плагина хранится в [LceLogo.png](LceLogo.png). Иконки действий описаны векторными ресурсами WPF в [ActionIcons.xaml](ActionIcons.xaml). Цвет обводки `#697C8B` взят из прежней палитры LCE.

| Действие | Ключ WPF | Геометрия |
| --- | --- | --- |
| Создать / добавить | `AddActionIcon` | Obra `add` |
| Копировать | `CopyActionIcon` | Obra `copy` |
| Редактировать | `EditActionIcon` | Obra `edit` |
| Удалить / сбросить правки | `DeleteActionIcon` | Obra `add`, поворот на 45° |
| Видимость объектов (видно / скрыто / частично) | `VisibleObjectIcon` / `HiddenObjectIcon` / `MixedObjectIcon` | Obra [`eye`](https://github.com/Obra-Studio/obra-icons-mr/blob/57ed906890fb4389bcf688dd5285fb3278dd145e/packages/website/src/lib/svgs/eye.svg), [`eye-close`](https://github.com/Obra-Studio/obra-icons-mr/blob/57ed906890fb4389bcf688dd5285fb3278dd145e/packages/website/src/lib/svgs/eye-close.svg); частичный — полуприкрытый глаз LCE на основе пропорций `eye` и `eye-close` |
| Свернуть / развернуть ветви дерева | `CollapseTreeIcon` / `ExpandTreeIcon` | Значки LCE с пропорциями и обводкой Obra |
| Отменить последнее изменение / отменить булеву операцию (через контекстное меню) | `UndoModelingIcon` | Значок LCE с пропорциями и обводкой Obra |
| Повторить изменение | `RedoModelingIcon` | Зеркальное отражение значка отмены LCE |
| Касательные рёбра | `TangentEdgesActionIcon` | Собственный значок LCE: контур цилиндра со сферическим колпаком и пунктирной линией гладкого стыка, пропорции Obra |
| Масштабирование тела | `ScaleActionIcon` | Obra [`expand`](https://github.com/Obra-Studio/obra-icons-mr/blob/57ed906890fb4389bcf688dd5285fb3278dd145e/packages/website/src/lib/svgs/expand.svg) |
| Вычитание | `SubtractActionIcon` | Obra [`boolean-subtract-square`](https://github.com/Obra-Studio/obra-icons-mr/blob/57ed906890fb4389bcf688dd5285fb3278dd145e/packages/website/src/lib/svgs/boolean-subtract-square.svg) |
| Параллелепипед | `BlockActionIcon` | Obra `box-3d` |
| Призма | `PrismActionIcon` | Собственный объёмный значок LCE: половина параллелепипеда, разрезанного по диагонали основания; вертикальные рёбра в стилистике Obra |
| Пирамида | `PyramidActionIcon` | Собственный значок LCE: видимый контур и переднее ребро прямоугольной пирамиды, в стилистике Obra |
| Конус | `ConeActionIcon` | Собственный значок LCE: образующие и видимая дуга основания, в стилистике Obra |
| Сфера | `SphereActionIcon` | Obra [`sphere`](https://github.com/Obra-Studio/obra-icons-mr/blob/57ed906890fb4389bcf688dd5285fb3278dd145e/packages/website/src/lib/svgs/sphere.svg) |
| Указать порт в 3D / узел порта | `PortPlacementIcon` | Obra [`arrow-right-up`](https://github.com/Obra-Studio/obra-icons-mr/blob/57ed906890fb4389bcf688dd5285fb3278dd145e/packages/website/src/lib/svgs/arrow-right-up.svg) с кругом в начале |
| Открыть шаблон | `OpenActionIcon` | Obra `folder` |
| Экспорт RST | `ExportActionIcon` | Obra `export` |
| Настройки | `SettingsIcon` | Obra `settings` |
| Объединение | `UniteActionIcon` | Obra [`boolean-union-square`](https://github.com/Obra-Studio/obra-icons-mr/blob/57ed906890fb4389bcf688dd5285fb3278dd145e/packages/website/src/lib/svgs/boolean-union-square.svg) |
| Пересечение | `IntersectActionIcon` | LCE: два квадратных контура и залитая общая область, пропорции Obra |
| Ссылка на операнд в дереве | `OperandLinkIcon` | Obra [`link`](https://github.com/Obra-Studio/obra-icons-mr/blob/57ed906890fb4389bcf688dd5285fb3278dd145e/packages/website/src/lib/svgs/link.svg) |
| Габариты тела | `BodyBoundsActionIcon` | Собственный значок LCE: объёмный куб и размерные линии по осям X, Y, Z в стилистике Obra |
| Вписать модель | `FitActionIcon` | Obra `box-3d` в угловой рамке LCE |
| Применить построение | `ApplyActionIcon` | Obra `check` |
| Отменить построение | `CancelActionIcon` | Obra `close` |
| Сохранить | `SaveActionIcon` | Значок LCE с пропорциями и обводкой Obra |
| Преобразовать по системе координат | `TransformActionIcon` | Obra [`cube-on-axis`](https://github.com/Obra-Studio/obra-icons-mr/blob/57ed906890fb4389bcf688dd5285fb3278dd145e/packages/website/src/lib/svgs/cube-on-axis.svg) |
| Система координат в дереве | `ConstructionPlacementIcon` | Obra `axis` |
| Фрагмент Lua в дереве | `ConstructionCodeIcon` | Obra `code` |
| Объявление параметра в дереве | `ConstructionParameterDeclarationIcon` | Obra `tag` |
| Использование параметра в дереве | `ConstructionParameterUseIcon` | Obra `tag-fill` |

[Каталог Obra Icons](https://icons.obra.studio/). Готовая геометрия взята из [SVG Obra, ревизия 57ed906](https://github.com/Obra-Studio/obra-icons-mr/tree/57ed906890fb4389bcf688dd5285fb3278dd145e/packages/website/src/lib/svgs). Установщик копирует [лицензию Obra Icons (MIT)](../../../../third-party/Obra.Icons.LICENSE.txt) рядом с DLL плагина.

Общие принципы оформления и размеры ресурсов: [DESIGN.md](../../../../docs/DESIGN.md).
