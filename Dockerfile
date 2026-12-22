# 1. aşama: derleme (SDK büyük, son imaja girmez)
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /repo
COPY global.json ./
COPY src/Mes.Domain/Mes.Domain.csproj src/Mes.Domain/
COPY src/Mes.Application/Mes.Application.csproj src/Mes.Application/
COPY src/Mes.Infrastructure/Mes.Infrastructure.csproj src/Mes.Infrastructure/
COPY src/Mes.Web/Mes.Web.csproj src/Mes.Web/
RUN dotnet restore src/Mes.Web/Mes.Web.csproj
COPY src/ src/
RUN dotnet publish src/Mes.Web/Mes.Web.csproj -c Release -o /out --no-restore

# 2. aşama: sadece çalışan uygulama
FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /out ./
# /data: oturum anahtarları ve demo e-postaları (kalıcı birim)
RUN mkdir -p /data/keys /data/mail && chown -R app:app /data
# root yetkisi olmadan çalışır
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "Mes.Web.dll"]
