# Environment only. No project sources, package restore or compiled artifact cache.
ARG BASE_IMAGE=mcr.microsoft.com/dotnet/sdk:10.0.403-noble
FROM ${BASE_IMAGE} AS tools
ENV LUMYTE_ENV_ROOT=/opt/lumyte/dev-env \
    MSBUILDDISABLENODEREUSE=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
WORKDIR /tmp/bootstrap
COPY global.json mise.toml mise.lock ./
COPY .mise/ .mise/
COPY tools/setup/ tools/setup/
COPY tools/ci/container/install-browser.sh tools/ci/container/chrome.json tools/ci/container/
ARG ENV_PROFILE=native
RUN LUMYTE_ENV_PROFILE=${ENV_PROFILE} bash tools/setup/setup.sh \
    && rm -rf /tmp/bootstrap /var/lib/apt/lists/* \
       /opt/lumyte/dev-env/dotnet-home /opt/lumyte/dev-env/nuget-packages \
       /opt/lumyte/dev-env/mise/cache /opt/lumyte/dev-env/mise/data/downloads
WORKDIR /workspace
FROM tools AS native
FROM tools AS gpu
FROM tools AS browser
ENV CHROME=/opt/lumyte/chrome/chrome-linux64/chrome
