using Microsoft.AspNetCore.Authorization;

namespace Mes.Web.Authorization;

/// <summary>Bir politikanın şartı: "kullanıcıda bu yetki anahtarı olmalı".</summary>
public sealed record PermissionRequirement(string PermissionKey) : IAuthorizationRequirement;
