FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY CityScript.sln ./
COPY src/CityScript.Api/CityScript.Api.csproj src/CityScript.Api/
COPY tests/CityScript.Tests/CityScript.Tests.csproj tests/CityScript.Tests/
RUN dotnet restore src/CityScript.Api/CityScript.Api.csproj
COPY src/ src/
RUN dotnet publish src/CityScript.Api/CityScript.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
# curl — для healthcheck у docker compose
RUN apt-get update && apt-get install -y --no-install-recommends curl && rm -rf /var/lib/apt/lists/*
COPY --from=build /app .
# Теки для фото (bind mount ./uploads) і кешу Overpass; власник — непривілейований користувач контейнера
RUN mkdir -p /app/uploads /app/data/overpass && chown -R $APP_UID /app/uploads /app/data
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "CityScript.Api.dll"]
