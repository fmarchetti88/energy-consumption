# ---- 1. Frontend Angular ----
FROM node:24-alpine AS web
WORKDIR /web
COPY src/web/package.json src/web/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY src/web/ ./
RUN npx ng build

# ---- 2. Backend ASP.NET Core ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /src
COPY src/Energy.Api/Energy.Api.csproj src/Energy.Api/
RUN dotnet restore src/Energy.Api/Energy.Api.csproj
COPY src/Energy.Api/ src/Energy.Api/
RUN dotnet publish src/Energy.Api/Energy.Api.csproj -c Release -o /app --no-restore

# ---- 3. Immagine finale ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080
COPY --from=api /app ./
COPY --from=web /web/dist ./wwwroot
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Energy.Api.dll"]
