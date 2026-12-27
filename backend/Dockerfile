FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
USER $APP_UID
WORKDIR /app
EXPOSE 8080
EXPOSE 8081

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["Fourway.Core/Fourway.Core.csproj", "./Fourway.Core/"]
RUN dotnet restore "./Fourway.Core/Fourway.Core.csproj"
COPY . .
WORKDIR "/src/"
RUN dotnet build "./Fourway.Core/Fourway.Core.csproj" -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./Fourway.Core/Fourway.Core.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
USER root
RUN apt-get update && apt-get install -y --no-install-recommends libgeos-dev libgssapi-krb5-2 && rm -rf /var/lib/apt/lists/*
RUN mkdir -p /var/lib/fourway/data-protection-keys \
    && chown -R $APP_UID:$APP_UID /var/lib/fourway \
    && chmod 700 /var/lib/fourway/data-protection-keys
USER $APP_UID
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "Fourway.Core.dll"]
