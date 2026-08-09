# Deliberately free of platform-specific instructions. D-002b fixes the
# region, not the host: moving between PaaS providers inside the same
# region should stay a day of work, and a Dockerfile that mentions one of
# them is how that stops being true.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore before the source is copied, so a change to a .cs file does not
# invalidate the package layer. global.json comes along because it pins
# the SDK feature band and the build must fail here, not silently roll to
# another one.
COPY global.json ./
COPY glorycafe-api/GloryCafe.sln ./glorycafe-api/
COPY glorycafe-api/src/GloryCafe.Domain/GloryCafe.Domain.csproj ./glorycafe-api/src/GloryCafe.Domain/
COPY glorycafe-api/src/GloryCafe.Application/GloryCafe.Application.csproj ./glorycafe-api/src/GloryCafe.Application/
COPY glorycafe-api/src/GloryCafe.Infrastructure/GloryCafe.Infrastructure.csproj ./glorycafe-api/src/GloryCafe.Infrastructure/
COPY glorycafe-api/src/GloryCafe.API/GloryCafe.API.csproj ./glorycafe-api/src/GloryCafe.API/

RUN dotnet restore glorycafe-api/src/GloryCafe.API/GloryCafe.API.csproj

COPY glorycafe-api/.config/ ./glorycafe-api/.config/
COPY glorycafe-api/src/ ./glorycafe-api/src/

RUN dotnet publish glorycafe-api/src/GloryCafe.API/GloryCafe.API.csproj \
    --configuration Release \
    --no-restore \
    --output /app

# Migrations travel with the image as a standalone executable, so the
# release step can apply them without an SDK, without EF tooling, and
# without the app having to migrate itself at startup — which is the whole
# point of the S5 gate in Program.cs. The pinned dotnet-ef version comes
# from the same tool manifest developers use.
WORKDIR /src/glorycafe-api
RUN dotnet tool restore \
 && dotnet ef migrations bundle \
      --project src/GloryCafe.Infrastructure \
      --startup-project src/GloryCafe.API \
      --configuration Release \
      --output /app/migrate \
      --force


# Chiselled: no shell, no package manager, no busybox. Nothing to run if
# something does get in, and a smaller surface to patch.
#
# "-extra" rather than the bare chiselled tag, and this is not optional:
# the bare image has no /usr/share/zoneinfo, so
# TimeZoneInfo.FindSystemTimeZoneById("Australia/Brisbane") throws and
# SystemClock's type initializer dies. The app still starts, /health still
# reports Healthy because it only asks the database, and the menu still
# renders — but every order, every pickup window and every confirmation
# email fails, because all of them read the clock. Found by running the
# image, not by any test: the developer machine and CI both have tzdata.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra AS runtime
WORKDIR /app

# The chiselled images already run as a non-root user (uid 64198). Named
# rather than assumed, because it is the sort of default that changes
# quietly between tags.
USER $APP_UID

COPY --from=build /app .

# Kestrel binds loopback by default, which in a container means nothing
# outside it can connect.
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

# No HEALTHCHECK instruction: the platform polls /health over HTTP and
# this image has no shell or curl to run one with. Configured in fly.toml
# instead, where it also decides routing.

# CMD, not ENTRYPOINT, and that distinction is load-bearing. Fly's
# release_command replaces CMD but leaves ENTRYPOINT in place, so with an
# entrypoint here the migration step would run
#   dotnet GloryCafe.API.dll /app/migrate
# — starting the API with a stray argument instead of applying the
# migrations, and the deploy would proceed against an unmigrated database.
#
# Clearing ENTRYPOINT is not redundant: the aspnet chiselled images set
# ENTRYPOINT ["/usr/bin/dotnet"] themselves. Leaving that inherited value
# in place would prepend it to whatever CMD holds, so the release step
# would run "/usr/bin/dotnet /app/migrate" — the muxer refusing a native
# executable — and the normal start would run "/usr/bin/dotnet dotnet
# GloryCafe.API.dll". Both commands have to be executed as written.
ENTRYPOINT []
CMD ["dotnet", "GloryCafe.API.dll"]
