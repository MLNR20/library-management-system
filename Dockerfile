# The API only, for Render. The React client is built and served by Vercel (see DEPLOY.md).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first, so a code change does not download the packages again.
COPY LibraryManagementSystem.Server/LibraryManagementSystem.Server.csproj LibraryManagementSystem.Server/
RUN dotnet restore LibraryManagementSystem.Server/LibraryManagementSystem.Server.csproj -p:ExcludeSpaClient=true

COPY LibraryManagementSystem.Server/ LibraryManagementSystem.Server/
RUN dotnet publish LibraryManagementSystem.Server/LibraryManagementSystem.Server.csproj \
    -c Release -o /app/publish --no-restore -p:ExcludeSpaClient=true -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app/publish .

# News images are written here. Mount a persistent disk on /app/Uploads to keep them across restarts.
RUN mkdir -p Uploads && chown $APP_UID Uploads
USER $APP_UID

# Render sends traffic to port 10000 unless told otherwise.
ENV ASPNETCORE_HTTP_PORTS=10000
EXPOSE 10000

ENTRYPOINT ["dotnet", "LibraryManagementSystem.Server.dll"]
