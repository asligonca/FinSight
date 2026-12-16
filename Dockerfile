# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/FinSight.SharedKernel/FinSight.SharedKernel.csproj src/FinSight.SharedKernel/
COPY src/FinSight.Modules.User/FinSight.Modules.User.csproj src/FinSight.Modules.User/
COPY src/FinSight.Modules.Auth/FinSight.Modules.Auth.csproj src/FinSight.Modules.Auth/
COPY src/FinSight.Modules.Finance/FinSight.Modules.Finance.csproj src/FinSight.Modules.Finance/
COPY src/FinSight.Modules.Budget/FinSight.Modules.Budget.csproj src/FinSight.Modules.Budget/
COPY src/FinSight.Modules.Analytics/FinSight.Modules.Analytics.csproj src/FinSight.Modules.Analytics/
COPY src/FinSight.Api/FinSight.Api.csproj src/FinSight.Api/
RUN dotnet restore src/FinSight.Api/FinSight.Api.csproj
COPY src/ src/
RUN dotnet publish src/FinSight.Api/FinSight.Api.csproj -c Release --no-restore -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080 \
    SERVER_PORT=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "FinSight.Api.dll"]
