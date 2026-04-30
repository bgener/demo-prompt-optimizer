FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY demo-prompt-optimizer.sln ./
COPY src/PromptProxy/PromptProxy.csproj src/PromptProxy/
RUN dotnet restore src/PromptProxy/PromptProxy.csproj

COPY src/PromptProxy/ src/PromptProxy/
RUN dotnet publish src/PromptProxy/PromptProxy.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app

ENV ASPNETCORE_URLS=http://0.0.0.0:4000
EXPOSE 4000

COPY --from=build /app/publish .

ENTRYPOINT ["dotnet", "PromptProxy.dll"]
