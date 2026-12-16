# Build context MUST be an owned git-archive of an exact main commit plus these
# container helpers. Never pass an operator checkout (credentials/bin/obj).
ARG BASE_IMAGE=mcr.microsoft.com/dotnet/sdk:10.0.403-noble
FROM ${BASE_IMAGE} AS tools
ENV LUMYTE_ENV_ROOT=/opt/lumyte/dev-env \
    CARGO_HOME=/opt/lumyte/cargo RUSTUP_HOME=/opt/lumyte/rustup \
    MSBUILDDISABLENODEREUSE=1
WORKDIR /tmp/bootstrap
# Keep tools independent of changing product sources and package references.
COPY global.json mise.toml mise.lock ./
COPY .mise/ .mise/
COPY tools/setup/ tools/setup/
COPY build/Bootstrap/ build/Bootstrap/
# Only the disposable image sources are edited; preserve signing and suite policy.
RUN for source in /etc/apt/sources.list /etc/apt/sources.list.d/*.sources /etc/apt/sources.list.d/*.list; do \
        if [ -f "$source" ]; then \
            sed -i -e 's|http://archive\.ubuntu\.com/ubuntu|https://archive.ubuntu.com/ubuntu|g' \
                -e 's|https\{0,1\}://security\.ubuntu\.com/ubuntu|https://archive.ubuntu.com/ubuntu|g' \
                -e 's|http://ports\.ubuntu\.com/ubuntu-ports|https://ports.ubuntu.com/ubuntu-ports|g' "$source"; \
        fi; \
    done \
    && LUMYTE_SETUP_TOOLS_ONLY=1 bash tools/setup/setup.sh \
    && bash tools/setup/install-ci-runtime.sh native \
    && sdk=$(python3 -c 'import json; print(json.load(open("global.json"))["sdk"]["version"])') \
    && test "$(/usr/share/dotnet/dotnet --version)" = "$sdk" \
    && rm -rf "/opt/lumyte/dev-env/mise/data/installs/http-dotnet/$sdk" \
    && ln -s /usr/share/dotnet "/opt/lumyte/dev-env/mise/data/installs/http-dotnet/$sdk" \
    && rm -rf /tmp/bootstrap /var/lib/apt/lists/* /opt/lumyte/dev-env/dotnet-home \
       /opt/lumyte/dev-env/mise/cache /opt/lumyte/dev-env/mise/data/downloads

FROM tools AS prefetch
ARG MAIN_COMMIT
WORKDIR /source
COPY . .
RUN test -n "$MAIN_COMMIT" \
    && mkdir -p artifacts/nuget \
    && bash -euc 'source tools/setup/environment.sh; /opt/lumyte/dev-env/mise-bin/mise trust /source/mise.toml; source tools/setup/activate.sh; dotnet run --project build -c Release -p:UseSharedCompilation=false -- --target Setup --setup-tool packages --host-only' \
    && bash -euc 'source tools/setup/environment.sh; source tools/setup/activate.sh; python3 tools/ci/container/prefetch-nuget.py tools/ci/container/central-packages.props NuGet.config' \
    && mkdir -p /opt/lumyte/cargo/bin \
    && cp -a /source/artifacts/build/tools/cargo/bin/. /opt/lumyte/cargo/bin/ \
    && python3 tools/ci/container/nuget-base.py /opt/lumyte/dev-env/nuget-packages /opt/lumyte/nuget-base.json \
    && printf '%s\n' "$MAIN_COMMIT" > /opt/lumyte/main-commit \
    && cp tools/ci/container/prefetch-inputs.json /opt/lumyte/prefetch-inputs.json

FROM prefetch AS native-precompiled
RUN bash tools/ci/container/prepare-precompiled.sh native /source

FROM tools AS native
ARG MAIN_COMMIT
LABEL org.opencontainers.image.source="https://github.com/ikihiki/Lumyte" \
      org.opencontainers.image.revision="$MAIN_COMMIT"
# Reuse the tools layer; copy only packages and native helper caches, not sources.
COPY --from=prefetch /opt/lumyte/dev-env/nuget-packages /opt/lumyte/dev-env/nuget-packages
COPY --from=native-precompiled /opt/lumyte/cargo /opt/lumyte/cargo
COPY --from=prefetch /opt/lumyte/rustup /opt/lumyte/rustup
COPY --from=prefetch /opt/lumyte/nuget-base.json /opt/lumyte/main-commit /opt/lumyte/prefetch-inputs.json /opt/lumyte/
COPY --from=native-precompiled /opt/lumyte/prebuilt-cargo /opt/lumyte/prebuilt-cargo
COPY --from=native-precompiled /opt/lumyte/prebuilt-cargo-logs /opt/lumyte/prebuilt-cargo-logs
COPY --from=native-precompiled /opt/lumyte/prebuilt-wgpu-inputs /opt/lumyte/prebuilt-wgpu-inputs
COPY --from=native-precompiled /opt/lumyte/prebuilt-notices /opt/lumyte/prebuilt-notices
COPY --from=native-precompiled /opt/lumyte/native-tools /opt/lumyte/native-tools
COPY --from=native-precompiled /opt/lumyte/python-path /opt/lumyte/python-path
ENV NUGET_PACKAGES=/opt/lumyte/dev-env/nuget-packages \
    PATH=/opt/lumyte/cargo/bin:$PATH \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
WORKDIR /workspace

FROM prefetch AS gpu-prefetch
RUN bash -euc 'source tools/setup/activate.sh; dotnet run --project build -c Release --no-build --no-restore -- --target Setup --setup-tool dxc; dotnet run --project build -c Release --no-build --no-restore -- --target Setup --setup-tool lavapipe'

FROM native AS gpu
COPY --from=gpu-prefetch /opt/lumyte/dev-env/dxc /opt/lumyte/dev-env/dxc
COPY --from=gpu-prefetch /opt/lumyte/dev-env/lavapipe.json /opt/lumyte/dev-env/lavapipe.json
ENV LUMYTE_LAVAPIPE_ICD=/opt/lumyte/dev-env/lavapipe.json

FROM gpu AS browser
COPY tools/ci/container/install-browser.sh tools/ci/container/chrome.json /tmp/browser-install/
RUN --mount=from=gpu-prefetch,source=/source,target=/baseline,ro \
    cp -a /baseline /tmp/browser-source \
    && bash /tmp/browser-install/install-browser.sh \
    && bash -euc 'cd /tmp/browser-source; source tools/setup/environment.sh; /opt/lumyte/dev-env/mise-bin/mise trust /tmp/browser-source/mise.toml; source tools/setup/activate.sh; dotnet run --project build -c Release --no-build --no-restore -- --target Setup --setup-tool wasm; dotnet run --project build -c Release --no-build --no-restore -- --target Setup --setup-tool parley-wasm; mkdir -p /opt/lumyte/browser-tools; dotnet run --project build -c Release --no-build --no-restore -- --target Setup --setup-tool wasm-python --repository-root /opt/lumyte/browser-tools --python-path-file /opt/lumyte/python-path --python "$(cat /opt/lumyte/python-path)"; dotnet run --project build -c Release --no-build --no-restore -- --target Setup --setup-tool packages --host-only --runtime browser-wasm' \
    && "$(cat /opt/lumyte/python-path)" -m pip download --disable-pip-version-check playwright==1.58.0 --dest /opt/lumyte/python-wheels \
    && python3 /tmp/browser-source/tools/ci/container/nuget-base.py /opt/lumyte/dev-env/nuget-packages /opt/lumyte/nuget-base.json \
    && bash /tmp/browser-source/tools/ci/container/prepare-precompiled.sh browser /tmp/browser-source \
    && rm -rf /tmp/browser-source /tmp/browser-install /var/lib/apt/lists/*
ENV CHROME=/opt/lumyte/chrome/chrome-linux64/chrome \
    PIP_FIND_LINKS=/opt/lumyte/python-wheels
