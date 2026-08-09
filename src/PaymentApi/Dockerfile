FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY src/PaymentApi/PaymentApi.csproj src/PaymentApi/
RUN dotnet restore src/PaymentApi/PaymentApi.csproj
COPY src/PaymentApi/ src/PaymentApi/
RUN dotnet publish src/PaymentApi/PaymentApi.csproj -c Release -o /app/publish --no-restore
FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
ENTRYPOINT ["dotnet", "PaymentApi.dll"]
