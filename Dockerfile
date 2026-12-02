FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/WarehouseInventory.Contracts/WarehouseInventory.Contracts.csproj src/WarehouseInventory.Contracts/
COPY src/WarehouseInventory.Data/WarehouseInventory.Data.csproj src/WarehouseInventory.Data/
COPY src/WarehouseInventory.Api/WarehouseInventory.Api.csproj src/WarehouseInventory.Api/
RUN dotnet restore src/WarehouseInventory.Api/WarehouseInventory.Api.csproj
COPY src/ src/
RUN dotnet publish src/WarehouseInventory.Api/WarehouseInventory.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "WarehouseInventory.Api.dll"]
