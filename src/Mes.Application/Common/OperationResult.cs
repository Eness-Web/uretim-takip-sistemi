namespace Mes.Application.Common;

/// <summary>
/// Bir işlemin sonucu: başarılı mı, değilse kullanıcıya gösterilecek hata mesajları.
/// Beklenen hatalar (geçersiz şifre, yetki yok) için exception fırlatmak yerine bunu döneriz.
/// </summary>
public sealed record OperationResult(bool Succeeded, IReadOnlyList<string> Errors)
{
    public static OperationResult Ok() => new(true, []);

    public static OperationResult Fail(params string[] errors) => new(false, errors);
}
