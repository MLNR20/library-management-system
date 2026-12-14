# One image for Render: the API, with the built React app in its wwwroot (see DEPLOY.md).
FROM node:22-slim AS client
WORKDIR /client

# Install first, so a code change does not download the packages again.
COPY librarymanagementsystem.client/package.json librarymanagementsystem.client/package-lock.json ./
RUN npm ci

COPY librarymanagementsystem.client/ ./

# Google sign-in settings, read when the app is built. Render passes the service's environment variables in as build
# arguments. All four end up in the browser, so none of them is a secret. Leave them unset to go without Google sign-in.
ARG VITE_FIREBASE_API_KEY
ARG VITE_FIREBASE_AUTH_DOMAIN
ARG VITE_FIREBASE_PROJECT_ID
ARG VITE_FIREBASE_APP_ID
# Where the website reports its crashes (see DEPLOY.md). Also public; unset sends nothing.
ARG VITE_SENTRY_DSN
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first, so a code change does not download the packages again.
COPY LibraryManagementSystem.Server/LibraryManagementSystem.Server.csproj LibraryManagementSystem.Server/
RUN dotnet restore LibraryManagementSystem.Server/LibraryManagementSystem.Server.csproj -p:ExcludeSpaClient=true

COPY LibraryManagementSystem.Server/ LibraryManagementSystem.Server/
# Before publishing, not after: only the files in wwwroot at publish time are served.
COPY --from=client /client/dist/ LibraryManagementSystem.Server/wwwroot/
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
