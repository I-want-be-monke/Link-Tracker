FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY src/LinkTracker.Bot/*.csproj src/LinkTracker.Bot/
COPY src/LinkTracker.Scrapper/*.csproj src/LinkTracker.Scrapper/
COPY src/LinkTracker.Messaging.Contracts/*.csproj src/LinkTracker.Messaging.Contracts/
COPY src/LinkTracker.AiAgent/*.csproj src/LinkTracker.AiAgent/
ARG SERVICE
RUN dotnet restore "src/LinkTracker.$SERVICE/LinkTracker.$SERVICE.csproj"
COPY src/ src/
RUN dotnet publish "src/LinkTracker.$SERVICE/LinkTracker.$SERVICE.csproj" --no-restore -c Release -o /publish -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:9.0
ARG SERVICE
ENV APP_DLL=LinkTracker.$SERVICE.dll
WORKDIR /app
COPY --from=build /publish/ ./
COPY docker/healthcheck.sh ./
ENTRYPOINT ["sh", "-c", "exec dotnet \"$APP_DLL\""]
