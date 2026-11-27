FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY TalkHub.slnx ./
COPY src/TalkHub.Domain/TalkHub.Domain.csproj src/TalkHub.Domain/
COPY src/TalkHub.Application/TalkHub.Application.csproj src/TalkHub.Application/
COPY src/TalkHub.Infrastructure/TalkHub.Infrastructure.csproj src/TalkHub.Infrastructure/
COPY src/TalkHub.API/TalkHub.API.csproj src/TalkHub.API/

RUN dotnet restore TalkHub.slnx

COPY . .
RUN dotnet publish src/TalkHub.API/TalkHub.API.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

COPY --from=build /app/publish .

HEALTHCHECK --interval=15s --timeout=5s --start-period=15s --retries=5 \
    CMD curl -fsS http://localhost:8080/health || exit 1

ENTRYPOINT ["dotnet", "TalkHub.API.dll"]
