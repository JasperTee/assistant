# The housing service's image (ADR-48), built on the home server by "docker compose up -d --build" from the repository root,
# which is the build context: the shared Directory.Build.props and .editorconfig live there.
# Build stage: the .NET SDK restores and publishes Housing.Api. Run stage: the ASP.NET runtime only, as a user without root.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# the project files first, so a code change does not download the packages again
COPY Directory.Build.props .editorconfig ./
COPY services/housing/src/Housing.Domain/Housing.Domain.csproj services/housing/src/Housing.Domain/
COPY services/housing/src/Housing.Application/Housing.Application.csproj services/housing/src/Housing.Application/
COPY services/housing/src/Housing.Infrastructure/Housing.Infrastructure.csproj services/housing/src/Housing.Infrastructure/
COPY services/housing/src/Housing.Api/Housing.Api.csproj services/housing/src/Housing.Api/
RUN dotnet restore services/housing/src/Housing.Api/Housing.Api.csproj

COPY services/housing/protos services/housing/protos
COPY services/housing/src services/housing/src
RUN dotnet publish services/housing/src/Housing.Api/Housing.Api.csproj --configuration Release --no-restore --output /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
# plain HTTP/2 on every address of the container; only the internal Docker network reaches it (ADR-46)
# (and not the image's default port 8080)
ENV Kestrel__Endpoints__Grpc__Url=http://0.0.0.0:5000 \
    ASPNETCORE_HTTP_PORTS=
EXPOSE 5000
ENTRYPOINT ["dotnet", "Housing.Api.dll"]
