# myfashion web app. Build: docker compose build · Run: docker compose up
# Two stages: the SDK image builds, the smaller ASP.NET image runs (no SDK or source code in the final image).

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first, in its own layer, so code changes do not re-download packages.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/MyFashion.Core/MyFashion.Core.csproj src/MyFashion.Core/
COPY src/MyFashion.Infrastructure/MyFashion.Infrastructure.csproj src/MyFashion.Infrastructure/
COPY src/MyFashion.Web/MyFashion.Web.csproj src/MyFashion.Web/
RUN dotnet restore src/MyFashion.Web/MyFashion.Web.csproj

COPY src/ src/
RUN dotnet publish src/MyFashion.Web/MyFashion.Web.csproj -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime

# ffmpeg prepares images and extracts frames from screen recordings.
RUN apt-get update \
    && apt-get install -y --no-install-recommends ffmpeg \
    && rm -rf /var/lib/apt/lists/* \
    && mkdir -p /data /inbox \
    && chown "$APP_UID" /data

WORKDIR /app
COPY --from=build /app .

# Inside the container the app must listen on all interfaces; compose publishes it on 127.0.0.1 only.
ENV MyFashion__DataRoot=/data \
    Kestrel__Endpoints__Http__Url=http://0.0.0.0:8080 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1

# Run as the image's built-in non-root user.
USER $APP_UID
EXPOSE 8080
VOLUME ["/data"]
ENTRYPOINT ["dotnet", "MyFashion.Web.dll"]
