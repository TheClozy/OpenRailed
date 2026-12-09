FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:cf3f65c82e25016f002204a1940137934f5a368b4fa7084b6b744b08a4832eff AS build
WORKDIR /src
COPY OpenRailed.Relay.csproj ./
RUN dotnet restore OpenRailed.Relay.csproj
COPY Program.cs RelayHub.cs RelayLimits.cs ./
COPY Protocol ./Protocol
RUN dotnet publish OpenRailed.Relay.csproj -c Release --no-restore -o /app -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:11.0@sha256:ec42ae2b180bd5ac1bb71d9aa746edacde13428a75ebc4d859917742a63edc30
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=10000
COPY --from=build /app ./
USER 1654
EXPOSE 10000
HEALTHCHECK --interval=30s --timeout=8s --start-period=20s --retries=3 CMD ["dotnet", "OpenRailed.Relay.dll", "--healthcheck"]
ENTRYPOINT ["dotnet", "OpenRailed.Relay.dll"]
