namespace Mes.Application.Users;

/// <summary>Yöneticiye önerilen güçlü şifre. Şifre kurallarına (uzunluk, büyük/küçük harf, rakam) her zaman uyar.</summary>
public interface IPasswordGenerator
{
    string Generate();
}
