# syntax=docker/dockerfile:1

# ---- build ----
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

# Restore first for better layer caching.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/Application/Bellhop.Application.csproj src/Application/
COPY src/Infrastructure/Bellhop.Infrastructure.csproj src/Infrastructure/
COPY src/Api/Bellhop.Api.csproj src/Api/
RUN dotnet restore src/Api/Bellhop.Api.csproj

COPY src/ src/
RUN dotnet publish src/Api/Bellhop.Api.csproj -c Release -o /app --no-restore

# ---- runtime ----
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app

ENV ASPNETCORE_HTTP_PORTS=8080

COPY --from=build /app .

# Run as the image's built-in non-root user. Nothing is written to disk; data lives in Postgres.
USER $APP_UID
EXPOSE 8080

# CMD (not ENTRYPOINT) so Fly's release_command can run `dotnet /app/Bellhop.Api.dll migrate`.
CMD ["dotnet", "/app/Bellhop.Api.dll"]
