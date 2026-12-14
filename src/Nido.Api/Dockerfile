# Imagen del intermediario de Gemini. Se construye desde la raíz del repositorio:
#   docker build -f src/Nido.Api/Dockerfile -t nido-api .
# y se corre con los secretos como variables de entorno:
#   docker run -p 8080:8080 -e Nido__AccessToken=... -e Nido__GeminiApiKey=... nido-api
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/Nido.Api/ src/Nido.Api/
RUN dotnet publish src/Nido.Api/Nido.Api.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Nido.Api.dll"]
