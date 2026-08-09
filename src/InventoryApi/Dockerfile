FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY src/InventoryApi/InventoryApi.csproj src/InventoryApi/
RUN dotnet restore src/InventoryApi/InventoryApi.csproj
COPY src/InventoryApi/ src/InventoryApi/
RUN dotnet publish src/InventoryApi/InventoryApi.csproj -c Release -o /app/publish --no-restore
FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
ENTRYPOINT ["dotnet", "InventoryApi.dll"]
