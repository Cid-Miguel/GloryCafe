# Deliberately free of platform-specific instructions. D-002b fixes the
# region, not the host: moving between PaaS providers inside the same
# region should stay a day of work, and a Dockerfile that mentions one of
# them is how that stops being true.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore before the source is copied, so a change to a .cs file does not
# invalidate the package layer.
#
# global.json comes along, but be clear about what it does here: it asks
# for 10.0.204 with rollForward "latestFeature", which accepts any feature
# band at or above 2xx. The sdk:10.0 tag currently ships 10.0.302, so this
# stage builds on 3xx while CI's backend job — where setup-dotnet installs
# the exact version from global.json — builds on 2xx. Same solution, two
# SDK bands. Tightening the pin is a deliberate change with its own
# trade-off (it would break whichever side does not have the pinned SDK);
# tracked in CURRENT-STATE.md rather than fixed in passing.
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
# SystemClock's type initializer dies — taking every order, every pickup
# window and every confirmation email with it, because all of them read
# the clock.
#
# When this was found /health only asked the database, so the app started,
# reported Healthy, and served a menu on which no order could be placed.
# It now also checks the business timezone, so a bare image fails its
# health check and blue-green refuses to route to it. That guard exists
# because of this tag — it is not a reason to drop back to it.
#
# Found by running the image, not by any test: the developer machine and
# CI both have tzdata.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra AS runtime
WORKDIR /app

# The chiselled images already run as a non-root user. This uses
# $APP_UID rather than a literal precisely because the number is the tag's
# to choose: aspnet:10.0-noble-chiseled-extra currently sets APP_UID=1654.
# An earlier version of this comment named a different number as verified
# fact, which is the failure mode a comment like this is supposed to
# prevent.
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
