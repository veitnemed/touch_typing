# Набирашка (touch_typing)

## Журнал работы

1. **Создал локальный клон.** Файлы текущего коммита `main` на GitHub занимают около 2,9 ГиБ, из которых примерно 2,8 ГиБ приходится на `app/packages/`. После того как первая неглубокая загрузка зависла на получении объектов, использовал частичное клонирование (`--filter=blob:none`) и выборочное рабочее дерево (`sparse-checkout`). Взял один коммит `main`, исходники и текущий ZIP для Windows x64, который использует `run.py`. Остальные архивы, дополнительные ветки и теги пропустил. Объекты Git заняли около 52 МиБ.
2. **Проверил клон.** `origin` указывает на `veitnemed/touch_typing`, `HEAD` — `79450962fd8bb013c4d9b2d004a0a8ccf1b7bc54`, рабочее дерево чистое. Сверил SHA-256 Windows ZIP со значением в `run.py`. Внутри архива есть `Nabirashka-2.8.1.exe` и `engine/TouchTyping.Engine.exe`.
3. **Проверил публикацию.** GitHub опубликовал стабильный `v2.8.1` 8 декабря 2026 года в **08:59:07 по Москве** (05:59:07 UTC). Тег указывает на `c48c12b`. В списке релизов с доступом к черновикам отдельного черновика `2.8.1` нет. Единственный черновик называется `GitHub access test — draft` и не имеет тега. [Релиз v2.8.1](https://github.com/veitnemed/touch_typing/releases/tag/v2.8.1) · [Метаданные GitHub API](https://api.github.com/repos/veitnemed/touch_typing/releases/tags/v2.8.1)
4. **Разобрал проверку обновлений в Windows 2.7.9.** Уточнил поведение по исходникам релиза и проверил локальное состояние установки. Выводы ниже.
5. **Изучил проект.** Проследил запуск Windows и Linux, связь интерфейсов с общим движком, хранение прогресса, сборку, тесты и публикацию. Сохранил этот журнал рядом с папкой `touch_typing`. Исходники не редактировал. Сборку, тесты и приложение сам не запускал.

## Почему 2.7.9 могла не показать обновление

Windows-версия 2.7.9 проверяет обновления автоматически **один раз при открытии основного окна**. Если приложение уже было открыто в 08:59:07, выход релиза сам по себе не запускает повторную проверку. Если проверка находит новую версию, внутри окна появляется кнопка «Новая версия 2.8.1». Если стартовая проверка завершилась ошибкой или тайм-аутом, интерфейс возвращается в исходное состояние без сообщения об ошибке. Ручная проверка в **NABIRASHKA → Обновления** показывает результат или ошибку. [Запуск проверки в v2.7.9](https://github.com/veitnemed/touch_typing/blob/v2.7.9/app/LiveStudio.cs#L110-L115) · [Код обновлений Windows в v2.7.9](https://github.com/veitnemed/touch_typing/blob/v2.7.9/app/LiveUpdates.cs)

К моменту публикации Windows ZIP и `SHA256SUMS.txt` уже были загружены на GitHub. При проверке `releases/latest` возвращал именно `v2.8.1`. [Данные последнего стабильного релиза](https://api.github.com/repos/veitnemed/touch_typing/releases/latest)

На этом компьютере файл состояния `%LOCALAPPDATA%\Nabirashka\updates\current.json` уже указывает на `2.8.1`. Он изменён в **09:21:25**, а наблюдавшийся процесс `Nabirashka-2.8.1.exe` запущен из папки обновлений в **09:21:58** 8 декабря по Москве. Это подтверждает, что обновлённая версия уже используется. По текущему состоянию нельзя установить, была ли 2.7.9 открыта в момент публикации и чем завершилась её стартовая проверка.

## Как устроен проект

Набирашка — офлайн-тренажёр слепой печати, горячих клавиш и рабочих сценариев Live. В Live есть учебные среды браузера, редактора, терминала и рабочего стола. Windows и Linux используют разные интерфейсы и общий движок занятий.

| Часть | Где смотреть | Что делает |
| --- | --- | --- |
| Запуск из клона | `run.py` | Выбирает готовый архив платформы из `app/packages/`, сверяет SHA-256 перед первой распаковкой, использует кэш и запускает приложение. |
| Windows x64 | `app/App.cs`, `app/LiveStudio.cs`, `app/windows/TouchTyping.Windows.csproj` | Интерфейс на C# и WPF под .NET Framework 4.8. Обычный запуск открывает `LiveStudio`, если рядом есть движок. В проект включены исходники `app/*.cs`. |
| Linux x64 | `app/linux/touch_typing.py`, `app/linux/platform_linux.py`, `app/linux/style.css` | Интерфейс на Python с GTK 4, PyGObject и Cairo. `platform_linux.py` связывает его с движком. |
| Общий движок | `app/linux/engine/TouchTyping.Engine.csproj`, `Program.cs` и файлы `PracticeService*.cs` в той же папке | .NET 10. Собирается для обеих платформ, хотя исходники лежат в `app/linux/engine/`. Интерфейсы запускают движок отдельным процессом и обмениваются сообщениями JSON через stdin/stdout. Windows-клиент находится в `app/PracticeEngineClient.cs`. |
| Тренировки и профиль | `app/Core.cs`, `app/PracticeRecords.cs`, `app/ShortcutProfile.cs`, `app/linux/engine/TypingRun.cs`, `app/linux/engine/LabCatalog.cs` | Прогресс и настройки, прохождение печати, наборы горячих клавиш и каталог задач Live. Часть файлов из `app/` подключена к обоим проектам C#. |
| Обновления | `app/LiveUpdates.cs`, `app/linux/app_update.py`, `app/linux/engine/GithubRelease.cs`, `AppUpdate.cs` и `UpdateInstallation.cs` в папке движка | Интерфейс делегирует проверку, скачивание, проверку архива и подготовку установки движку. Windows хранит версии обновлений в `%LOCALAPPDATA%\Nabirashka\updates`. |
| Справка и ресурсы | `README.md`, `app/README.md`, `app/CONTRIBUTING.md`, `app/docs/`, `app/assets/` | Пользовательское руководство, требования к изменениям курса, заметки о релизах, изображения, шрифты и звуки. |

Прогресс хранится отдельно от программы. На Windows основной файл — `%LOCALAPPDATA%\TouchTypingStudio\progress.xml`. На Linux — `$XDG_DATA_HOME/TouchTypingStudio/progress.xml`, а без `XDG_DATA_HOME` используется `~/.local/share/TouchTypingStudio/progress.xml`. Кэш распаковки `run.py` версионируется и отделён от профиля.

## Запуск, тесты и выпуск

- **Запуск на этом ПК.** Из корня клона `py run.py` запускает готовый Windows ZIP. Команда `py run.py --version` выводит закреплённую версию без запуска программы. Для `python3 run.py` на Linux потребуется соответствующий Linux-архив, который исключён из этого клона.
- **Сборка.** `app/build.ps1` готовит Windows-сборку. Сценарии `app/windows/build-release.sh` и `app/linux/build-release.sh` собирают содержимое пакетов для своих платформ. В обоих пакетах движок .NET 10 поставляется вместе с приложением.
- **Тесты.** Примеры проверок общего кода и обновлений — `dotnet run --project app/linux/tests/SharedRegression.csproj -c Release` и `dotnet run --project app/linux/tests/AppUpdateTests.csproj -c Release` из корня. Нативные проверки Linux собраны в `app/linux/tests/`. Windows-проверка `app/windows/Test-OrdinaryWpfLaunch.ps1` предназначена для GitHub Actions. Некоторые CI-проверки используют архивы предыдущих версий, которые в этот клон не загружены.
- **Публикация.** `release-packages.yml` проверяет пакеты Windows и Linux, загружает их в черновик GitHub Release вместе с `SHA256SUMS.txt` и манифестом `update.json` для стабильного релиза. После повторной проверки загруженных файлов GitHub Actions публикует релиз. При подготовке нового выпуска инструкция проекта требует обновить версии в `run.py` и проектах .NET, а также контрольные суммы архивов. [Публикация пакетов](https://github.com/veitnemed/touch_typing/blob/79450962fd8bb013c4d9b2d004a0a8ccf1b7bc54/.github/workflows/release-packages.yml)
