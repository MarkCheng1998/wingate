# ── Stage 1: Build React SPA ──
FROM node:22-alpine AS spa-build
WORKDIR /spa
COPY src/WinGate.Web/ClientApp/package.json src/WinGate.Web/ClientApp/package-lock.json* ./
RUN npm ci
COPY src/WinGate.Web/ClientApp/ ./
RUN npm run build

# ── Stage 2: Build .NET backend ──
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS dotnet-build
WORKDIR /src
# Restore
COPY WinGate.sln ./
COPY src/WinGate.Shared/WinGate.Shared.csproj src/WinGate.Shared/
COPY src/WinGate.Server/WinGate.Server.csproj src/WinGate.Server/
COPY src/WinGate.Gateway/WinGate.Gateway.csproj src/WinGate.Gateway/
COPY src/WinGate.Web/WinGate.Web.csproj src/WinGate.Web/
RUN dotnet restore src/WinGate.Web/WinGate.Web.csproj
# Build + publish
COPY src/ ./src/
COPY --from=spa-build /spa/dist ./src/WinGate.Web/ClientApp/dist
# The SPA was already built in stage 1 and copied to ClientApp/dist above.
RUN dotnet publish src/WinGate.Web/WinGate.Web.csproj -c Release -o /app -p:SkipFrontendBuild=true

# ── Stage 3: Runtime ──
FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=dotnet-build /app ./
ENV ASPNETCORE_ENVIRONMENT=Production
ENV ASPNETCORE_URLS=http://+:80
EXPOSE 80
ENTRYPOINT ["dotnet", "WinGate.Web.dll"]
