# syntax=docker/dockerfile:1.7
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props Finora.slnx ./
COPY src/Finora.Domain/Finora.Domain.csproj src/Finora.Domain/
COPY src/Finora.Application/Finora.Application.csproj src/Finora.Application/
COPY src/Finora.Infrastructure/Finora.Infrastructure.csproj src/Finora.Infrastructure/
COPY src/Finora.Api/Finora.Api.csproj src/Finora.Api/
RUN dotnet restore src/Finora.Api/Finora.Api.csproj
COPY src/ src/
RUN dotnet publish src/Finora.Api/Finora.Api.csproj -c Release -o /app --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_gcServer=0 \
    DOTNET_GCHeapHardLimitPercent=0x4B
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
HEALTHCHECK --interval=15s --timeout=3s --start-period=20s --retries=3 CMD ["dotnet", "Finora.Api.dll", "--healthcheck"]
ENTRYPOINT ["dotnet", "Finora.Api.dll"]
