# T-SQL Formatter 1.0.1

## Русский

T-SQL Formatter — расширение для форматирования T-SQL в Visual Studio и SQL Server Management Studio (SSMS). Оно позволяет привести SQL-скрипты к единому стилю и использовать общие профили форматирования для проектов и командной разработки.

### Возможности форматирования

- Форматирование выделенного SQL-фрагмента или всего открытого документа командой **Format Document** / **Форматировать документ**.
- Рекурсивное форматирование из Solution Explorer — одного `.sql`-файла, всех SQL-файлов выбранной папки и её подпапок или всей иерархии проекта.
- Настройка отступов, регистра ключевых слов, переносов строк, скобок, списков, комментариев и выравнивания для поддерживаемых конструкций T-SQL, включая SELECT, JOIN, CTE, CASE, оконные функции, INSERT, UPDATE, DELETE, MERGE и процедуры.
- Встроенные и пользовательские профили, импорт и экспорт JSON, поиск параметров и предварительный просмотр результата на собственном SQL-примере.
- Поддержка проектной конфигурации `.tsqlformatter.json` и применимых параметров `.editorconfig`.
- Настраиваемая горячая клавиша форматирования, русский и английский интерфейс, поддержка светлой и тёмной тем IDE.

Форматирование выполняется локально. Подключение к SQL Server и выполнение запросов не требуются. Изменения открытого документа можно отменить через Undo.

### Установка

Выберите подходящий файл в разделе Assets этого релиза.

| Среда | Установка |
| --- | --- |
| Visual Studio 2022 (17.14–17.x, x64) | `TSqlFormatter.VS2022.vsix` |
| Visual Studio 2026 (18.x, x64) | `TSqlFormatter.VS2026.vsix` |
| SSMS 20.x (x86) | `TSqlFormatter.SSMS20.vsix` и `Install-SSMS20.ps1` |
| SSMS 22.x (x64) | `TSqlFormatter.SSMS22.vsix` |

**Visual Studio 2022 / 2026**

1. Закройте Visual Studio.
2. Запустите соответствующий VSIX-файл и выберите нужный экземпляр IDE.
3. Завершите установку и перезапустите Visual Studio.
4. Откройте `.sql`-файл и выберите **Extensions → SQL Formatter → Format Document**.

**SSMS 20**

1. Закройте SSMS 20 и скачайте `TSqlFormatter.SSMS20.vsix` и `Install-SSMS20.ps1` в одну папку.
2. Откройте PowerShell от имени администратора, перейдите в эту папку и выполните команду.

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-SSMS20.ps1
   ```

3. Запустите SSMS и откройте меню **SQL Formatter**.

При нестандартном расположении SSMS передайте скрипту параметр `-IdeDirectory` с путём к каталогу, содержащему `Ssms.exe`.

**SSMS 22**

1. Закройте SSMS 22 и скачайте `TSqlFormatter.SSMS22.vsix`.
2. Запустите установщик VSIX из каталога установленного SSMS, например из папки со скачанным файлом.

   ```powershell
   & "C:\Program Files\Microsoft SQL Server Management Studio 22\Release\Common7\IDE\VSIXInstaller.exe" (Join-Path $PWD 'TSqlFormatter.SSMS22.vsix')
   ```

3. Выберите экземпляр SSMS 22, завершите установку и перезапустите приложение.

Для настройки собственного стиля откройте **SQL Formatter → Settings → General** и выберите или импортируйте профиль. На вкладке **Formatting** измените правила и проверьте результат в предпросмотре, затем сохраните настройки.

## English

T-SQL Formatter is a T-SQL formatting extension for Visual Studio and SQL Server Management Studio (SSMS). It helps maintain a consistent SQL style and share formatting profiles across projects and development teams.

### Formatting features

- Format a selected SQL fragment or an entire open document with **Format Document**.
- Recursive formatting from Solution Explorer — a single `.sql` file, all SQL files in a folder and its subfolders, or the entire project hierarchy.
- Configurable indentation, keyword casing, line breaks, parentheses, lists, comments and alignment for supported T-SQL constructs, including SELECT, JOIN, CTE, CASE, window functions, INSERT, UPDATE, DELETE, MERGE and procedures.
- Built-in and user-defined profiles, JSON import/export, settings search and a live preview with custom SQL examples.
- Support for project-level `.tsqlformatter.json` configuration and applicable `.editorconfig` settings.
- A configurable formatting shortcut, Russian and English UI, and support for light and dark IDE themes.

Formatting runs locally. No SQL Server connection or query execution is required. Changes to an open document can be reverted with Undo.

### Installation

Choose the appropriate file from the Assets section of this release.

| IDE | Installation files |
| --- | --- |
| Visual Studio 2022 (17.14–17.x, x64) | `TSqlFormatter.VS2022.vsix` |
| Visual Studio 2026 (18.x, x64) | `TSqlFormatter.VS2026.vsix` |
| SSMS 20.x (x86) | `TSqlFormatter.SSMS20.vsix` and `Install-SSMS20.ps1` |
| SSMS 22.x (x64) | `TSqlFormatter.SSMS22.vsix` |

**Visual Studio 2022 / 2026**

1. Close Visual Studio.
2. Run the corresponding VSIX file and select the intended IDE instance.
3. Complete installation and restart Visual Studio.
4. Open a `.sql` file and select **Extensions → SQL Formatter → Format Document**.

**SSMS 20**

1. Close SSMS 20 and download `TSqlFormatter.SSMS20.vsix` and `Install-SSMS20.ps1` into the same folder.
2. Open PowerShell as Administrator, navigate to that folder, and run the command.

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File .\Install-SSMS20.ps1
   ```

3. Start SSMS and open the **SQL Formatter** menu.

For a custom SSMS installation location, pass `-IdeDirectory` with the path to the folder containing `Ssms.exe`.

**SSMS 22**

1. Close SSMS 22 and download `TSqlFormatter.SSMS22.vsix`.
2. Run the VSIX Installer supplied with SSMS, for example from the folder containing the downloaded file.

   ```powershell
   & "C:\Program Files\Microsoft SQL Server Management Studio 22\Release\Common7\IDE\VSIXInstaller.exe" (Join-Path $PWD 'TSqlFormatter.SSMS22.vsix')
   ```

3. Select the SSMS 22 instance, complete installation, and restart the application.

To configure your own SQL style, go to **SQL Formatter → Settings → General** and select or import a profile. Edit rules on the **Formatting** tab, review the preview, and save your settings.
