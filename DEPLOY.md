# Deploying: React on Vercel, API on Render

The browser only talks to Vercel. Vercel serves the React app and forwards `/api` to the API on Render, which uses a
PostgreSQL database on Neon.

```
browser -> Vercel (React app, /api rewrite) -> Render (Docker, ASP.NET API) -> Neon (PostgreSQL)
```

Do the steps in order: each one needs something from the one before.

## 1. Database

1. Create a project on [Neon](https://neon.com). Pick a region near the one Render will use.
2. Under **Connect**, choose **.NET** to get the connection string in the form the API reads:
   `Host=...;Database=...;Username=...;Password=...;SSL Mode=Require;Channel Binding=Require`. The `postgresql://...`
   form does not work.
3. Create the tables from your computer, in the repository folder. Run it again after adding a migration. Use the direct
   host here (the host name without `-pooler`).

```powershell
dotnet ef database update --project LibraryManagementSystem.Server --connection "Host=YOUR-DIRECT-HOST;Database=YOUR-DATABASE;Username=YOUR-USER;Password=YOUR-PASSWORD;SSL Mode=Require;Channel Binding=Require"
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
| `Sentry__Dsn` | Optional: the address Sentry gives your project (see "Health checks, logs and alerts"). Empty means off |
| `Reminders__SubscriptionWarnDays` | Optional, default `30`: how many days before a subscription ends its holder gets one warning |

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

## 7. Health checks, logs and alerts

**Health checks.** The API answers two open addresses, neither of which says more than a status and a check name:

| Address | Answers 200 when | Use it for |
| --- | --- | --- |
| `/health/live` | the process is up | "is it running?" It never touches the database, so a database outage cannot restart the API |
| `/health/ready` | the API can also reach the database and its tables | "can it serve people?" 503 when it cannot |

On Render, open the service, then **Settings > Health Check Path**, and enter `/health/ready`. A new deploy then only takes
over once it can reach the database, so a wrong connection string leaves the old version running. The catch: while Neon is
down Render sees the API as unhealthy too. If that causes restarts you do not want, use `/health/live` instead.

**Logs.** Outside development the API writes one JSON object per line (level, message, time, and fields such as
`RequestId`, `StatusCode`, `Elapsed`), so Render's log search and any log service can filter by field. Every response
carries an `X-Request-Id` header, error responses also carry `requestId`, and the client appends it as a reference to
server error messages. Search the logs for that id to see everything one request did. The two health addresses are
not logged. Locally the log stays plain text.

To keep logs longer than Render does, add a **Log Stream** under the account settings that sends them to Better Stack,
Datadog or any syslog endpoint.

**Uptime alerts.** Use a free monitor such as [UptimeRobot](https://uptimerobot.com) or [Better Stack](https://betterstack.com):

1. Add an **HTTP(s)** monitor for `https://YOUR-SERVICE.onrender.com/health/ready` (the Render address, because Vercel
   only forwards `/api`).
2. Check every 5 minutes, expect status 200, and optionally require the word `Healthy` in the response.
3. Add your email as an alert contact, so you hear when it goes down and when it comes back.

A 5-minute check keeps the free API awake (it normally sleeps after 15 idle minutes) and, through `/health/ready`, the
database too, which uses Neon's free compute allowance. To avoid that, monitor `/health/live` and accept that a
database outage then goes unnoticed.

**Errors in Sentry.** Unexpected server errors can go to [Sentry](https://sentry.io), whose free plan emails you about new ones:

1. Create a project, choose **ASP.NET Core**, and copy its DSN.
2. Set `Sentry__Dsn` on Render to the DSN and redeploy. With no DSN nothing is sent.

Only errors nobody expected are sent. Failures the API answers on purpose (a broken rule, two people changing the same
record, a duplicate, a client that hung up) are dropped, query strings are removed from the address because SignalR puts
the access token there, and no user details are sent. Each event is tagged with the deploy's commit. The browser app does
not report errors to Sentry.

## Free plan limits

- **Sleep:** the API stops after 15 idle minutes and takes about a minute to wake. The first request may fail; reload.
  Overdue penalties and reminders only run while it is awake.
- **Penalty checks:** the overdue check queries the database. Every 60 seconds (the default) keeps Neon from pausing
  and uses up its free compute allowance. At `21600`, penalties shown can be up to six hours old.
- **News images:** they are saved in `/app/Uploads` and are lost on restart or redeploy. To keep them, use a paid
  instance with a persistent disk mounted there, and check that an upload succeeds afterwards.
- **Email:** free services block ports 25, 465 and 587. Use a provider that accepts another port, such as 2525.
- **Live updates:** Vercel does not document WebSockets through rewrites. The app's SignalR library falls back to
  other methods; check that a loan or penalty change still appears without reloading.
- **Vercel Hobby plan:** for non-commercial use only.
