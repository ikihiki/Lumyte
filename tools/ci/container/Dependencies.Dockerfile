# Build context MUST be an owned git-archive of an exact main commit plus these
# container helpers. Never pass an operator checkout (credentials/bin/obj).
ARG BASE_IMAGE=mcr.microsoft.com/dotnet/sdk:10.0.403-noble
FROM ${BASE_IMAGE} AS prefetch
ARG MAIN_COMMIT
ENV LUMYTE_ENV_ROOT=/opt/lumyte/dev-env \
    CARGO_HOME=/opt/lumyte/cargo RUSTUP_HOME=/opt/lumyte/rustup \
    MSBUILDDISABLENODEREUSE=1
WORKDIR /source
COPY . .
RUN test -n "$MAIN_COMMIT" \
    && LUMYTE_SETUP_TOOLS_ONLY=1 bash tools/setup/setup.sh \
    && bash tools/setup/install-ci-runtime.sh native \
    && bash -euc 'source tools/setup/activate.sh; dotnet run --project build -c Release -p:UseSharedCompilation=false -- --target Setup --setup-tool packages --host-only' \
    && mkdir -p /opt/lumyte/cargo/bin \
    && cp -a /source/artifacts/build/tools/cargo/bin/. /opt/lumyte/cargo/bin/ \
    && python3 tools/ci/container/nuget-base.py /opt/lumyte/dev-env/nuget-packages /opt/lumyte/nuget-base.json \
    && printf '%s\n' "$MAIN_COMMIT" > /opt/lumyte/main-commit \
    && cp tools/ci/container/prefetch-inputs.json /opt/lumyte/prefetch-inputs.json \
    && sdk=$(python3 -c 'import json; print(json.load(open("global.json"))["sdk"]["version"])') \
    && rm -rf "/opt/lumyte/dev-env/mise/data/installs/http-dotnet/$sdk" \
    && ln -s /usr/share/dotnet "/opt/lumyte/dev-env/mise/data/installs/http-dotnet/$sdk" \
    && rm -rf /opt/lumyte/dev-env/dotnet-home /opt/lumyte/dev-env/mise/cache /opt/lumyte/dev-env/mise/data/downloads

FROM ${BASE_IMAGE}
ARG MAIN_COMMIT
LABEL org.opencontainers.image.source="https://github.com/ikihiki/Lumyte" \
      org.opencontainers.image.revision="$MAIN_COMMIT"
# Match the OS closure used to download/restore. No product source/bin/obj copied.
COPY --from=prefetch /opt/lumyte /opt/lumyte
RUN apt-get update -o APT::Update::Error-Mode=any \
    && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends \
       build-essential pkg-config curl ca-certificates git unzip zip tar python3 \
       fontconfig fonts-noto-cjk libicu-dev libssl-dev zlib1g-dev libvulkan-dev \
       mesa-vulkan-drivers vulkan-tools libopenal1 xvfb xauth \
    && rm -rf /var/lib/apt/lists/*
ENV LUMYTE_ENV_ROOT=/opt/lumyte/dev-env \
    CARGO_HOME=/opt/lumyte/cargo RUSTUP_HOME=/opt/lumyte/rustup \
    NUGET_PACKAGES=/opt/lumyte/dev-env/nuget-packages \
    PATH=/opt/lumyte/cargo/bin:$PATH \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 MSBUILDDISABLENODEREUSE=1
WORKDIR /workspace
