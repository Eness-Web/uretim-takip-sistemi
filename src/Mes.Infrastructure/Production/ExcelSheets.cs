using ClosedXML.Excel;

namespace Mes.Infrastructure.Production;

/// <summary>Excel'e tablo yazmanın ortak kısmı: başlık, biçim, filtre okları, sütun genişliği.</summary>
internal static class ExcelSheets
{
    public const string Date = "dd.mm.yyyy";
    public const string DateTime = "dd.mm.yyyy hh:mm";
    public const string Number = "#,##0";
    public const string Decimal = "#,##0.0";
    public const string Percent = "0.0%";

    public sealed record Column<T>(string Title, Func<T, object?> Value, string? Format = null);

    public static void Add<T>(XLWorkbook book, string name, IReadOnlyList<T> rows, params Column<T>[] columns)
    {
        var sheet = book.AddWorksheet(name);
        for (var c = 0; c < columns.Length; c++)
        {
            sheet.Cell(1, c + 1).Value = columns[c].Title;
            var width = columns[c].Title.Length + 4; // filtre okuna yer
            for (var r = 0; r < rows.Count; r++)
            {
                var value = ToCell(columns[c].Value(rows[r]));
                sheet.Cell(r + 2, c + 1).Value = value;
                if (value.IsText) width = Math.Max(width, value.GetText().Length + 2);
            }

            var column = sheet.Column(c + 1);
            // Genişlik elle: AdjustToContents sunucuda yazı tipi arar, her ortamda bulunmaz.
            column.Width = Math.Clamp(width, columns[c].Format == DateTime ? 18 : 12, 60);
            if (columns[c].Format is { } format)
            {
                column.Style.NumberFormat.Format = format;
            }
        }

        sheet.SheetView.FreezeRows(1);
        if (rows.Count == 0)
        {
            sheet.Row(1).Style.Font.Bold = true;
            sheet.Cell(2, 1).Value = "Bu aralıkta kayıt yok.";
            return;
        }

        // Excel tablosu: kullanıcı başlıktaki oklarla süzüp ayırabilsin.
        sheet.Range(1, 1, rows.Count + 1, columns.Length).CreateTable();
    }

    // Metin her zaman metin olarak yazılır: "=..." ile başlayan bir not Excel'de formül gibi çalışmaz.
    private static XLCellValue ToCell(object? value) => value switch
    {
        null => Blank.Value,
        string s => s,
        int i => i,
        double d => d,
        DateOnly d => d.ToDateTime(TimeOnly.MinValue),
        System.DateTime d => d,
        _ => throw new ArgumentException($"Desteklenmeyen hücre tipi: {value.GetType().Name}")
    };
}
