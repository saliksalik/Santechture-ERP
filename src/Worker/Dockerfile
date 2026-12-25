FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/Worker/Santechture.Worker.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app .
# Run as the built-in non-root 'app' user (aspnet base image).
USER app
ENTRYPOINT ["dotnet", "Santechture.Worker.dll"]
