FROM mcr.microsoft.com/dotnet/sdk:11.0@sha256:6a14ece77c00a311b43289dd63ba7ae5aec70242374648fb9c32e629a1434f7d AS build
WORKDIR /src
COPY OpenRailed.Relay.csproj ./
RUN dotnet restore OpenRailed.Relay.csproj
COPY Program.cs RelayHub.cs RelayLimits.cs ./
COPY Protocol ./Protocol
RUN dotnet publish OpenRailed.Relay.csproj -c Release --no-restore -o /app -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:446dbac5f41166b69462c29c109999b5bfc893993c4fe112cfe4a25e953272c5
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=10000
COPY --from=build /app ./
USER 1654
EXPOSE 10000
HEALTHCHECK --interval=30s --timeout=8s --start-period=20s --retries=3 CMD ["dotnet", "OpenRailed.Relay.dll", "--healthcheck"]
ENTRYPOINT ["dotnet", "OpenRailed.Relay.dll"]
