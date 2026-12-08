# syntax=docker/dockerfile:1
# Derleme aşaması: tam SDK. Önce yalnızca proje/paket dosyaları kopyalanır ki restore katmanı kaynak değişince yeniden çalışmasın.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/FinSight.SharedKernel/FinSight.SharedKernel.csproj src/FinSight.SharedKernel/
COPY src/FinSight.Modules.User/FinSight.Modules.User.csproj src/FinSight.Modules.User/
COPY src/FinSight.Modules.Auth/FinSight.Modules.Auth.csproj src/FinSight.Modules.Auth/
COPY src/FinSight.Api/FinSight.Api.csproj src/FinSight.Api/
RUN dotnet restore src/FinSight.Api/FinSight.Api.csproj
COPY src/ src/
RUN dotnet publish src/FinSight.Api/FinSight.Api.csproj -c Release --no-restore -o /app/publish

# Çalışma aşaması: yalnızca ASP.NET çalışma zamanı; SDK ve kaynak kod imaja girmez.
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080 \
    SERVER_PORT=8080
EXPOSE 8080
# Temel imajın hazır gelen root olmayan kullanıcısı (uid 1654); konteyner kök yetkisiyle çalışmaz.
USER $APP_UID
ENTRYPOINT ["dotnet", "FinSight.Api.dll"]
