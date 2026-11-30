FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

# Copy project files and restore
COPY ["Shared/Shared.csproj", "Shared/"]
COPY ["ServiceA/ServiceA.csproj", "ServiceA/"]
COPY ["Protos/ticketcapacity.proto", "Protos/"]
RUN dotnet restore "ServiceA/ServiceA.csproj"

# Copy source code and publish
COPY Shared/ Shared/
COPY ServiceA/ ServiceA/
COPY Protos/ Protos/
WORKDIR /src/ServiceA
RUN dotnet publish "ServiceA.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS final
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:5001
EXPOSE 5001

ENTRYPOINT ["dotnet", "ServiceA.dll"]
