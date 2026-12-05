# Terminko backend: build with the .NET SDK, run on the smaller ASP.NET runtime image.
#
#   docker build -t terminko-backend .
#   docker run --rm -p 8080:8080 \
#     -e ConnectionStrings__Default="Host=...;Port=5432;Database=terminko;Username=...;Password=..." \
#     terminko-backend

# ---- Build ----
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

# Restore first, from the project file alone: this layer is cached
# and only re-runs when the NuGet packages change.
COPY TerminkoBackend.csproj ./
RUN dotnet restore TerminkoBackend.csproj

# Then the source code, and publish a Release build.
COPY . .
RUN dotnet publish TerminkoBackend.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish \
    /p:UseAppHost=false

# ---- Run ----
# The default (non-Alpine, non-chiseled) image includes ICU and tzdata,
# which TimeZoneInfo needs for group time zones like "Europe/Zagreb".
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS final
WORKDIR /app
COPY --from=build /app/publish .

# Development for now: Scalar (/scalar) and the OpenAPI document are on, and errors
# show full details. Switch to Production before the server is used by real people.
ENV ASPNETCORE_ENVIRONMENT=Development
# The image listens on port 8080 (ASPNETCORE_HTTP_PORTS=8080 by default).
EXPOSE 8080

# Run as the image's built-in non-root user, not as root.
USER $APP_UID

ENTRYPOINT ["dotnet", "TerminkoBackend.dll"]
