# Deploying: React on Vercel, API on Render

The browser only talks to Vercel. Vercel serves the React app and forwards `/api` to the API on Render, which uses a
SQL Server database hosted elsewhere (Render does not offer SQL Server).

```
browser -> Vercel (React app, /api rewrite) -> Render (Docker, ASP.NET API) -> Azure SQL
```

Do the steps in order: each one needs something from the one before.

## 1. Database

1. Create a database. These steps assume the [Azure SQL Database free offer](https://learn.microsoft.com/en-us/azure/azure-sql/database/free-offer);
   leave it set to pause when the free allowance runs out, so it cannot bill you.
2. In the database server's firewall, allow your own IP address (for the next command). After step 2, also allow
   Render's outbound addresses, shown on the service's page under **Connect > Outbound**.
3. Create the tables from your computer, in the repository folder. Run it again after adding a migration.

```powershell
dotnet ef database update --project LibraryManagementSystem.Server --connection "Server=tcp:YOUR-SERVER.database.windows.net,1433;Database=LibraryManagementSystem;User ID=YOUR-USER;Password=YOUR-PASSWORD;Encrypt=True;Connect Timeout=60"
```

The API does not create tables itself, and it will not start against an empty database.

## 2. API on Render

Create a **Web Service** from the GitHub repository. Render finds the `Dockerfile` in the root; choose the **Docker**
language and leave the root directory empty. Add these environment variables:

| Variable | Value |
| --- | --- |
| `ConnectionStrings__DefaultConnection` | The connection string from step 1 |
| `Jwt__SigningKey` | A random secret of at least 32 characters (command below) |
| `PasswordReset__ClientUrl` | The Vercel address, such as `https://YOUR-APP.vercel.app` (fill in after step 3) |
| `Reminders__TimeZoneId` | Your time zone, such as `Asia/Manila`; the server's own clock is UTC |
| `Borrowing__PenaltyCheckSeconds` | `21600` (see "Free plan limits") |
| `ReverseProxy__Hops` | `1` to begin with; step 6 checks it |
| `Firebase__ProjectId` | Only for Google sign-in |
| `Seed__SampleCatalogue` | `true` only if you want the sample books, rooms and tables |

This prints a signing key:

```powershell
$bytes = New-Object byte[] 48; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes); [Convert]::ToBase64String($bytes)
```

Never commit the connection string or the signing key.

For password-reset email, also set `Email__Host`, `Email__Port`, `Email__UserName`, `Email__Password` and
`Email__FromAddress`. Without `Email__Host`, nothing is sent and the log only notes that.

## 3. Client on Vercel

1. In [`librarymanagementsystem.client/vercel.json`](librarymanagementsystem.client/vercel.json), replace
   `YOUR-SERVICE.onrender.com` with the address Render gave the API. Commit and push.
2. Import the repository into Vercel. Set **Root Directory** to `librarymanagementsystem.client`; the framework preset
   is **Vite**.
3. For Google sign-in, add `VITE_FIREBASE_API_KEY`, `VITE_FIREBASE_AUTH_DOMAIN`, `VITE_FIREBASE_PROJECT_ID` and
   `VITE_FIREBASE_APP_ID`. Leave `VITE_API_BASE_URL` unset.
4. Deploy, then put the address into `PasswordReset__ClientUrl` on Render.

## 4. Google sign-in

In the Firebase console, add the Vercel domain under **Authentication > Settings > Authorized domains**.

## 5. First administrator

Register an account on the deployed site. Then set `Seed__AdministratorUserName` on Render to that user name and
redeploy. The account becomes an administrator when the API starts.

## 6. Check the proxy count

The API limits requests per visitor, so it has to read the visitor's address through the proxies in front of it.

1. On Render, set `Serilog__MinimumLevel__Default` to `Debug` and redeploy.
2. Open the Vercel site and find a `Client address` line in Render's logs.
3. Compare that address with your public IP address. If it differs, raise `ReverseProxy__Hops` by one and repeat.
4. Stop at the first number that shows your own address, then remove `Serilog__MinimumLevel__Default`.

Do not set it higher than needed: visitors can write the extra entries themselves and pass as someone else. With two or
more hops, someone calling the `onrender.com` address directly (skipping Vercel) may still be able to do this and get
round the request limits. Accounts still lock after five wrong passwords.

## Free plan limits

- **Sleep:** the API stops after 15 idle minutes and takes about a minute to wake. The first request may fail; reload.
  Overdue penalties and reminders only run while it is awake.
- **Penalty checks:** the overdue check queries the database. Every 60 seconds (the default) keeps Azure SQL from
  pausing and uses up its free allowance. At `21600`, penalties shown can be up to six hours old.
- **News images:** they are saved in `/app/Uploads` and are lost on restart or redeploy. To keep them, use a paid
  instance with a persistent disk mounted there, and check that an upload succeeds afterwards.
- **Email:** free services block ports 25, 465 and 587. Use a provider that accepts another port, such as 2525.
- **Live updates:** Vercel does not document WebSockets through rewrites. The app's SignalR library falls back to
  other methods; check that a loan or penalty change still appears without reloading.
- **Vercel Hobby plan:** for non-commercial use only.
