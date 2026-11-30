# Jenkins для ЛР №10: .NET SDK, docker CLI, kubectl, git.
# Образ рассчитан на локальный запуск с доступом к Docker Engine и кластеру
# Docker Desktop (см. README, раздел ЛР №10).
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS dotnet

FROM jenkins/jenkins:lts-jdk17

USER root

ARG DOCKER_CLI_VERSION=27.3.1

# git/jq/curl нужны Pipeline, docker CLI — этапу Package, kubectl — этапу Deploy.
RUN apt-get update && apt-get install -y --no-install-recommends \
        ca-certificates curl git jq unzip libicu-dev \
    && curl -fsSL "https://download.docker.com/linux/static/stable/x86_64/docker-${DOCKER_CLI_VERSION}.tgz" \
        -o /tmp/docker.tgz \
    && tar -xzf /tmp/docker.tgz --strip-components=1 -C /usr/local/bin docker/docker \
    && rm -f /tmp/docker.tgz \
    && KUBECTL_VERSION="$(curl -fsSL https://dl.k8s.io/release/stable.txt)" \
    && curl -fsSL "https://dl.k8s.io/release/${KUBECTL_VERSION}/bin/linux/amd64/kubectl" \
        -o /usr/local/bin/kubectl \
    && chmod +x /usr/local/bin/kubectl \
    && apt-get clean && rm -rf /var/lib/apt/lists/*

# .NET SDK 8 из официального образа: сборка и тесты проекта net8.0
COPY --from=dotnet /usr/share/dotnet /usr/share/dotnet
RUN ln -s /usr/share/dotnet/dotnet /usr/local/bin/dotnet && dotnet --version

ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1

COPY plugins.txt /usr/share/jenkins/ref/plugins.txt
RUN jenkins-plugin-cli --plugin-file /usr/share/jenkins/ref/plugins.txt

# Без мастера первой настройки: задание создаётся через REST (см. README)
ENV JAVA_OPTS="-Djenkins.install.runSetupWizard=false"

USER jenkins
