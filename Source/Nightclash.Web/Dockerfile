FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Nightclash.Web/Nightclash.Web.csproj Nightclash.Web/
COPY Nightclash.Shared/Nightclash.Shared.csproj Nightclash.Shared/
RUN dotnet restore ./Nightclash.Web/Nightclash.Web.csproj

COPY . ./
RUN dotnet publish ./Nightclash.Web/Nightclash.Web.csproj -c Release -o /app/publish --no-restore

FROM nginx:alpine AS runtime
COPY Nightclash.Web/nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/publish/wwwroot/ /usr/share/nginx/html/

EXPOSE 80
