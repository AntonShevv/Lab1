FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY ["Client/Client.csproj", "Client/"]
RUN dotnet restore "Client/Client.csproj"

COPY Client/ Client/

WORKDIR /src/Client
RUN dotnet publish "Client.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/runtime:8.0 AS final
WORKDIR /app

COPY --from=build /app/publish .

ENV SERVER_URL=http://server:3000/
ENV DOTNET_RUNNING_IN_CONTAINER=true

ENTRYPOINT ["dotnet", "Client.dll"]
