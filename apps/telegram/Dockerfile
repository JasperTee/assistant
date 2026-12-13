# The Telegram app's image (ADR-56), built on the home server by "docker compose up -d --build" from the repository root, which is the
# build context: the shared Directory.Build.props and .editorconfig live there.
# Build stage: the .NET SDK restores and publishes TelegramApp.Bot. Run stage: the .NET runtime only, as a user without root.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# the project files first, so a code change does not download the packages again
COPY Directory.Build.props .editorconfig ./
COPY apps/telegram/src/TelegramApp.Application/TelegramApp.Application.csproj apps/telegram/src/TelegramApp.Application/
COPY apps/telegram/src/TelegramApp.Infrastructure/TelegramApp.Infrastructure.csproj apps/telegram/src/TelegramApp.Infrastructure/
COPY apps/telegram/src/TelegramApp.Bot/TelegramApp.Bot.csproj apps/telegram/src/TelegramApp.Bot/
RUN dotnet restore apps/telegram/src/TelegramApp.Bot/TelegramApp.Bot.csproj

COPY services/housing/protos services/housing/protos
COPY apps/telegram/src apps/telegram/src
RUN dotnet publish apps/telegram/src/TelegramApp.Bot/TelegramApp.Bot.csproj --configuration Release --no-restore --output /app

FROM mcr.microsoft.com/dotnet/runtime:10.0
# a font with every letter of Vietnamese, for the invoice images (ADR-52)
RUN apt-get update && apt-get install -y --no-install-recommends fonts-dejavu-core && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENTRYPOINT ["dotnet", "TelegramApp.Bot.dll"]
