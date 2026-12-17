using System.Threading;
using TSqlFormatter.Configuration;
using TSqlFormatter.Core.Formatting;
using TSqlFormatter.Core.Parsing;

namespace TSqlFormatter.IdeShared;

public static class ProtectedReplacePreview
{
    public static string Title => SettingsAppearance.Text(
        "Форматировать выбранную защищённую область", "Format Selected Protected Region");

    public static FormatResult Prepare(string path, string source, SqlTextSpan selection,
        FormattingOptions defaults, CancellationToken cancellationToken)
    {
        var config = new SqlFormatterConfigurationResolver().ResolveForSqlFile(path, defaults);
        if (!config.Succeeded)
            return new FormatResult(source, false, false, diagnostics: config.Diagnostics);
        return ProtectedReplaceFormatter.Preview(source, selection, config.Options!, cancellationToken: cancellationToken);
    }

    public static string Message(FormatterDiagnostic diagnostic) => diagnostic.Code switch
    {
        "TSF3130" => SettingsAppearance.Text("Выделите обе директивы одной полной защищённой области без вложенных директив.", diagnostic.Message),
        "TSF3131" => SettingsAppearance.Text("Включите ограничение ширины вложенных REPLACE в активном профиле.", diagnostic.Message),
        "TSF3132" => SettingsAppearance.Text("Нужна поддерживаемая цепочка REPLACE в RETURN и корректный синтаксис всего документа.", diagnostic.Message),
        "TSF3133" => SettingsAppearance.Text("Цепочка превышает заданную ширину даже при отступе в один пробел на уровень.", diagnostic.Message),
        "TSF3134" => SettingsAppearance.Text("Проверка токенов не прошла. Защищённая область сохранена.", diagnostic.Message),
        _ => $"{diagnostic.Code}: {diagnostic.Message}"
    };
}
