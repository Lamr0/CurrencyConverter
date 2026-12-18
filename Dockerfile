# Сборка образа веб-сервера (прокси + кеш курсов ЦБ):
#   docker build -t currency-converter-server .
#   docker run -p 5080:8080 currency-converter-server
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props Directory.Packages.props ./
COPY src/CurrencyConverter.Shared/ src/CurrencyConverter.Shared/
COPY src/CurrencyConverter.Server/ src/CurrencyConverter.Server/
RUN dotnet publish src/CurrencyConverter.Server -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "CurrencyConverter.Server.dll"]
