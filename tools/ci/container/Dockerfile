# Experimental native test runtime; not a replacement for browser/AOT builders.
# Pass a digest reference via --build-arg BASE_IMAGE=... for reproducible CI use.
ARG BASE_IMAGE=mcr.microsoft.com/dotnet/sdk:10.0.403-noble
FROM ${BASE_IMAGE}
COPY tools/setup/environment.sh tools/setup/ci-apt.sh tools/setup/install-ci-runtime.sh /opt/lumyte/tools/setup/
RUN LUMYTE_CI_APT=0 bash /opt/lumyte/tools/setup/install-ci-runtime.sh native \
    && rm -rf /var/lib/apt/lists/* /opt/lumyte/artifacts
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 MSBUILDDISABLENODEREUSE=1
WORKDIR /workspace
