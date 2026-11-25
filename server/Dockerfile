# Build context: repository root (see compose.yaml).
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src
COPY server/src/ ./src/
RUN dotnet publish src/FileStreaming.Server -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:9.0
WORKDIR /app
COPY --from=build /app .
COPY docs/api/reference/openapi.yaml ./docs/api/reference/openapi.yaml
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "FileStreaming.Server.dll"]
