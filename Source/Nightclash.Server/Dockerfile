FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app
EXPOSE 5295

ENV ASPNETCORE_URLS=http://+:5295
ENV DOTNET_gcServer=0

# The uploads (env var Blobs__Directory=/app/blobs): mount a volume here. A new volume takes this folder's owner, so the app user can write.
RUN mkdir -p /app/blobs && chown app:app /app/blobs

USER app
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG configuration=Release
WORKDIR /src
COPY ["Nightclash.Server/Nightclash.Server.csproj", "Nightclash.Server/"]
COPY ["Nightclash.Shared/Nightclash.Shared.csproj", "Nightclash.Shared/"]
RUN dotnet restore "Nightclash.Server/Nightclash.Server.csproj"
COPY . .
WORKDIR "/src/Nightclash.Server"
RUN dotnet build "Nightclash.Server.csproj" -c $configuration -o /app/build

FROM build AS publish
ARG configuration=Release
RUN dotnet publish "Nightclash.Server.csproj" -c $configuration -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "Nightclash.Server.dll"]
