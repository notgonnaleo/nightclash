FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app
EXPOSE 5295

ENV ASPNETCORE_URLS=http://+:5295
ENV DOTNET_gcServer=0

USER app
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG configuration=Release
WORKDIR /src
COPY ["Nightclash.Api/Nightclash.Api.csproj", "Nightclash.Api/"]
RUN dotnet restore "Nightclash.Api/Nightclash.Api.csproj"
COPY . .
WORKDIR "/src/Nightclash.Api"
RUN dotnet build "Nightclash.Api.csproj" -c $configuration -o /app/build

FROM build AS publish
ARG configuration=Release
RUN dotnet publish "Nightclash.Api.csproj" -c $configuration -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "Nightclash.Api.dll"]
