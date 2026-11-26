# ---- build ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/EpgBuilder/EpgBuilder.csproj src/EpgBuilder/
RUN dotnet restore src/EpgBuilder/EpgBuilder.csproj
COPY src/ src/
# Git commit shown next to the version on the status page (pack.ps1 passes it; empty = version only)
ARG GIT_SHA=
RUN dotnet publish src/EpgBuilder/EpgBuilder.csproj -c Release -o /app --no-restore /p:UseAppHost=false /p:SourceRevisionId=$GIT_SHA

# ---- runtime ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .

# /data: cache, history database and generated files. /config: overrides.json and optional settings.json
RUN mkdir -p /data /config && chown -R $APP_UID /data /config
USER $APP_UID

ENV ASPNETCORE_HTTP_PORTS=8080 \
    Epg__DataDir=/data \
    Epg__ConfigDir=/config \
    DOTNET_gcServer=0
EXPOSE 8080
VOLUME ["/data"]
ENTRYPOINT ["dotnet", "EpgBuilder.dll"]
