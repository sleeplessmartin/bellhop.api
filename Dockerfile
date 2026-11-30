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

ENV ASPNETCORE_HTTP_PORTS=8080 \
    Storage__JsonFile__FilePath=/data/items.json \
    DATA_DIR=/data

COPY --from=build /app .
COPY deploy/docker-entrypoint.sh /usr/local/bin/docker-entrypoint.sh
RUN chmod 0755 /usr/local/bin/docker-entrypoint.sh

EXPOSE 8080
# Starts as root only to fix volume ownership, then drops to the non-root "app" user.
ENTRYPOINT ["/usr/local/bin/docker-entrypoint.sh"]
