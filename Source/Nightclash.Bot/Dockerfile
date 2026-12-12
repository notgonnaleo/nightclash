# Build context: Source/ (same as Nightclash.Server). No ports: the bot only makes outgoing connections.
FROM mcr.microsoft.com/dotnet/runtime:10.0 AS base
WORKDIR /app
ENV DOTNET_gcServer=0

USER app
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG configuration=Release
WORKDIR /src
COPY ["Nightclash.Bot/Nightclash.Bot.csproj", "Nightclash.Bot/"]
RUN dotnet restore "Nightclash.Bot/Nightclash.Bot.csproj"
COPY . .
WORKDIR "/src/Nightclash.Bot"
RUN dotnet build "Nightclash.Bot.csproj" -c $configuration -o /app/build

FROM build AS publish
ARG configuration=Release
RUN dotnet publish "Nightclash.Bot.csproj" -c $configuration -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "Nightclash.Bot.dll"]
