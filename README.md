# Alexandria: Library Management System

[![CI](https://github.com/MLNR20/library-management-system/actions/workflows/ci.yml/badge.svg?branch=postgresql)](https://github.com/MLNR20/library-management-system/actions/workflows/ci.yml)

A web app for running a library: readers search the catalogue, find books on an interactive 3D map, reserve and borrow
them, and book study tables and rooms. Staff manage the collection, the building and the people.

## Features

**Readers**

- Browse and reserve books, and follow current loans, returns and penalties
- Find books, tables and rooms on a 3D map of the library
- Request study tables and rooms
- Announcements, news and due-date reminders
- A subscription, started at sign-up for one month, with a warning before it runs out (30 days by default). Without an
  active subscription a reader cannot reserve a book, a table or a room
- Sign in with a password or with Google, reset a forgotten password, and sign out other devices
- Optional two-step sign-in with an authenticator app, remembered devices and recovery codes, and a login history

**Staff** (librarians and administrators)

- Approve reservations and returns, with a calendar of room bookings
- Manage books, authors, genres and languages, and export the book list as CSV or PDF
- Set up floors, shelves, rows, sections, reading rooms and tables
- Publish announcements and news, and keep time cards

**Administrators**

- Manage users and roles, and read the audit log

Overdue penalties update live. Only accounts with the **Student** or **Visitor** role can borrow books.

The API answers `/health/live` and `/health/ready` (the second checks the database), logs JSON lines outside development,
and can report unexpected errors to Sentry. See [DEPLOY.md](DEPLOY.md).

## Built with

| Part | Technology |
| --- | --- |
| API | ASP.NET Core (.NET 10), Entity Framework Core, ASP.NET Identity, JWT, SignalR, Serilog |
| Database | PostgreSQL (the `sqlserver` branch uses SQL Server) |
| Client | React 19, TypeScript, Vite, Tailwind CSS with daisyUI, TanStack Query, React Three Fiber |
| Tests | xUnit |

## Run it locally

You need the .NET 10 SDK, Node.js 22, a PostgreSQL database (a free [Neon](https://neon.com) one works), and the
Entity Framework tool (`dotnet tool install --global dotnet-ef`). Run these from the repository folder.

1. Copy `LibraryManagementSystem.Server/.env.example` to `.env` in the same folder, and put your database's connection
   string in it. Git ignores `.env`.
2. Set a signing key for sign-in tokens, any random text of at least 32 characters:

```powershell
dotnet user-secrets set "Jwt:SigningKey" "REPLACE-WITH-AT-LEAST-32-RANDOM-CHARACTERS" --project LibraryManagementSystem.Server
```

3. Create the tables:

```powershell
dotnet ef database update --project LibraryManagementSystem.Server
```

4. Install the client's packages and trust the development certificate:

```powershell
npm install --prefix librarymanagementsystem.client
```

```powershell
dotnet dev-certs https --trust
```

5. Start the API and the client, each in its own terminal:

```powershell
dotnet run --project LibraryManagementSystem.Server --launch-profile https
```

```powershell
npm run dev --prefix librarymanagementsystem.client
```

6. Open <https://localhost:64038>.

In development the API adds sample books, reading rooms and tables when it starts.

### First administrator

Register an account with the user name in `Seed:AdministratorUserName` (`demo` in the development settings), then
restart the API. That account becomes an administrator and can give roles to others.

### Optional

- **Google sign-in:** copy `librarymanagementsystem.client/.env.example` to `.env`, fill it in from your Firebase
  project, and set the same project id with `Firebase:ProjectId` (user secrets).
- **Email:** set the `Email` values (user secrets) to send mail. Without them, development messages, including
  password reset links, are written to the API's log.

## Tests

Stop the API first, then:

```powershell
dotnet test LibraryManagementSystem.Server.Tests
```

The database tests are skipped unless `LMS_TEST_POSTGRES` holds a PostgreSQL connection string for a user that may
create databases. Each test makes a temporary database and drops it afterwards.

For the client, `npm run build` type-checks and builds, and `npm run lint` lints.

### Continuous integration

[GitHub Actions](.github/workflows/ci.yml) runs on every push to `postgresql` and on every pull request. The server job
starts a PostgreSQL 17 service, builds, runs every test (including the database ones, and fails if any are skipped),
and checks that no model change is missing a migration. The client job runs `npm ci`, `npm run lint` and
`npm run build`. Both also list known vulnerable packages without failing the run. Dependabot opens weekly pull
requests for newer packages. The `sqlserver` branch has no workflow, because its tests need a SQL Server.

## Deployment

One Render web service serves the website and the API, with PostgreSQL on Neon. See [DEPLOY.md](DEPLOY.md).

## Layout

| Folder | Contents |
| --- | --- |
| `LibraryManagementSystem.Server` | The API: controllers, services, models, migrations |
| `LibraryManagementSystem.Server.Tests` | Server tests |
| `librarymanagementsystem.client` | The React app |
