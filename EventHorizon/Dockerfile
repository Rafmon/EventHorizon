FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app

ARG PLATFORM
COPY ./output/${PLATFORM}/ .

ENTRYPOINT ["dotnet", "EventHorizon.dll"]