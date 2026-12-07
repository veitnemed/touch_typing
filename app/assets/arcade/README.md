# Пиксельные пиктограммы

## Сцены занятий

Пять `lesson-scene-*.png` содержат прозрачные пары иллюстраций в едином ретро-стиле. Атлас каждой пары занимает 1280 × 256 пикселей. Левый объект располагается в первых 416 пикселях, правый — в последних 416. Середина прозрачная. Размер сохраняет детали лиц и небольшие отсылки при отображении в компактной полосе высотой около 145 пикселей.

Киноуголок используется для Python, радиостудия для текста, станция для Git. Пингвин на скамейке встречается в горячих клавишах и каталоге экзаменов, девушка с ноутбуком — на светлом экране экзамена. Надпись в пустом мониторе рисует приложение. Иллюстрации созданы встроенным ImageGen, движения отдельных деталей добавлены в отрисовке.

Запрос к ImageGen включал следующие условия.

> Five pairs of transparent retro game illustrations in one coherent refined high-resolution adventure-game style. Fine pixel clusters, expressive shaded faces, clean detailed outlines, plum, muted sage, cream and amber. Preserve film projector and director chair, woman with laptop and tea, sad penguin and blank CRT, station penguin and railway signal, radio hobbyist and cassette deck. Keep small white-rabbit, origami-unicorn, red-and-blue-pill, 1984 and 2600 references. Surroundings and gaps must be transparent. No connecting scenery or background panels.

## Нижняя рамка урока Windows

Три фрагмента предоставленного референса собраны в нижнюю рамку экрана печати. `lesson-desk-left.png` содержит компьютер и пингвина, `lesson-desk-right.png` — книги, чашку и растение, `lesson-desk-rail.png` соединяет два угла.

В [desk-references.txt](desk-references.txt) собрано 100 коротких отсылок к истории компьютеров, программированию, свободному ПО и научной фантастике. Приложение выбирает одну для нового занятия и показывает её на экране компьютера или на табличке обсерватории. Смена раскладки сохраняет надпись до конца занятия. Ночью мерцают курсор и индикаторы компьютера, слегка шевелятся пар и блики на листьях.

## Светлая тема

У светлого урока свой утренний пейзаж. Левый фрагмент `lesson-day-left.png` изображает обсерваторию с телескопом, правый `lesson-day-right.png` — бумажный кораблик и маяк. Горизонт между ними продолжает `lesson-day-rail.png`. Днём переливается линза, маяк даёт мягкий отблеск, а у кораблика расходится рябь. Системное отключение анимации оставляет надписи и статичные сцены.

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
