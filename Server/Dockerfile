
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY ["Server/Server_Lock.csproj", "Server/"]
RUN dotnet restore "Server/Server_Lock.csproj"

COPY Server/ Server/

WORKDIR /src/Server
RUN dotnet publish "Server_Lock.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/runtime:8.0 AS final
WORKDIR /app

COPY --from=build /app/publish .
ENV SERVER_PREFIX=http://+:3000/
ENV DOTNET_RUNNING_IN_CONTAINER=true
EXPOSE 3000

ENTRYPOINT ["dotnet", "Server_Lock.dll"]
