FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS base
WORKDIR /app

ARG PLATFORM
COPY ./output/${PLATFORM}/ .

# shown in the app's settings, set by CI (e.g. "0.8 (b3c6b05)")
ARG APP_VERSION=unknown
ENV APP_VERSION=${APP_VERSION}

ENTRYPOINT ["dotnet", "EventHorizon.dll"]