using Mes.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Mes.Tests.Infrastructure;

public class PasswordGeneratorTests
{
    [Fact]
    public async Task GeneratedPasswords_PassIdentityRules_AndAreUnique()
    {
        var options = new IdentityOptions();
        IdentitySettings.Apply(options);
        var validator = new PasswordValidator<AppUser>();
        var manager = new UserManager<AppUser>(new NoStore(), Options.Create(options), new PasswordHasher<AppUser>(),
            [], [validator], new UpperInvariantLookupNormalizer(), new IdentityErrorDescriber(), null!, null!);
        var generator = new PasswordGenerator();

        var passwords = Enumerable.Range(0, 200).Select(_ => generator.Generate()).ToList();

        foreach (var password in passwords)
        {
            Assert.True((await validator.ValidateAsync(manager, new AppUser(), password)).Succeeded, password);
            Assert.DoesNotContain(password, c => "0O1lI".Contains(c)); // karışan karakter yok
        }

        Assert.Equal(passwords.Count, passwords.Distinct().Count());
    }

    private sealed class NoStore : IUserStore<AppUser>
    {
        public void Dispose() { }
        public Task<string> GetUserIdAsync(AppUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<string?> GetUserNameAsync(AppUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task SetUserNameAsync(AppUser user, string? userName, CancellationToken ct) => throw new NotSupportedException();
        public Task<string?> GetNormalizedUserNameAsync(AppUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task SetNormalizedUserNameAsync(AppUser user, string? normalizedName, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> CreateAsync(AppUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> UpdateAsync(AppUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> DeleteAsync(AppUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<AppUser?> FindByIdAsync(string userId, CancellationToken ct) => throw new NotSupportedException();
        public Task<AppUser?> FindByNameAsync(string normalizedUserName, CancellationToken ct) => throw new NotSupportedException();
    }
}
