# WinForms-NT applications in the browser, for a container host (Fly.io, Railway, any Docker host): the runner's
# `winforms-nt serve` (docs/REMOTE.md) with the applications, one process per browser session. deploy/README.md.
#
#   docker build -f deploy/Dockerfile -t winforms-nt-apps .                 (from the repository's root)
#   docker run -p 8080:8080 -e WINFORMS_NT_TOKEN=<secret> winforms-nt-apps
#   then http://localhost:8080/?token=<secret>: /northwind/, /relaycrm/ and /oxyplot/
#
# The applications: --build-arg APPS="<path>=<folder of a project> ...", each served under /<path> (one alone is served
# at the root). Third-party Windows Forms applications, built unmodified from their sources by
# tests/binary-compat/third-party/fetch-and-build.sh and run as binaries (docs/BINARY-COMPAT.md):
# --build-arg THIRD_PARTY="<path>=<name> ..." (OxyPlot's example browser by default; "" for none).

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
RUN apt-get update && apt-get install -y --no-install-recommends unzip && rm -rf /var/lib/apt/lists/*
WORKDIR /src
COPY . .
ARG APPS="northwind=samples/NorthwindDashboard relaycrm=samples/RelayCrm"
ARG THIRD_PARTY="oxyplot=OxyPlotExampleBrowser"
# The runner carries the remote backend for applications that do not ship it, and a compatibility layer built against
# Microsoft's Windows Desktop reference assemblies (downloaded from nuget.org: metadata only, nothing of them is shipped).
# Left out of the image: the native libraries of the other platforms and of the desktop backends (runtimes/), symbols
# and XML documentation.
RUN tools/binary-compat/fetch-refpacks.sh \
 && dotnet publish tools/winforms-nt -c Release -o /out/winforms-nt -p:DebugType=none \
 && for entry in $APPS; do \
      dotnet publish "${entry#*=}" -c Release -o "/out/apps/${entry%%=*}" -p:DebugType=none -p:UseAppHost=false || exit 1; \
    done \
 && for entry in $THIRD_PARTY; do \
      tests/binary-compat/third-party/fetch-and-build.sh /work "${entry#*=}" \
        && ls "/work/out/${entry#*=}"/*.runtimeconfig.json && cp -r "/work/out/${entry#*=}" "/out/apps/${entry%%=*}" || exit 1; \
    done \
 && find /out -type d -name runtimes -prune -exec rm -rf {} + \
 && find /out -type f \( -name '*.pdb' -o -name '*.xml' \) -delete

FROM mcr.microsoft.com/dotnet/runtime:10.0-alpine
# ICU with every culture: the page's language and formats are the browser's. The folders of the user's data and
# settings: .NET gives an empty path for a folder that does not exist, and an application that saves its settings
# (ApplicationSettingsBase.Save, as OxyPlot's example browser does) then fails.
RUN apk add --no-cache icu-libs icu-data-full \
 && home=$(awk -F: '$1 == "app" { print $6 }' /etc/passwd) \
 && mkdir -p "$home/.local/share" "$home/.config" \
 && chown -R app:app "$home"
ENV DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false PORT=8080 WINFORMS_NT_SESSIONS=10
COPY --from=build /out/winforms-nt /opt/winforms-nt
COPY --from=build /out/apps /opt/apps
COPY deploy/serve.sh /opt/serve.sh
EXPOSE 8080
USER app
ENTRYPOINT ["/bin/sh", "/opt/serve.sh"]
