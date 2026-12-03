# Пиксельные пиктограммы

## Обои Windows

Шесть файлов `wall-*.png` содержат готовые доски со стикерами для Live, каталога, сочетаний, урока, результата и истории. Их собирает `tools/sticker_walls.py` из набора иллюстраций `underground.png`, встроенных шрифтов и печатных элементов. Для повторной сборки нужен Python с Pillow.

```powershell
python app/assets/arcade/tools/sticker_walls.py
```

Фон и его освещение рисуются отдельными слоями под поверхностью занятия. Посмотреть исходные композиции можно в меню «Рассмотреть обои».

## Пиктограммы команд

Файлы сгенерированы встроенным ImageGen. Из прозрачного атласа выбраны три силуэта, выровненные по центру поля 32 × 32 с сохранением альфа-канала.

- [layout.png](layout.png) для смены раскладки.
- [chords.png](chords.png) для сочетаний клавиш.
- [replay.png](replay.png) для повторного запуска.

## Использованные запросы

Точные фрагменты запроса для атласа

> production asset atlas of four original small pixel art app pictograms on a genuinely transparent background. Square image 2×2 master atlas, exactly four icon silhouettes, each contained fully within its own quadrant, generous transparent space between and around each icon.
>
> Top left: mint two-way language arrows as two simple oppositely pointing horizontal stair arrows with one muted lavender tip.
>
> Bottom left: lavender keyboard pictogram with six well-spaced keys, mint touch key, 16-bit minimal. Bottom right: mint repeat icon as a clockwise square-shaped open arrow with stepped corner. Same pixel density and visual weight, not dressed as an app icon square.

Точный фрагмент запроса для каталога

> Keep hierarchy, palette, 8-bit icon core and the same legible four-per-row cards and top navigation. Targeted change: remove decorative visual overload from the entire screen. Replace glowing traces, patterns, gradients, angular dividers, excessive corner details, electric border lighting and perspective art with a uniform flat near-black navy background #101525. No background grid.

Точный фрагмент запроса для экрана упражнения

> Keep the readable monospace focus glyph, small amber pixel crystal motif, timer, progress line and in-flow challenge. Change only decorative chrome and hierarchy to match the matte, minimal Image 1. Reduce outlines to a thin muted line, no perimeter glow or background grid.
