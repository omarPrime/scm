FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

# Copy project files and restore
COPY ["Shared/Shared.csproj", "Shared/"]
COPY ["ServiceB/ServiceB.csproj", "ServiceB/"]
COPY ["Protos/ticketcapacity.proto", "Protos/"]
RUN dotnet restore "ServiceB/ServiceB.csproj"

# Copy source code and publish
COPY Shared/ Shared/
COPY ServiceB/ ServiceB/
COPY Protos/ Protos/
WORKDIR /src/ServiceB
RUN dotnet publish "ServiceB.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS final
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:5002
EXPOSE 5002

ENTRYPOINT ["dotnet", "ServiceB.dll"]
