# docker build -f deploy/Dockerfile -t spa-server .
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/Spa.Server -c Release -o /app
FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app .
ENV SPA_DB=/data/spa.db ASPNETCORE_URLS=http://0.0.0.0:5000
VOLUME /data
EXPOSE 5000
ENTRYPOINT ["dotnet", "Spa.Server.dll"]
