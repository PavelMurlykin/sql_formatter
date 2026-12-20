# Проверка поставки T-SQL Formatter 1.0.0

В исторических отчётах используются публичные псевдонимы для файлов настройки,
проверочных наборов SQL и внешнего анализатора. Исходные профили и соответствия
хранятся локально. Публичный манифест поставки содержит установочные файлы и CLI,
а отчёт проверок профилей использует только псевдонимы.

## Полные профили JSON v2 — 20 декабря 2026 года

Поставка версии 1.0.0 пересобрана с поддержкой `materializedDefaults`.
Формат содержит все 632 нативных правила. Записанные значения по умолчанию
сохраняют наследование и прежний набор активных переопределений.

- Для трёх локальных полных профилей подтверждено совпадение исходных активных
  правил и эффективных значений всех 632 параметров. На 1 254 SQL-примерах в
  четырёх режимах проверены 15 048 сравнений с исходными профилями. Текст,
  правки и диагностика совпали во всех случаях.
- Пройдены 1 938 тестов ядра, 150 golden-тестов, регрессии установщика SSMS 20
  и четыре варианта интерфейса настроек.
- Все четыре VSIX проверены с импортом полных профилей, сохранением настроек,
  повторным импортом и сравнением с комплектным CLI. С исходными профилями
  побайтово совпали 864 SQL-результата из извлечённых пакетов, включая случаи
  преобразования табличных данных и результаты CLI.

Контрольные суммы поставки находятся в [манифесте](release-manifest.json),
проверки полных профилей под публичными псевдонимами — в
[отчёте](profile-verification.json). Логи и сравнения сохранены в
`artifacts/full-profile-check/`. Оригинальные профили и версии с полным набором
параметров находятся в игнорируемом локальном каталоге. Установка новых VSIX
непосредственно в рабочие IDE отдельно не проверялась.

## Проверка после переноса локальных данных — 20 декабря 2026 года

Поставка версии 1.0.0 пересобрана с обновлёнными путями и псевдонимами.
Профили, исходные значения и карты соответствия находятся в игнорируемом
локальном каталоге `local/profiles/`. Скрипт сборки проверяет этот набор на месте.

- С локальными данными пройдены все 1 934 теста ядра и 150 golden-тестов.
- Без локальных данных успешно выполнены 1 540 тестов ядра и 145 golden-тестов.
  Сценарии, которым нужны локальные файлы, отмечены как пропущенные.
- Подтверждены четыре VSIX, установщик SSMS 20, четыре варианта интерфейса,
  69 сочетаний профиля и SQL и девять вариантов преобразования результатов
  запросов. Пройден smoke CLI из локального NuGet-пакета.
- Проверка воспроизводимости локального снимка прошла для всех 977 путей.
- Внешний анализатор проверен на синтетических входах через локальный адаптер,
  пройдены все 12 интеграционных сценариев сравнения диагностики.

Актуальные контрольные суммы установщиков и CLI приведены в
[манифесте](release-manifest.json), а результаты проверок извлечённых библиотек —
в [отчёте](profile-verification.json). Лог — `artifacts/privacy-release.log`.
Интерактивная установка пересобранных расширений отдельно не проверялась.

## Пересборка с исправлением окна настроек — 20 декабря 2026 года

Обновлены четыре VSIX для Visual Studio 2022/2026 и SSMS 20/22 и пакет CLI 1.0.0.
Поставка предназначена для локальной установки. Инструкции доступны
[на русском](README.ru.md) и [на английском](README.en.md).

- Сборка Release завершилась без ошибок и предупреждений с SDK 11.0.101
  (SDK 10 из `global.json` на проверочной машине отсутствовал). Целевые платформы
  сохранены: .NET Framework 4.7.2 и .NET 10.
- Прошли 1 934 теста ядра, 150 эталонных сценариев и регрессии установщика SSMS 20.
- Во всех четырёх вариантах RU/EN × светлая/тёмная тема проверено окно настроек
  при обычном размере 1280 × 860 и минимальном 1000 × 680. Кнопка **Сохранить**
  полностью видна в начале и конце прокрутки, обе кнопки правил окружения
  доступны в конце прокрутки, действия диалога помещаются в окне. Проверено
  сохранение через кнопку без закрытия окна.
- Четыре VSIX прошли проверку состава и целевых поколений IDE. Библиотеки каждого
  пакета совпали с CLI на 69 сочетаниях профиля и SQL и девяти вариантах
  преобразований результатов запросов. Проверены импорт, сохранение профилей,
  идемпотентность, функции анализа/истории/окружений и правила ProfileA.
- Локальный CLI установлен из собранного NuGet-пакета, проверены форматирование
  stdin и статический анализ TSQL001.

В ходе этой проверки SHA-256 всех девяти файлов совпали с манифестом выпуска.
Хэши трёх локальных профилей и четырёх VSIX совпали с отчётом проверки профилей.
В текущем [манифесте](release-manifest.json) указаны только распространяемые пакеты,
а [отчёт проверок](profile-verification.json) содержит результаты с псевдонимами.
Лог сборки — `artifacts/settings-layout-2026-12-20/build-release-final.log`, снимки
окна — `artifacts/settings-ui/*-general-bottom*.png`.

Проверка интерфейса использовала отдельный WinForms-хост общих элементов управления.
Установка пересобранных VSIX в рабочие IDE и проверка разных DPI остаются открытыми.
Результаты DatasetA, DatasetB и установленной VS 2022 относятся к поставке от
18 декабря и приведены ниже.

---

# Проверка поставки 1.0.0 от 18 декабря 2026 года

Итог шестого этапа ProfileA.

## Сборка и содержимое

| Пакет | Версия |
| --- | --- |
| [Visual Studio 2022](TSqlFormatter.VS2022.vsix) | 1.0.0 |
| [Visual Studio 2026](TSqlFormatter.VS2026.vsix) | 1.0.0 |
| [SSMS 20](TSqlFormatter.SSMS20.vsix) | 1.0.0 |
| [SSMS 22](TSqlFormatter.SSMS22.vsix) | 1.0.0 |
| [CLI для .NET 10](TSqlFormatter.Tool.1.0.0.nupkg) | 1.0.0 |

Манифесты VSIX содержат названия T-SQL Formatter без Preview или Experimental. Целевые поколения IDE и архитектуры проверены штатным `Verify-Vsix.ps1`. Версия CLI тоже 1.0.0. Локальная сборка прошла без ошибок и предупреждений с SDK 11.0.101, который был доступен на проверочной машине. Целевые платформы остались .NET Framework 4.7.2 и .NET 10.

Прошли 1 934 теста ядра и 150 сравнений с эталонами, регрессии установщика SSMS 20, четыре сочетания языка и темы окна настроек. Сравнение библиотек из четырёх VSIX и CLI дало одинаковый результат для 69 сочетаний профиля и SQL и девяти вариантов результатов запросов. Дополнительно проверены новые правила комментариев по отдельности и их отключение, ограничения ширины вложенных REPLACE и предпросмотр защищённой области. Для двух профилей SQL Complete 38 результатов совпали с предыдущим CLI. Три JSON повторно импортированы, сохранение и выбор профиля проверены.

Манифест и отчёт повторного импорта обновлены для пересборки от 20 декабря (см. выше).

## DatasetA и DatasetB

ExternalAnalyzer 1.8.2928, SQL 150, 530 действующих правил. Форматирование выполнено из пакета CLI 1.0.0 с профилем из `release/`. Диагностика сопоставлена по файлу, правилу, уровню, координатам и сообщению в прямом и обратном порядке. Проверки проводились на копиях SQL.

| Набор и режим | Файлов | Полный вывод ошибок | Полный вывод предупреждений | Ошибок / предупреждений в критерии форматирования |
| --- | ---: | ---: | ---: | ---: |
| DatasetA, контрольный снимок, обычный | 7 052 | 1 | 5 814 | 0 / 52 |
| DatasetA, контрольный снимок, явная команда | 7 052 | 1 | 5 762 | 0 / 0 |
| DatasetA, рабочий снимок, обычный | 7 095 | 1 | 5 813 | 0 / 52 |
| DatasetA, рабочий снимок, явная команда | 7 095 | 1 | 5 761 | 0 / 0 |
| DatasetB, три контрольных варианта (каждый) | 403 | 0 | 0 | 0 / 0 |
| DatasetB, рабочий снимок | 403 | 0 | 22 | 0 / 0 |

В каждом наборе DatasetA явная обработка устраняет 51 FM0255 и 1 CV0268 в одной защищённой области. Результат с сохранённой парой директив и после её снятия на отдельной копии одинаков по диагностике. Максимальная ширина цепочки — 114 при лимите 160. Все 66 REPLACE и COLLATE, строковые значения и порядок выполнения подтверждены сравнением токенов. Добавлен один завершитель RETURN. Обычный прогон сохраняет все 1 054 защищённых участка контрольного снимка и 1 062 участка рабочего снимка. При явной команде в каждом наборе изменяется одна область. Повторное форматирование всех проверенных файлов завершилось с кодом 0. Прироста ошибок и предупреждений относительно результатов этапа 4 нет.

Три проверенных RD0249 в двух файлах DatasetA исключены из критерия форматирования по решению этапа 5. Они сохраняются в полном выводе, включая позиции. Остальные исключения DatasetA относятся к изменениям кода и значениям литералов. Критерий применяется отдельно от конфигурации линтера.

Три контрольных варианта DatasetB с 64, 10 и 0 парами директив сохранили по 710 рекомендаций и побайтово совпали с результатом этапа 4. Во всех трёх по 56 вызовов CONCAT для логирования и 41 оконной функции размещены на одной строке. Отдельно проверен актуальный состав рабочего дерева. В 401 проектном SQL-файле осталось 13 предупреждений по именованию, типам, рекурсии и индексу. Ещё два корневых служебных скрипта дают 9 предупреждений о контексте выполнения и правилах SSDT. Общий результат для текущего набора — 22 предупреждения и 720 рекомендаций. Эти предупреждения связаны с правкой кода, именованием и классификацией скриптов. После форматирования отсутствует прирост по каждому файлу и правилу.

## Проверка установленной IDE

В выделенном тестовом профиле Visual Studio 2022 17.14.38010.16 активированы компоненты VSIX версии 1.0.0. Пройдены форматирование документа и выделений CONCAT/оконных функций, Undo, форматирование при сохранении с побайтовой сверкой с CLI. На защищённой цепочке проверены обычная команда, отмена предпросмотра, применение, повторная команда, одна Undo и сохранение с неприкосновенной защитой.

Для VS 2026, SSMS 20 и SSMS 22 подтверждены сборка, состав VSIX и исполнение общих библиотек из распакованных пакетов. Интерактивные сценарии в этих установленных IDE для версии 1.0.0 отдельно не запускались.

При необходимости повторно импортируйте локальный профиль `local/profiles/source/ProfileA.json`. Правила форматирования и ограничения описаны в [русском руководстве](../docs/user-manual.ru.md) и [английском руководстве](../docs/user-manual.en.md).

---

# Архив проверок предыдущих версий

Ниже приведены исторические результаты и ограничения для прежних пакетов.

# Проверка поставки ProfileA от 17 декабря 2026 года

Проверены VS 2022 и 2026 **0.2.18**, SSMS 20 и 22 **0.6.17**, CLI
**0.1.0-preview.11** и три профиля. После [обновления](README.ru.md)
повторно импортируйте JSON и проверьте настройки проекта.

## Сборка и пакеты

- `scripts/Build-Release.ps1 -SkipRestore` выполнен с локальными зависимостями
  и SDK 11.0.101. SDK 10 из `global.json` на машине отсутствует. Целевые
  платформы сохранены. Сборка прошла без ошибок и предупреждений.
- Прошли 1 860 тестов ядра, конфигурации и CLI и 150 сравнений с эталонами.
  Пропусков нет. Проверены сценарии резервирования и обновления SSMS 20
  в тестовых каталогах и окно настроек WinForms на русском и английском языках
  в светлой и тёмной темах.
- Для четырёх распакованных VSIX проверены повторный импорт, замена профилей,
  выбор активного профиля и чтение сохранённых настроек. Сравнение с CLI из
  nupkg дало одинаковый результат для всех 69 сочетаний профиля и SQL
  (31 для ProfileA и по 19 для двух других) и 9 сценариев результатов запросов.
  Проверены локальная установка CLI, форматирование и `--analyze`.
- Сверены SHA-256 всех девяти файлов [манифеста](release-manifest.json),
  четырёх VSIX и трёх JSON [отчёта по профилям](profile-verification.json).
  Три JSON совпадают с исходными профилями. Библиотеки ядра и конфигурации
  одинаковы у CLI и VSIX. Обе поставки используют ScriptDom 180.107.0
  для соответствующей платформы (net8.0 у CLI и net472 у VSIX).

## ExternalAnalyzer и ProfileA

ExternalAnalyzer 1.8.2928, SQL 150, 530 действующих правил. Уровни, исключения
и список устаревших объектов сохранены. Диагностика сопоставлена по файлу и ID
в обоих порядках обхода. Все проверки проведены на копиях без исполнения SQL.

| Контроль | Файлов | Ошибок после | Предупреждений после | Рекомендаций после |
| --- | ---: | ---: | ---: | ---: |
| Однострочные выражения | 12 | 0 | 0 | 0 |
| Разметка | 10 | 0 | 0 | 6 |
| Совместимость с SQL 150 | 37 | 0 | 0 | 10 |
| Ранее чистые файлы с регрессиями | 15 | 0 | 0 | 163 |
| Диагностическая выборка | 54 | 0 | 436 | 766 |
| Контрольный снимок старого проекта | 7 052 | 1 | 5 862 | 20 551 |
| Обновлённый проект | 7 095 | 1 | 5 861 | 20 627 |
| Второй проект, по отдельности с 64, 10 и 0 парами директив | 403 | 0 | 0 | 710 |

На 54 файлах абсолютная проверка не прошла. По сравнению с предыдущим
этапом устранено 75 предупреждений. Рост числа ошибок или предупреждений
в любом файле по отдельному ID отсутствует и на 54 файлах, и на полном снимке.
Дополнительно прошли тесты инструмента сравнения, проверки рекомендаций
и проверка 52 примеров профиля с намеренным отключением отдельных правил.

На 7 052 файлах до форматирования была 1 ошибка и 40 085 предупреждений.
Повторный `--check` вернул 0 на всех частях набора. Совпали 191 839 токенов
данных и тексты 1 054 защищённых областей. Обновлённый результат объединяет
6 997 идентичных по SHA-256 файлов и отдельный прогон 98 изменённых и новых.

**Критерий форматирования пока не выполнен.** Для контрольного снимка
исключены 5 749 случаев изменения кода, включая одну ошибку, и 11 случаев
с табуляцией внутри литералов, где замена меняет значение. В обоих снимках
остаются 103 предупреждения в 32 файлах. Из них 52 находятся под директивами
отключения форматирования, 46 связаны с оформлением комментариев, 2 требуют
переноса комментария в MERGE, 3 относятся к скобкам имён со смешанными
алфавитами. Уровни правил линтера не менялись.

На трёх вариантах второго проекта совпали позиции рекомендаций в выражениях
и их содержание. Во всех вариантах сохранены 56 однострочных вызовов CONCAT
для логирования и 41 оконная функция в одну строку.

## Установленная Visual Studio 2022

В Visual Studio Community 17.14.38010.16 проверен пакет 0.2.18
в отдельном тестовом профиле. Сверены хеши DLL расширения и манифеста.
Через EnvDTE проверены команда форматирования документа, повторный запуск,
выделения оконной функции и CONCAT, отмена и форматирование при сохранении.
Файл на диске совпал с выводом CLI побайтово. В журнале VS отмечена
ошибка загрузки PkgDefMgmt.dll диспетчером расширений. Проверенные
команды отработали. Обычный профиль пользователя не изменялся.
VS 2026, SSMS 20 и SSMS 22 в рамках этой проверки не запускались.

## English summary

The four VSIX packages and CLI passed 2,010 tests and the settings checks.
All four packages matched the CLI on 69 SQL/profile cases and 9 result scenarios.
Installed-host tests ran only in an isolated Visual Studio 2022 profile.
Document, repeat, selection, undo and format-on-save checks passed. The saved
bytes matched the CLI. The VS extension manager logged a PkgDefMgmt.dll load error.

ExternalAnalyzer ran all 530 enabled rules at compatibility level 150. All three
403-file variants finished with zero errors and warnings. On the older project,
the formatting target is still open. After separating changes to code and literal
values, 103 warnings remain in 32 files in both snapshots. The unfiltered totals
are shown above. The linter configuration was unchanged. No SQL was executed.

## Архив проверок предыдущих поставок

## Проверка поставки ProfileA от 15 декабря 2026 года

В локальную поставку вошли VS 2022 и 2026 **0.2.17**, SSMS 20 и 22 **0.6.16**,
CLI **0.1.0-preview.10** для .NET 10 и три профиля.
[Инструкция по обновлению](README.ru.md) описывает повторный импорт после обновления.

### Сборка и пакеты

- `scripts/Build-Release.ps1 -SkipRestore` выполнен с локальными зависимостями
  и SDK 11.0.100. На машине нет SDK 10 из `global.json`. Целевые платформы сохранены.
  Сборка прошла без ошибок и предупреждений.
- Прошли 1 759 тестов ядра, конфигурации и CLI и 150 golden-тестов. Пропусков нет.
  Проверены установка и обновление SSMS 20 в тестовых каталогах, а также редактор
  настроек WinForms на русском и английском языках в светлой и тёмной темах.
- Для каждого из четырёх распакованных VSIX проверены замена сохранённых профилей,
  выбор профиля по умолчанию, повторное чтение настроек и 9 сценариев обработки
  результатов запросов. Для ProfileA проверены 31 сценарий SQL, для двух других
  профилей — по 19. Все 69 файлов в каждом пакете побайтово совпали с результатом
  CLI из поставляемого nupkg. В 12 примерах с однострочной и многострочной
  записью результат совпал с эталоном.
- Проверены локальная установка CLI, форматирование и `--analyze`. Сверены SHA-256
  всех девяти файлов [манифеста](release-manifest.json), четырёх VSIX и трёх JSON
  [отчёта по профилям](profile-verification.json). Все три профиля совпадают
  с исходными файлами в `examples/profiles/`.

### ExternalAnalyzer и ProfileA

Использованы CLI и JSON из `release/`, ExternalAnalyzer 1.8.2928, SQL 150 и 530 действующих
правил с исходными уровнями и исключениями. Проверка выполнена через
`scripts/Verify-ProfileALint.ps1` в двух порядках обхода до и после форматирования.
В каждой копии из 403 файлов до форматирования было 0 ошибок, 19 предупреждений
и 730 рекомендаций.

| Вариант копии | Файлов | Ошибок после | Предупреждений после | Рекомендаций после |
|---|---:|---:|---:|---:|
| Все 64 пары директив сохранены | 403 | 0 | 0 | 710 |
| Сняты 54 пары вокруг логирования и окон | 403 | 0 | 0 | 710 |
| Все пары сняты | 403 | 0 | 0 | 710 |
| Контрольные примеры из `SingleLine` | 12 | 0 | 0 | 0 |

Повторный `--check` прошёл без изменений. Все 1 209 отформатированных файлов побайтово
совпали с результатами этапа 5. Диагностика совпала по всем полям. В отчёте
с исходными директивами изменился только порядок ключей в объектах JSON.
Сохранены UTF-8 с BOM, CRLF и завершающий `GO`. В основном варианте 56 вызовов
`CONCAT` для логирования и 41 оконная функция записаны по одному выражению в строке.
Оставшиеся 10 защищённых участков сохранены. Состав рекомендаций не изменился
по сравнению с этапом 5. Внешний набор тестов ExternalAnalyzer от 13 декабря повторно
не запускался.

### Установленная Visual Studio 2022

В VS 2022 Community **17.14.37906.3 x64** расширение из VSIX развёрнуто
в отдельном экспериментальном профиле. Сверены хеши манифеста и трёх DLL.
В качестве проектного `.tsqlformatter.json` использован поставляемый ProfileA.
Через EnvDTE на тестовом файле с представлением и процедурой проверены
форматирование всего документа, отдельные выделения оконной функции и
`CONCAT`, отмена каждой правки и форматирование при сохранении. Текст за
границами выделения сохранился. Файл на диске совпал с выводом CLI побайтово.

Основной профиль IDE не менялся. Запуск в установленных VS 2026, SSMS 20 и
SSMS 22 не проверялся. Команды SQL не выполнялись.

### English summary

The **2026-12-15** local preview contains VS **0.2.17**, SSMS **0.6.16** and CLI
**0.1.0-preview.10**. See the [upgrade and reimport instructions](README.en.md).
The build used installed SDK 11.0.100 with cached dependencies because SDK 10
was unavailable. Target frameworks are unchanged. All 1,759 core, configuration
and CLI tests and 150 golden tests passed. The SSMS 20 installer regression
tests and the Russian and English settings editor tests in both themes passed.

All four extracted VSIX libraries passed saved-profile replacement, persistence
and nine query-result cases. Each matched the packaged CLI byte for byte on
69 files across three profiles, including 12 single-line fixtures. The CLI
installed locally and passed formatting and analysis checks. All nine manifest
hashes and the package and profile hashes in the verification report matched.

With the shipped ProfileA profile, ExternalAnalyzer 1.8.2928 (SQL 150, 530 active rules)
reported **zero errors and zero warnings** in each of three 403-file snapshots
with 64, 10 and zero directive pairs. Each started with 19 warnings and 730 hints
and ended with 710 hints. Both traversal orders agreed. All 1,209 formatted files matched
stage 5 byte for byte. All diagnostic fields matched, with a different JSON key
order in one report. A second formatting check found no
changes. All 12 fixtures passed without diagnostics. The external ExternalAnalyzer
test corpus from December 13 was outside this run.

Installed VS 2022 Community **17.14.37906.3 x64** passed document formatting,
separate window and `CONCAT` selections, undo for each edit and format on save
in an isolated experimental profile using the shipped project JSON. Saved bytes
matched the CLI. The main IDE profile was untouched. Installed VS 2026, SSMS 20
and SSMS 22 were not exercised. No SQL statements were executed.

---

## Проверка поставки ProfileA от 13 декабря 2026 года

В `release/` находятся локальные preview-пакеты VS 2022 и 2026 **0.2.16**,
SSMS 20 и 22 **0.6.15**, CLI **0.1.0-preview.9** для .NET 10 и три профиля.
Сверены SHA-256 всех девяти файлов из [манифеста](release-manifest.json).
[Инструкция по обновлению](README.ru.md) включает повторный импорт профиля.

| Проверка | Результат |
|---|---|
| Сборка | `Build-Release.ps1 -SkipRestore` с установленным SDK 11.0.100 и локальными зависимостями. SDK 10 из `global.json` на машине отсутствовал. Целевые платформы сохранены. |
| Автотесты | 1 677 проверок ядра, конфигурации и CLI, 150 golden-тестов. Пропущенных и упавших тестов нет. Пройдены тесты скрипта установки SSMS 20 и настроек на русском и английском в обеих темах. |
| Четыре распакованных VSIX | Для каждого проверены три профиля, повторный импорт и сохранение, 57 сценариев форматирования, 9 сценариев обработки результатов и побайтное совпадение 57 полных файлов с CLI. [Машинный отчёт](profile-verification.json). |
| CLI из nupkg | Локальная установка и проверка форматирования и анализа. Полный прогон проекта и 37 корректных примеров SQL 150 выполнен распакованным CLI с поставляемым JSON. |
| ExternalAnalyzer 1.8.2928, SQL 150 | При штатных 530 правилах в копии 403 файлов после форматирования 0 ошибок и 0 предупреждений в каждом файле. Сверены 710 рекомендаций. Повторный запуск оставил все файлы без изменений. |

### Установленная Visual Studio 2022

В отдельном экспериментальном профиле VS 2022 проверены форматирование всего
документа, выделения, отмена обеих правок и форматирование при сохранении.
На файле синтетического проекта SSDT команда ExternalAnalyzer показала три замечания
к регистру и одно к отсутствующему `GO`. После форматирования и сохранения
в UTF-8 с BOM замечаний нет. С унаследованным `charset = utf-8` редактор
снял BOM и ExternalAnalyzer сообщил об ошибочной кодировке. Для этого стиля
используйте `charset = utf-8-bom` и `end_of_line = crlf` у `[*.sql]`.

Проверка не включала установку VSIX в основной профиль. Запуск в установленных
VS 2026, SSMS 20 и SSMS 22 не проверялся. Базы данных не развёртывались.

### Ограничения внешнего набора

Из 2 347 тестовых SQL ExternalAnalyzer полная проверка выполнена для 2 310.
Для 8 исходников недоступен разбор, для 29 срабатывают исключения правил.
Эти 37 проверок остались незавершёнными как до, так и после форматирования.
По доступным результатам нет роста числа ошибок и предупреждений по правилу
в отдельном файле. Отдельно проверены 37 корректных примеров SQL 150.
Во всех 37 после форматирования 0 ошибок и 0 предупреждений.
[Подробности проверки и причины ограничений](../docs/development/profile-a-linter-plan.ru.md).

### English summary

The **2026-12-13** preview includes VS **0.2.16**, SSMS **0.6.15** and CLI
**0.1.0-preview.9**. All nine manifest hashes matched. The build used SDK
11.0.100 with existing dependencies because the pinned .NET 10 SDK was unavailable.
The CLI still targets .NET 10. All 1,677 core, configuration and CLI tests and
150 golden tests passed. Each of the four extracted adapters produced byte-identical
output to the CLI on 57 files across three profiles. Settings checks passed in
both languages and themes.

A separate installed VS 2022 test profile verified document and selection
formatting, undo, format on save and the ExternalAnalyzer file command. Four findings
cleared after formatting and saving with a UTF-8 BOM. Visual Studio can remove
the BOM if `.editorconfig` specifies `charset = utf-8`. See the
[installation guide](README.en.md). Installed VS 2026 and SSMS hosts were not tested.

The packaged CLI and 530 active ExternalAnalyzer rules reported zero errors and warnings
on each of 403 formatted project files. All 710 hints were reviewed. Of 2,347
external test inputs, 2,310 completed. Eight parse failures and 29 rule failures
remain incomplete. Separately, all 37 SQL 150 counterparts passed with zero
errors and warnings. No database was deployed.

---

## Консолидированная поставка VS 0.2.15 / SSMS 0.6.14 — 2026-11-13

Файлы этой поставки включали этапы **1–11**, в том числе TSV из буфера
обмена → IN/INSERT/статистика и исправленный предпросмотр. Реализация этапа 11 —
коммит `d748473`; эта поставка закрывает локальную консолидацию и документацию
этапа 12. Пакеты остаются локальными preview без публикации и цифровой подписи.

| Файл | Версия | Цель |
|---|---|---|
| TSqlFormatter.VS2022.vsix | 0.2.15 | VS 17.14–17.x, amd64 |
| TSqlFormatter.VS2026.vsix | 0.2.15 | VS 18.x, amd64 |
| TSqlFormatter.SSMS20.vsix | 0.6.14 | SSMS 20, x86; комплектный Install-SSMS20.ps1 |
| TSqlFormatter.SSMS22.vsix | 0.6.14 | SSMS 22.x, amd64 |
| TSqlFormatter.Tool.0.1.0-preview.8.nupkg | 0.1.0-preview.8 | CLI, .NET 10 Runtime |

## Автоматические проверки текущей поставки

Windows, .NET SDK 10.0.401, Release. `scripts/Build-Release.ps1 -SkipRestore`
завершился успешно: **0 ошибок, 0 предупреждений**.

| Проверка | Результат |
|---|---|
| Решение | 1583 Core/Configuration/CLI + 145 golden = **1728** тестов; все прошли, пропусков нет |
| Verify-Vsix | Все 4 пакета: identity, диапазон IDE, архитектура и обязательные библиотеки |
| Профили из VSIX | **228 сочетаний**: 4 пакета × 3 профиля × 19 SQL-примеров; импорт/хранение, токены и идемпотентность; одинаковый вывод всех 57 сочетаний на пакет |
| Этапы 3/9/10 из VSIX | Все 4 пакета: анализ/проектные переопределения, история/лимиты/метаданные, окружения/приоритет PROD/UNKNOWN, независимый поиск опасных операторов |
| Этап 11 из VSIX | Все 4 пакета: кавычки/табуляции/переносы TSV, пределы и отклонение неверных входов, статистика 2 числовых ячеек/сумма 3.5/среднее 1.75, отсутствие чисел, точное накопление/отказ при потере точности, INSERT 1001 строки как 1000 + 1 |
| Этап 11 с профилями | **36 сочетаний**: 4 пакета × 3 профиля × 3 преобразования (числовой IN, текстовый IN, INSERT с заголовками/экранированием/ISO-датами/NULL); все 9 SQL-результатов на пакет совпали по SHA-256 между хостами |
| Общий UI | RU/EN × light/dark — все 4 варианта, включая TSV-диалоги/валидацию/статистику и видимость первой строки/кнопок предпросмотра при обычном и минимальном размере |
| Установщик SSMS20 | Регрессия обновления/миграции резервных копий пройдена; копии вне путей загрузки IDE |
| CLI из nupkg | Локальная установка preview.8, форматирование stdin с кодом 0 и анализ SELECT * с TSQL001 и кодом 1 |

Проверочные процессы загружают Core/Configuration **из извлечённого готового VSIX**.
SSMS20 проверяется в .NET Framework x86, остальные — x64. Для SSMS предварительно
загружается установленный ScriptDom, движок использует комплектный ScriptDom 18.
Проверки этапа 11 выполняют API библиотеки, не команды редактора внутри IDE.
Исходный системный буфер обмена этими пакетными сценариями не используется.

Три нативных JSON-профиля и скрипт установки SSMS20 не изменились. CLI повторно
упакован с текущими общими библиотеками; версия preview.8 и интерфейс сохранены.
Команды IN/INSERT/статистики и проверки опасных операторов относятся к IDE;
CLI `--analyze` по-прежнему использует TSQL001–TSQL005.

SHA-256 всех **9** установочных файлов/профилей — в
[release-manifest.json](release-manifest.json). Результаты каждого VSIX, архитектура,
хэш и поле `queryResults` (9 случаев, совпадение вывода, проверенные функции) — в
[profile-verification.json](profile-verification.json). Обычные 57 профильных
случаев и 9 TSV-случаев в отчёте считаются отдельно.

Лог конвейера: `artifacts/release-stage11-2026-11-13/build-release.log`; TRX —
`artifacts/release-tests/`; извлечённые пакеты — `artifacts/release-profile-smoke/`,
TSV-результаты каждого пакета — `output/query-results/`; UI —
`artifacts/settings-ui/*-tsv-*.png`. Это локальная диагностика, она не включается
в коммит или дистрибутивы.

## Установленные IDE: отдельная проверка реализации

**Свежая установка именно этих пересобранных VSIX в этом проходе не выполнялась.**
Автоматические API/UI-сценарии не подтверждают работу служб каждой IDE.

Ранее 2026-11-13 реализация этапа 11 проверена в установленной
**VS2022 17.14.37710.0 x64**, расширение **0.2.15**: IN у курсора, INSERT по
выделению с заголовками/экранированием Unicode, один Undo для каждой вставки,
отмена предпросмотра, статистика 4 ячеек (2 числовые, сумма 3.5, среднее 1.75).
SQL в итоге остался исходным/сохранённым, системный буфер восстановлен, документ
закрыт. Это предыдущая сборка той же версии, не новая установка текущих файлов.
Подробности, способ обновления DLL и границы — в
[отчёте реализации этапа 11](../docs/development/stage-11-validation.md).

Внутри VS2026/SSMS20/SSMS22 этап 11 не запускался. Реальный подключённый грид,
COM ResultsGrid, схема/IDENTITY и живой контекст сервера/БД не проверялись;
пакетные данные синтетические. SQL не исполнялся и подключения не открывались.
Предыдущие установленные проверки этапов 3/9/10 датированы отдельно в их отчётах.

## Повторение и установка

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build-Release.ps1 -SkipRestore
```

Без восстановленных зависимостей уберите `-SkipRestore`. Только API/профили готовых
пакетов: `scripts/Verify-ReleaseProfiles.ps1`. Конвейер обновляет `release/`, но
не устанавливает расширения в IDE. Установка и безопасные синтетические сценарии
IN/INSERT/Undo/отмены/статистики без выполнения SQL описаны в
[RU](README.ru.md) / [EN](README.en.md), полная семантика — в руководствах.

## English — current consolidated delivery

The **2026-11-13** delivery contains stages **1–11**: VS2022/VS2026
**0.2.15**, SSMS20/SSMS22 **0.6.14**, and repacked CLI **0.1.0-preview.8** with
unchanged CLI behavior. Native profiles and the SSMS20 installer script are
unchanged. This completes stage 12's local consolidation/documentation, without
public publication, signing or a stable-release claim.

Release passes with zero warnings/errors, **1728 tests**, four VSIX checks,
**228** formatting-profile cases, stage 3/9/10 probes, and stage 11 probes from
each extracted package. These test quoted TSV, limits/rejection, exact statistics/
overflow and 1001-row INSERT batching. **36** additional profile/conversion cases
(4 packages × 3 profiles × numeric IN/text IN/INSERT) preserve headers, leading
zeros, Unicode/escaping, ISO dates and NULL. All nine query-result SQL outputs
match across hosts. SSMS20 runs x86, the others x64, loading the bundled libraries.
All four RU/EN/theme UI variants, SSMS20 installer regression and packaged CLI
format/analyze smoke also pass. The JSON manifests record hashes and scoped results.

**These exact rebuilt VSIX files were not freshly installed in this pass.**
The earlier 2026-11-13 installed VS2022 **17.14.37710.0 x64**, extension **0.2.15**,
check used an older build of the same version. It confirmed caret/selection
insertion, one Undo, preview cancel and statistics, with unchanged final SQL and
restored clipboard. VS2026/SSMS20/SSMS22 commands and live connected-grid/schema/
server metadata remain unverified. No SQL execution or connection was used.
Current library probes are separate from editor-service validation.

Use the build command and RU/EN installation guides above to reproduce checks.
Logs and generated SQL stay under `artifacts/`; distributables stay in `release/`.

---

## Предыдущая поставка этапов 1–10: VS 0.2.14 / SSMS 0.6.13 — 2026-11-13

Текущие пакеты в `release/` включают завершённые этапы **1–10**: в том числе
окружения DEV/TEST/PROD и явную проверку опасных команд. Это локальные preview-пакеты,
без публикации и цифровой подписи. Реализация этапа 10 — коммит `3b698cd`;
в этом проходе обновлены дистрибутивы, инструкции и проверки готовых библиотек.

| Файл | Версия | Цель |
|---|---|---|
| TSqlFormatter.VS2022.vsix | 0.2.14 | VS 17.14–17.x, amd64 |
| TSqlFormatter.VS2026.vsix | 0.2.14 | VS 18.x, amd64 |
| TSqlFormatter.SSMS20.vsix | 0.6.13 | SSMS 20, x86; комплектный Install-SSMS20.ps1 |
| TSqlFormatter.SSMS22.vsix | 0.6.13 | SSMS 22.x, amd64 |
| TSqlFormatter.Tool.0.1.0-preview.8.nupkg | 0.1.0-preview.8 | CLI, .NET 10 Runtime |

## Автоматические проверки текущей поставки

Windows, .NET SDK 10.0.401, Release. `scripts/Build-Release.ps1 -SkipRestore`
завершился успешно: **0 ошибок, 0 предупреждений**.

| Проверка | Результат |
|---|---|
| Решение | 1524 Core/Configuration/CLI + 145 golden = **1669** тестов; все прошли, пропусков нет |
| Verify-Vsix | Все 4 пакета: identity, диапазон хоста, архитектура, обязательные библиотеки |
| Профили из готовых VSIX | **228 сочетаний**: 4 пакета × 3 профиля × 19 SQL-примеров; импорт, хранение, токены, идемпотентность; одинаковый вывод для всех 57 сочетаний профиля/SQL |
| Этапы 3 и 9 из готовых VSIX | Все 4 пакета: настройки/переопределения анализа, отключение анализа, несохранённый буфер закрытия, метаданные, возраст/количество снимков и отключение истории |
| Этап 10 из готовых VSIX | Все 4 пакета: сохранение окружений, AND, PROD-приоритет, UNKNOWN без контекста, явный offline-path, миграция старого JSON; независимый поиск DROP/TRUNCATE/UPDATE/DELETE, позиции, отсутствие ложных находок в динамических строках/фильтрованных записях и отказ при ошибке разбора |
| Общий UI | RU/EN × light/dark — все 4 варианта, включая правила окружений, сохранение/отмену/валидацию, цвет/контраст, отдельный PROD-акцент, навигацию и незавершённую проверку |
| Установщик SSMS20 | Регрессия обновления/миграции резервных копий пройдена; копии остаются вне путей загрузки IDE |
| Упакованный CLI | Локальная установка preview.8, форматирование stdin с кодом 0, анализ SELECT * с TSQL001 и кодом 1 |

Проверка извлекает библиотеки **из каждого готового VSIX**, подтверждает загрузку
именно комплектных Core/Configuration и запускает .NET Framework-хост x86 для
SSMS20, x64 — для остальных. Для SSMS предварительно загружается установленный
ScriptDom, движок использует комплектный ScriptDom 18. Это проверка библиотек,
отдельная от служб редактора внутри IDE. Новые сценарии этапа 10 не исполняют SQL.

Три нативных профиля и установочный скрипт SSMS20 не изменились. CLI повторно
упакован с текущими общими библиотеками; его версия и интерфейс остались preview.8.
Команда проверки опасных операторов относится к IDE; CLI `--analyze` по-прежнему
использует TSQL001–TSQL005. Все девять установочных файлов/профилей и их SHA-256 —
в [release-manifest.json](release-manifest.json), результаты по каждому VSIX —
в [profile-verification.json](profile-verification.json), включая поле `environmentSafety`.

Лог: `artifacts/release-2026-11-13/build-release.log`; TRX:
`artifacts/release-tests/`; извлечённые пакеты и SQL: `artifacts/release-profile-smoke/`;
снимки UI: `artifacts/settings-ui/`. Диагностические файлы не входят в поставку.

## Установленные IDE: границы подтверждения

**Свежая установка именно этих пересобранных VSIX в этом проходе не выполнялась.**
Успешная сборка и проверка извлечённых библиотек не подтверждают работу служб IDE.

Ранее, **2026-11-12**, реализация этапа 10 проверена в установленной
**VS2022 17.14.37710.0 x64** с VSIX 0.2.14: временное правило пути PROD, цветная
метка и отдельное предупреждение, четыре находки на строках 2–5, переход к DROP
на строку 2, неизменный исходный SQL и сохранённый буфер. Настройки восстановлены,
тестовый документ закрыт. Это предыдущая сборка той же версии, а не свежая
установка файлов данного выпуска. См. [отчёт этапа 10](../docs/development/stage-10-validation.md).

Внутри VS2026/SSMS20/SSMS22 этап 10 не проверялся. Получение имён живого сервера/БД
SSMS также не проверялось и остаётся best-effort. Предыдущие сценарии анализа и
истории в четырёх IDE относятся к этапам 3 и 9 и перечислены в
[отдельном отчёте](../docs/development/stages-3-9-validation.md). SQL не выполнялся.
Перехват исполнения и окрашивание вкладок не входят в реализацию.

## Повторение

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build-Release.ps1 -SkipRestore
```

Без восстановленных зависимостей уберите `-SkipRestore`. Скрипт обновляет файлы
в `release/`, но не устанавливает расширения в IDE. Установка и отдельный
синтетический сценарий PROD без выполнения SQL описаны в
[RU](README.ru.md) / [EN](README.en.md). После проверки удалите временное правило
окружения и сохраните настройки.

## English — current delivery

The **2026-11-13** delivery contains stages **1–10**: VS2022/VS2026 **0.2.14**,
SSMS20/SSMS22 **0.6.13**, plus repacked CLI **0.1.0-preview.8** with unchanged CLI
behavior. The native profiles and SSMS20 installation script are unchanged.

The Release pipeline passed with zero warnings/errors and **1669 tests**
(1524 Core/Configuration/CLI + 145 golden), four VSIX checks, **228** extracted-
package profile cases, analysis/history probes and new stage 10 probes for all
four packages. These verify environment persistence, AND, PROD precedence, UNKNOWN,
explicit offline paths, legacy migration, independent destructive-statement
detection, positions, false positives and parse rejection. SSMS20 runs x86;
the other probes run x64, loading the extracted Core/Configuration libraries.
All 57 profile/SQL outputs match across hosts. Four RU/EN/theme UI variants,
the SSMS20 installer regression and packaged CLI format/analyze smoke also passed.
Hashes and package-scoped results are in the linked JSON manifests above.

**These exact rebuilt VSIX files were not freshly installed in IDEs in this pass.**
The previous **2026-11-12** installed VS2022 **17.14.37710.0 x64**, VSIX **0.2.14**
check confirmed PROD, four findings, navigation and unchanged SQL, followed by
restoring settings. It used an earlier build of the same version. Stage 10 was
not run inside VS2026/SSMS20/SSMS22; live SSMS server/database capture remains
unverified and best effort. Earlier stage 3/9 host checks are recorded separately.
No SQL execution, execution interception or tab coloring is claimed.

Use the build command and installation guides above to reproduce the checks.
The builder does not install IDE extensions or publish packages. These remain
unsigned local previews; stage 11 and the final consolidated release are pending.

---

## Историческая проверка выпуска VS 0.2.13 / SSMS 0.6.12 — 2026-10-31

Текущие файлы в `release/` включают завершённые этапы 1–9, в том числе настройки
анализа и историю закрытия. Это локальные preview-пакеты без публикации и подписи.

| Файл | Версия | Цель |
|---|---|---|
| TSqlFormatter.VS2022.vsix | 0.2.13 | VS 17.14–17.x, amd64 |
| TSqlFormatter.VS2026.vsix | 0.2.13 | VS 18.x, amd64 |
| TSqlFormatter.SSMS20.vsix | 0.6.12 | SSMS 20, x86; комплектный Install-SSMS20.ps1 |
| TSqlFormatter.SSMS22.vsix | 0.6.12 | SSMS 22.x, amd64 |
| TSqlFormatter.Tool.0.1.0-preview.8.nupkg | 0.1.0-preview.8 | CLI, .NET 10 Runtime |

## Автоматические проверки текущих пакетов

Windows, .NET SDK 10.0.401, Release. `scripts/Build-Release.ps1 -SkipRestore`
завершился успешно; сборка решения — **0 ошибок, 0 предупреждений**.

| Проверка | Результат |
|---|---|
| Решение | 1478 Core/Configuration/CLI + 145 golden = **1623**, все прошли |
| Verify-Vsix | Все 4 пакета: identity, диапазон хоста, архитектура и обязательные библиотеки |
| Профили из готовых VSIX | **228 сочетаний**: 4 пакета × 3 профиля × 19 SQL-примеров; импорт, хранение, токены, идемпотентность; одинаковый вывод для 57 сочетаний профиля/SQL |
| Этапы 3 и 9 в библиотеках VSIX | Все 4 пакета: настройки анализа/истории, проектные переопределения, отключение анализа, несохранённый буфер закрытия, метаданные, возраст/количество и отключение истории |
| Общая форма настроек | RU/EN × light/dark — все 4 сценария, включая привязку/сохранение/отмену настроек анализа и истории |
| Установщик SSMS20 | Миграция управляемых копий, повторное обновление, запрет копий внутри IDE и отказ от перемещения неуправляемых каталогов |
| Упакованный CLI | Локальная установка preview.8; форматирование stdin с кодом 0 и анализ SELECT * с TSQL001 и кодом 1 |

Проверка готовых VSIX извлекает библиотеки в отдельные каталоги `artifacts/`,
запускает .NET Framework-хост x86 для SSMS20 и x64 для остальных пакетов,
подтверждает загрузку именно комплектных Core/Configuration. Для SSMS заранее
загружается установленный ScriptDom; комплектный ScriptDom 18 используется движком.
Эта проверка библиотек отдельно от служб редактора внутри IDE.

В поставку скопирован исправленный `Install-SSMS20.ps1`: резервные копии находятся
в `%LOCALAPPDATA%\TSqlFormatter\SSMS20\Backups`, вне рекурсивных путей загрузки
оболочки. Управляемые копии прежнего установщика внутри IDE переносятся туда же.
Три нативных JSON-профиля сохранены без изменения настроек; анализ и история
не входят в профили форматирования. Хэши всех 9 установочных файлов/профилей
содержатся в [release-manifest.json](release-manifest.json); отдельные хэши четырёх
VSIX и результаты профилей/этапов 3, 9 — в [profile-verification.json](profile-verification.json).

Лог конвейера: `artifacts/release-2026-10-31/build-release.log`,
TRX: `artifacts/release-tests/`, SQL и логи пакетов:
`artifacts/release-profile-smoke/`, снимки формы: `artifacts/settings-ui/`.

## Установленные хосты: отдельные результаты реализации

**Свежая установка именно VS 0.2.13 / SSMS 0.6.12 в этом проходе не выполнялась.**
Ни сборка, ни проверки извлечённых библиотек не подтверждают установку и работу
служб IDE. Следующая таблица относится к проверке реализации этапов 3 и 9
2026-10-31 до обновления версий установочных пакетов; детали и ограничения — в
[отчёте этапов 3 и 9](../docs/development/stages-3-9-validation.md).

| Ранее проверенный установленный хост | Подтверждённые сценарии |
|---|---|
| VS2022 17.14 x64 | Сохранение, отброшенные правки и несохранённый SQL; отчёт TSQL001; выключение анализа сохранено/перечитано, исходное включение восстановлено |
| VS2026 18.10 x64 | Три сценария истории; регистрация 13 команд и вызов анализа; отдельный цикл сохранения настроек не повторялся |
| SSMS20 20.2 x86 | Три сценария истории; 13 команд, отчёт TSQL001 Warning; правильный CodeBase после переноса старых резервных копий |
| SSMS22 22.10 x64 | Три сценария истории; 13 команд, отчёт TSQL001 Warning; реальные элементы анализа и лимитов истории в настройках |

SQL и подключения к серверу в этих сценариях не выполнялись. Сохранение имён
живого сервера/БД не проверялось; они необязательны. Поля метаданных покрыты
автоматическим round-trip. Восстановление в новом документе не проходило отдельный
повторный UI-цикл в каждом поколении. Эти границы сохраняются для текущего выпуска.

## Повторение и проверка после установки

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build-Release.ps1 -SkipRestore
```

Без восстановленных зависимостей уберите `-SkipRestore`. Скрипт не устанавливает
расширения в IDE. Следуйте [RU](README.ru.md) / [EN](README.en.md) инструкции,
перезапустите IDE и на отдельных тестовых SQL проверьте Analyze Document,
сохранение/повторное открытие настроек, сохранение и закрытие с отказом от записи,
новый несохранённый SQL и Restore Closed Script. SQL выполнять не требуется.
Проверьте активную вкладку и проектную секцию `analysis`, если ожидаемое правило
не появляется. Для SSMS20 замените старый установочный скрипт комплектным.

## English

The current VS **0.2.13**, SSMS **0.6.12** and CLI **0.1.0-preview.8** packages
include completed stages 1–9. The Release pipeline passed with zero warnings/errors,
**1623 solution tests**, four VSIX checks, **228** extracted-package profile cases,
four extracted-package analysis/history feature probes, four RU/EN/theme UI variants,
the SSMS20 installer regression and packaged CLI formatting/analysis smoke.
All 57 profile/SQL outputs match across the four packages. Core and Configuration
load from each extracted installer; SSMS20 runs in x86 and the others in x64.

The bundled SSMS20 installer keeps and migrates managed backups outside the IDE
package search paths. The three native profiles are unchanged. SHA-256 values and
package-scoped results are recorded in the JSON manifests linked above.

**Fresh installation of these exact new versions was not repeated.** The installed
host table records earlier 2026-10-31 validation of the stage 3/9 implementation:
save/discarded/untitled history passed in VS2022, VS2026, SSMS20 and SSMS22; analysis
reports were observed in VS2022/SSMS20/SSMS22, with invocation recorded in VS2026.
VS2022 settings persistence and the native SSMS22 settings controls were checked.
These are separate from the current packages' automated checks. No SQL execution or
database connection was used. Live server/database capture and a separate restore
UI cycle in every host remain unverified. Follow the installation guides and repeat
the offline lifecycle checks after upgrading. Stages 10–11 and the final stage 12
remain planned; these are unsigned local previews with no public publication.

---

Ниже — исторические результаты прежних пакетов; они не описывают текущие VSIX.

## Историческая проверка VS 0.2.12 / SSMS 0.6.11 — 2026-10-08

Windows, .NET SDK 10.0.401, Release: **0 предупреждений, 0 ошибок**.
Пройдены **1282 Core + 145 golden = 1427 теста**, проверки всех четырёх VSIX,
упаковка/локальная установка/stdin-проверка CLI **0.1.0-preview.7**.

| Файл | Версия | Цель |
| --- | --- | --- |
| TSqlFormatter.VS2022.vsix | 0.2.12 | VS 17.14–17.x, amd64 |
| TSqlFormatter.VS2026.vsix | 0.2.12 | VS 18.x, amd64 |
| TSqlFormatter.SSMS20.vsix | 0.6.11 | SSMS 20, x86, установочный скрипт |
| TSqlFormatter.SSMS22.vsix | 0.6.11 | SSMS 22.x, amd64 |

## Исправления и автоматические проверки

В ProfileA включены `syntax.removeOptionalBrackets`, `syntax.addSemicolons`
и `code.if.breakAfterElseIf=never`. Новые синтаксические правила по умолчанию выключены.
Сохранённый пользовательский профиль требует повторного импорта JSON из `release/`.
Проверены объекты БД/схем/таблиц/процедур, Unicode/временные объекты, обязательные
скобки, соседние имя колонки/псевдоним, сочетание с настройками регистра,
строки/комментарии, GO, процедуры, представления, табличные и скалярные
функции, INSERT EXEC, метки/GOTO, TRY/CATCH и существующие разделители.
Повторное форматирование не добавляет лишние `;` к END тела функции.

Точный пример пользователя с нарастающими табуляциями ELSE IF теперь выравнивается
на уровне первого IF, с одним шагом в телах BEGIN/END. Проверяются отдельные ветви
без BEGIN/END, настоящие вложенные IF, неизменность областей formatting off/on и
текста за границей выделения. Выделенный идентификатор или WHERE не получает
разделитель своего внешнего оператора. Выделения запроса VIEW/табличной функции и
смеси фрагмента WHERE с полным оператором также сохраняют правильные границы.
Разбор и проверка разрешённых изменений
токенов отвергают подмену имени и дополнительные разделители.

Три профиля проверены с библиотеками из каждого готового VSIX: **228 сочетаний**
(4 пакета × 3 профиля × 19 SQL-примеров), включая x86 SSMS 20. Проверены импорт,
редактор/хранение, разбор, разрешённые изменения токенов, идемпотентность и одинаковый
вывод всех пакетов для 57 сочетаний. SHA-256 и результаты находятся в
`release-manifest.json` и `profile-verification.json`.

Общий WinForms-редактор прошёл сценарии ru/en × light/dark: локализация всех полей,
четыре жирных группы и 12 страниц, детали/поиск, две вкладки, сохранение/переключение
профилей, горячие клавиши, подсветка и редактирование SQL-примера. Новые правила
находятся справа на общей странице, дополнительные уровни дерева не появились.
Снимки ru/light и en/dark просмотрены; файлы находятся в `artifacts/settings-ui/`.

Логи: `artifacts/profile-a-release-build.log`, `artifacts/profile-a-core-tests.log`,
`artifacts/release-profile-smoke/`. Воспроизведение после restore:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build-Release.ps1 -SkipRestore
```

## Проверка в установленной VS2022

**Пакеты 0.2.12 / 0.6.11 в установленных IDE в этом проходе не запускались.**
Сборка и отдельный UI-хост не подтверждают работу сервисов IDE. После установки
повторно импортируйте ProfileA, выберите его активным и сохраните. Если используется
`.tsqlformatter.json`, проверьте новые правила в нём. В отдельном тестовом SQL проверьте
USE/SELECT/EXEC со скобками и без `;`, пользовательскую цепочку ELSE IF, повторный
вызов, выделение WHERE и Undo. SQL в автоматических сценариях не исполнялся;
новая сверка с установленным SQL Prompt или пользовательским корпусом не проводилась.

English: Four release packages, 1427 tests, 228 extracted-package profile cases,
four standalone language/theme UI scenarios and CLI package smoke passed.
Optional brackets and missing statement terminators are enabled in the updated
ProfileA; reimport saved profiles. ELSE IF chains stay aligned. Installed-host
validation and a new SQL Prompt corpus comparison were not performed.

---

Ниже приведены исторические результаты для предыдущих версий.

## Историческая проверка VS 0.2.11 / SSMS 0.6.10 — 2026-10-06

## Автоматические проверки текущих пакетов

Windows, .NET SDK 10.0.401, Release. Сборка всех четырёх адаптеров:
**0 предупреждений, 0 ошибок**. **1248 Core + 145 golden = 1393 теста**.
Проверены идентификаторы, диапазоны хостов, архитектуры и обязательные библиотеки VSIX;
упаковка, локальная установка и stdin-сценарий CLI также пройдены.

| Файл | Версия | Цель |
| --- | --- | --- |
| TSqlFormatter.VS2022.vsix | 0.2.11 | VS 17.14–17.x, amd64 |
| TSqlFormatter.VS2026.vsix | 0.2.11 | VS 18.x, amd64 |
| TSqlFormatter.SSMS20.vsix | 0.6.10 | SSMS 20, x86, установочный скрипт |
| TSqlFormatter.SSMS22.vsix | 0.6.10 | SSMS 22.x, amd64 |

Общий WinForms-редактор проверен в четырёх сочетаниях: ru/en × light/dark.
Сценарий проверяет четыре жирных заголовка групп и 12 страниц с одним уровнем
вложенности, увеличенные интервалы, доступ ко всем полям объединённой страницы,
разделы справа при поиске и соответствующий автоматический SQL-пример в обеих темах.
Изменение цвета RichEdit не считается правкой пользовательского примера.
Также проверены две вкладки, группировка всех правил, стиль и размер отступа
на общей странице, ограничение размера отступа 10, поиск, числовые изменения,
синхронизацию выбора профиля, сохранение без закрытия, сохранение профиля по умолчанию,
сохранение черновика при переключении, захват Ctrl+Alt+F в поле сочетания,
подсветку SQL, очистку устаревшего результата, ошибочный SQL и минимальный размер окна.
Отдельно проверено, что несохранённые изменения не меняют сохранённый снимок.
Снимки вкладок, объединённой страницы подробностей и тем: `artifacts/settings-ui/`; они просмотрены визуально.

Тесты команды редактора проверяют отсутствие выделения, повторные вызовы,
выделение нескольких операторов, списка выражений и WHERE, сохранность текста
за границами выделения, разбор результата, повторяемость, отказ при разрезании
токена и обработку выделенного оператора при ошибочном SQL снаружи.
Тесты обеих VSCT-таблиц проверяют две команды меню и общую команду контекстного меню.

Профили `ProfileA.json`, `ProfileB.json`, `ProfileC.json`
проверены с библиотеками каждого готового VSIX: **180 сочетаний** (4 пакета ×
3 профиля × 15 SQL-примеров), включая x86 для SSMS 20. Проверены импорт, хранение,
разбор, токены и идемпотентность. Все четыре пакета дают одинаковый вывод для
45 сочетаний SQL/профиля. SHA-256 находятся в `release-manifest.json` и
`profile-verification.json`; логи — `artifacts/compact-navigation-release.log` и
`artifacts/release-profile-smoke/`.

Воспроизведение:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build-Release.ps1 -SkipRestore
```

Без предварительного восстановления уберите `-SkipRestore`.

## Проверка внутри установленных IDE: текущая версия

**VS 0.2.11 и SSMS 0.6.10 в установленных IDE в этом проходе не запускались.**
WinForms-сценарий и проверки библиотек не подтверждают работу сервисов оболочки.
Повторное форматирование после смены фокуса, контекстное меню, локаль DTE,
назначение/конфликты/сохранение реальных горячих клавиш, Undo и получение цветов
реальной темы VS требуют проверки в установленной VS 2022 17.14.

Рекомендуемый сценарий в новом тестовом `.sql`: выполнить форматирование три раза;
открыть Output и снова форматировать; проверить выбор второй SQL-вкладки;
выделить WHERE и два оператора, проверить неизменность соседнего текста;
проверить контекстную команду, Ctrl+Z и сохранение; назначить сочетание,
перезапустить IDE; проверить ru/en и Light/Dark/Blue, сохранение и повторное
открытие профиля. Пользовательские SQL не использовались и не исполнялись.

English: Release build (zero warnings/errors), 1393 tests, four VSIX checks,
all four shared UI language/theme scenarios, packaged CLI smoke and 180 profile
cases passed. New adapters were not installed/run inside IDEs in this pass;
real document focus, command placement, shortcuts and IDE theme/locale services
remain unverified there. The following records concern earlier versions only.

---

## Историческая проверка 0.2.9 / 0.6.8 — 2026-10-05

## Сборка и установочные файлы

Windows, .NET SDK 10.0.401, Release. Сборка решения: 0 предупреждений,
0 ошибок. Все 1238 Core-тестов и 145 golden-тестов пройдены (1383 всего).
Проверены содержимое, идентификатор, целевой диапазон и архитектура каждого VSIX.
WinForms-сценарий настроек и установка/запуск упакованной CLI также пройдены.

| Файл | Версия | Цель манифеста |
| --- | --- | --- |
| TSqlFormatter.VS2022.vsix | 0.2.9 | VS 17.14–17.x, amd64 |
| TSqlFormatter.VS2026.vsix | 0.2.9 | VS 18.x, amd64 |
| TSqlFormatter.SSMS20.vsix | 0.6.8 | legacy ssms shell; скрипт проверяет ProductMajorPart = 20 |
| TSqlFormatter.SSMS22.vsix | 0.6.8 | SSMS 22.x, amd64 |

SSMS 20 использует адаптер, собранный с Microsoft.VisualStudio.SDK 15.0.1,
и запускается в x86. Остальные адаптеры используют SDK 17.14.40265 и x64.
Core/Configuration и нативные профили общие для всех четырёх пакетов.

## Три профиля во всех четырёх пакетах

Проверяются `ProfileA.json`, `ProfileB.json`, `ProfileC.json`.
Первые настройки подготовлены по SQL Prompt, два других профиля — по SQL Complete.
Профили ProfileB/ProfileC сохраняют по 573 правила.

Проверочный .NET Framework 4.7.2 процесс использует библиотеки, извлечённые из
каждого готового VSIX, и проходит 15 SQL-примеров для каждого профиля:
SELECT, процедура, таблица, DECLARE, INSERT, CASE, CTE, VIEW, JOIN, UPDATE/DELETE,
подзапрос, IN, комментарии, GO и оконная функция. Для SSMS 20 он запускается в x86,
для остальных — в x64. В сценарии SSMS 20 предварительно загружен установленный
ScriptDom 16.1; форматирование использует комплектный ScriptDom 18.

Проверены импорт нативного JSON, сохранение и загрузка настроек, сериализация
именованного профиля по умолчанию, успешный разбор вывода, сохранность токенов
(с допустимой нормализацией скобок идентификаторов) и идемпотентность.
Все **180 сочетаний** пройдены. Хэши всех 45 SQL-результатов совпали между четырьмя
пакетами. Это проверка библиотек установочного файла, отдельно от интерфейса IDE.

Воспроизведение из корня проекта:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build-Release.ps1
```

Только профили после предварительного восстановления зависимостей:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Verify-ReleaseProfiles.ps1
```

`profile-verification.json` содержит SHA-256 профилей и проверенных VSIX.
Логи и SQL-результаты остаются в `artifacts/release-profile-smoke/`.

## Проверка установленных IDE

| Хост | Текущая проверка |
| --- | --- |
| VS Community 2022 17.14.41 x64 | Пакет 0.2.9 установлен; меню Extensions → SQL Formatter доступно. Format Document, сохранение и разные раскладки всех трёх профилей проверены. Один Undo вернул исходный SQL для ProfileA. |
| SSMS 20.2.1 (20.2.37.0), x86 | Пакет 0.6.8 установлен скриптом; верхнее меню SQL Formatter доступно. Format Document и сохранение проверены со всеми тремя профилями без подключения. Один Undo в активном редакторе вернул исходный SQL для ProfileA. Окно «Сохранённые профили» и диалог импорта открылись; сохранение импортированного профиля через хост в этом запуске не проверялось. |
| VS Community 2026 18.10.3 x64 | Новый пакет 0.2.9 проверен сборкой, содержимым и профилями в извлечённых библиотеках; свежая установка и интерфейс в этом запуске не проверялись. |
| SSMS 22.10.2 x64 | Новый пакет 0.6.8 проверен сборкой, содержимым и профилями в извлечённых библиотеках; свежая установка и интерфейс в этом запуске не проверялись. |

Сборки адаптеров в установленных VS 2022 и SSMS 20 совпадают по SHA-256 с Release.
В VS 2022 и SSMS 20 применялась копия каждого профиля как ближайший `.tsqlformatter.json`.
Сохранённый контрольный SELECT совпадает с выводом комплектного движка после
нормализации окончания строк и завершающего пробела/перевода строки редактора.
Проверочные файлы: `artifacts/compatibility/VS2022-*.sql` и `SSMS20-*.sql`. Пользовательские SQL и
серверные данные не менялись; SQL не выполнялся.

Исторические проверки предыдущих версий описаны в
[матрице VS](../docs/visual-studio-smoke.md) и
[матрице SSMS 22](../docs/ssms22-compatibility.md). Они не подтверждают новые пакеты
или все минорные версии хостов. Проверка библиотек не заменяет проверку всех
команд, сохранения профилей через конкретную IDE и длительной работы в ней.
Приближения исходных профилей описаны в руководствах; идентичность выводу сторонних
форматтеров не заявляется. Пакеты локальные, без публикации и цифровой подписи.

English: the Release build, 1383 tests, four package checks, settings UI smoke,
packaged CLI smoke and all 180 extracted-package profile cases passed. VS 2022 and SSMS 20
Document formatting was checked with all three profiles. Installed-host coverage
is limited to the exact versions and actions in the table; fresh VS 2026/SSMS 22
UI checks are not claimed.
